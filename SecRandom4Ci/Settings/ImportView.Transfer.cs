using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using SecRandom4Ci.Rosters;
using SecRandom4Ci.Transfer;
using static SecRandom4Ci.Settings.Ui;

namespace SecRandom4Ci.Settings;

internal sealed partial class ImportView
{
    private Control SessionInput()
    {
        var input = new TextBox { MaxLength = 12, TextAlignment = TextAlignment.Center, FontSize = 17 };
        AutomationProperties.SetName(input, "会话码");
        input.Loaded += (_, _) => input.Focus();
        var normalizing = false;
        input.TextChanging += (_, _) =>
        {
            if (normalizing) return;
            var code = RosterSyncTransferService.NormalizeSessionCode(input.Text);
            if (input.Text != code)
            {
                normalizing = true;
                try { input.Text = code; }
                finally { normalizing = false; }
            }
            CancelOperation();
            Preview(null, "");
            if (code.Length != 12) return;
            _message.Text = "正在验证会话码";
            Run(token => ReceiveCloud(code, true, token));
        };
        return Group("会话码导入", Column(Secondary("输入 12 位字母或数字，输入完成后自动验证"), input));
    }

    private async Task ReceiveCloud(string value, bool session, CancellationToken token)
    {
        using var client = TransferKeys.CreateClient();
        var service = new RosterSyncTransferService(client);
        var result = await Task.Run(() => session ? service.ImportSessionAsync(value, token) : service.ImportQuickAsync(value, token), token);
        token.ThrowIfCancellationRequested();
        ReceiveDocument(result.Document);
    }

    private void ReceiveDocument(RosterTransferDocument document)
    {
        if (document.Version != 1 || document.Kind != RosterTransferKind.Students)
            throw new InvalidDataException("请使用成员名单的传输码");
        var rows = document.Rows.Select(r => new Member
        {
            Number = r.Id, Name = r.Name, Gender = r.DetailOne ?? "", Group = r.DetailTwo ?? "",
            Tags = r.Tags ?? "", Enabled = r.Exists
        }.Clean()).Where(m => m.Label.Length > 0).ToList();
        if (rows.Count == 0) throw new InvalidDataException("没有可导入的成员");
        Preview(rows, "");
    }

    private Control Scanner(bool offline)
    {
        var qr = new RosterTransferService();
        RosterTransferService.RosterQrImportAccumulator? frames = null;
        var image = new Image { Stretch = Stretch.Uniform };
        var start = new Button { Content = "开始摄像头扫码", Classes = { "accent" } };
        var images = new Button { Content = "选择二维码图片" };
        var actions = Row(start, images);
        actions.HorizontalAlignment = HorizontalAlignment.Center;
        actions.VerticalAlignment = VerticalAlignment.Center;
        var box = new Border { Height = 220, ClipToBounds = true, CornerRadius = new(4),
            Child = new Grid { Children = { image, actions } } };
        box.Bind(Border.BackgroundProperty, box.GetResourceObservable("ControlFillColorSecondaryBrush"));
        var camera = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, IsVisible = false };
        var progress = new ProgressBar { Minimum = 0, Maximum = 1 };
        var values = new[] { "传输进度", "传输速度", "已传输/总大小", "新帧/重复/无效", "会话", "已用时间" };
        var stats = values.Select(_ => Text("-", 18)).ToArray();
        stats[3].Text = "0/0/0";
        Control Stat(int i) => Stack(0, Hint(values[i]), stats[i]);
        var summary = Stack(8, progress, Columns("*,12,*", Stat(0), new Panel(), Stat(1)),
            Columns("*,12,*", Stat(2), new Panel(), Stat(3)), Columns("*,12,*", Stat(4), new Panel(), Stat(5)));
        summary.IsVisible = offline;
        var input = new TextBox { Watermark = offline ? "离线二维码文本，每行一帧" : "快捷传输链接",
            AcceptsReturn = offline, MaxLines = 3, TextWrapping = TextWrapping.Wrap };
        var stop = new Button { Content = "停止扫码", IsVisible = false };
        var receive = new Button { Content = "接收" };
        var reset = new Button { Content = "清空分帧", IsVisible = offline };
        const string ready = "等待摄像头扫描二维码";
        _message.Text = ready;
        void Busy(bool active)
        {
            stop.IsVisible = active;
            actions.IsVisible = camera.IsEnabled = reset.IsEnabled = input.IsEnabled = receive.IsEnabled = !active;
        }
        reset.Click += (_, _) =>
        {
            CancelOperation();
            frames = null;
            progress.Value = 0;
            foreach (var stat in stats) stat.Text = "-";
            stats[3].Text = "0/0/0";
            input.Text = "";
            Preview(null, ready);
        };
        receive.Click += (_, _) => Run(async token =>
        {
            var data = (input.Text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            await Read(data, token);
        });
        images.Click += (_, _) => Run(async token =>
        {
            var files = await TopLevel.GetTopLevel(this)!.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "选择二维码图片", AllowMultiple = offline,
                FileTypeFilter = [new FilePickerFileType("二维码图片") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp"] }]
            });
            token.ThrowIfCancellationRequested();
            if (files.Count == 0) return;
            var texts = new List<string>();
            foreach (var file in files)
            {
                await using var stream = await file.OpenReadAsync();
                if (await qr.DecodeQrTextAsync(stream, token) is { } text) texts.Add(text);
            }
            await Read(texts, token);
        });
        start.Click += (_, _) => Run(Scan);
        stop.Click += (_, _) =>
        {
            CancelOperation();
            _message.Text = ready;
        };
        var manual = new Expander { Header = offline ? "粘贴离线二维码文本" : "粘贴快捷传输链接",
            HorizontalAlignment = HorizontalAlignment.Stretch, Content = Column(input, receive) };
        return Group("二维码导入", Stack(10, camera, box, stop, summary, reset, manual));

        async Task Scan(CancellationToken token)
        {
            Busy(true);
            Preview(null, "正在启动摄像头…");
            try
            {
                var cameras = await Task.Run(QrCamera.List, token);
                token.ThrowIfCancellationRequested();
                if (cameras.Length == 0) throw new InvalidOperationException("没有可用的摄像头，请检查权限或选择二维码图片");
                var index = Math.Clamp(camera.SelectedIndex, 0, cameras.Length - 1);
                camera.ItemsSource = cameras.Select(c => c.Name).ToArray();
                camera.SelectedIndex = index;
                camera.IsVisible = cameras.Length > 1;
                _message.Text = ready;
                string? link = null;
                await foreach (var frame in cameras[index].Frames(token))
                {
                    token.ThrowIfCancellationRequested();
                    using var stream = new MemoryStream(frame, false);
                    var old = image.Source;
                    image.Source = Bitmap.DecodeToWidth(stream, 480);
                    (old as IDisposable)?.Dispose();
                    stream.Position = 0;
                    var text = await qr.DecodeQrTextAsync(stream, token);
                    if (text == null) continue;
                    if (offline && text.StartsWith("SRQR2", StringComparison.Ordinal))
                    {
                        await Read([text], token);
                        if (_incoming != null) break;
                    }
                    else if (!offline && RosterSyncTransferService.IsQuickPairing(text)) { link = text; break; }
                }
                if (link != null) await Read([link], token);
            }
            finally
            {
                (image.Source as IDisposable)?.Dispose();
                image.Source = null;
                Busy(false);
            }
        }

        async Task Read(IReadOnlyList<string> data, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (data.Count == 0) throw new InvalidDataException("未识别到二维码，请选择清晰完整的图片或填写传输内容");
            Preview(null, "正在接收二维码数据");
            if (!offline)
            {
                if (data.Count != 1) throw new InvalidDataException("请一次接收一份名单");
                await ReceiveCloud(data[0], false, token);
                return;
            }
            frames ??= qr.CreateImportAccumulator();
            foreach (var text in data.OrderByDescending(t => t.StartsWith("SRQR2M|", StringComparison.Ordinal))) frames.Add(text);
            stats[3].Text = $"{frames.AcceptedFrames}/{frames.DuplicateFrames}/{frames.RejectedFrames}";
            if (frames.TotalFrames == 0)
            {
                _message.Text = "请先扫描本次传输的首帧，确认二维码版本和校验密钥一致";
                return;
            }
            var elapsed = Math.Max(0, (DateTimeOffset.UtcNow - frames.StartedAt).TotalSeconds);
            progress.Value = (double)frames.AcceptedFrames / frames.TotalFrames;
            stats[0].Text = $"{frames.AcceptedFrames} / {frames.TotalFrames}";
            stats[1].Text = $"{frames.AcceptedFrames / Math.Max(.1, elapsed):F1} 帧/秒";
            stats[2].Text = $"{frames.ReceivedBytes} B / {frames.PayloadLength} B";
            stats[4].Text = frames.SessionId[..8];
            stats[5].Text = $"{elapsed:F1} s";
            if (!frames.IsComplete) return;
            var document = frames.GetCompletedDocument();
            frames = null;
            ReceiveDocument(document);
        }
    }
}
