// Device section of SECTL/SecRandom RosterListExportView (GPL-3.0).
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using ClassIsland.Core.Controls;
using ClassIsland.Core.Icons;
using SecRandom4Ci.Rosters;
using SecRandom4Ci.Transfer;
using static SecRandom4Ci.Settings.Ui;

namespace SecRandom4Ci.Settings;

internal sealed class DeviceExportView : UserControl
{
    private readonly MemberList _list;
    private readonly RosterCloudTransferMode _mode;
    private readonly Image _image = new() { Stretch = Stretch.Uniform };
    private readonly TextBlock _code = Text("", 26), _message = Secondary("");
    private readonly Control _session, _portal, _stats;
    private readonly Button _action;
    private readonly ProgressBar _progress = new() { Maximum = 1 };
    private readonly TextBlock[] _values = Enumerable.Range(0, 6).Select(_ => Text("", 18)).ToArray();
    private CancellationTokenSource? _transfer;
    private const int FrameMilliseconds = 150;

    public DeviceExportView(MemberList list, RosterCloudTransferMode mode)
    {
        _list = list;
        _mode = mode;
        _action = AccentButton(FluentIcons.QrCodeFilled, "导出至其它设备", Toggle);
        var qr = new Border { Child = _image, HorizontalAlignment = HorizontalAlignment.Center, Width = 256, Height = 256,
            CornerRadius = new(6), ClipToBounds = true, IsVisible = mode != RosterCloudTransferMode.SessionCode };
        _code.FontWeight = FontWeight.Bold;
        _code.HorizontalAlignment = HorizontalAlignment.Center;
        var title = Hint("会话码");
        title.HorizontalAlignment = HorizontalAlignment.Center;
        var copy = CopyButton("复制会话码", () => _code.Text);
        copy.HorizontalAlignment = HorizontalAlignment.Center;
        _session = Stack(10, title, _code, copy);
        var url = new Uri(RosterSyncTransferService.PublicUrl);
        var address = new TextBox { Text = url.Host, IsReadOnly = true, VerticalContentAlignment = VerticalAlignment.Center };
        _portal = Stack(6, Secondary("在其它设备的浏览器打开此地址，即可远程接收名单文件，无需下载软件"),
            Columns("*,8,Auto,8,Auto", address, new Panel(), CopyButton("复制链接", () => url.Host), new Panel(),
                ActionButton("打开主站", async () =>
                {
                    try
                    {
                        if (TopLevel.GetTopLevel(this) is { } owner &&
                            await owner.Launcher.LaunchUriAsync(new Uri("https://secrandom.sectl.cn"))) return;
                    }
                    catch (Exception) { /* Some platforms have no URI launcher. */ }
                    _message.Text = "无法打开浏览器，请手动访问 secrandom.sectl.cn";
                })));
        string[] labels = ["传输帧", "传输速度", "数据大小", "记录数", "会话", "状态"];
        _values[5].MaxLines = 1;
        _values[5].TextTrimming = TextTrimming.CharacterEllipsis;
        Control Stat(int i) => Stack(0, Hint(labels[i]), _values[i]);
        _stats = Column(_progress, Columns("*,12,*", Stat(0), new Panel(), Stat(1)),
            Columns("*,12,*", Stat(2), new Panel(), Stat(3)), Columns("*,12,*", Stat(4), new Panel(), Stat(5)));
        Content = Group(mode == RosterCloudTransferMode.SessionCode ? "会话码导出" : "二维码导出",
            Stack(10, _action, qr, _session, _portal, _stats, _message));
        Reset();
        DetachedFromVisualTree += (_, _) =>
        {
            _transfer?.Cancel();
            SetImage(null);
            _code.Text = "";
        };
    }

    private Button CopyButton(string caption, Func<string?> read)
    {
        var button = ActionButton(caption, async () =>
        {
            if (read() is not { Length: > 0 } text || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
            try { await clipboard.SetTextAsync(text); }
            catch { _message.Text = "无法复制到剪贴板"; }
        });
        button.Content = Inline(new FluentIcon(FluentIcons.ClipboardFilled) { FontSize = 16 }, Text(caption));
        AutomationProperties.SetName(button, caption);
        return button;
    }

    private void SetImage(byte[]? png)
    {
        var old = _image.Source as IDisposable;
        using var stream = png == null ? null : new MemoryStream(png, false);
        _image.Source = stream == null ? null : new Bitmap(stream);
        if (old != null) Dispatcher.UIThread.Post(old.Dispose, DispatcherPriority.Background);
    }

    private void Reset()
    {
        _stats.IsVisible = _portal.IsVisible = _session.IsVisible = false;
        _code.Text = "";
        _image.Opacity = .35;
        _image.Effect = new BlurEffect { Radius = 9 };
        if (_mode != RosterCloudTransferMode.SessionCode) SetImage(RosterTransferService.PairingQr("SecRandom"));
        _message.Text = _mode == RosterCloudTransferMode.OfflineQr ? "开始导出后，将显示可由其它设备扫描的二维码" :
            "点击导出后，名单会在本机加密并上传至 SecRandom Sync";
        SetAction("导出至其它设备");
    }

    private void SetAction(string label)
    {
        _action.Content = Inline(new FluentIcon(FluentIcons.QrCodeFilled) { FontSize = 16 }, Text(label));
        AutomationProperties.SetName(_action, label);
    }

    private async void Toggle()
    {
        if (_transfer != null)
        {
            _action.IsEnabled = false;
            _transfer.Cancel();
            return;
        }
        using var source = new CancellationTokenSource();
        _transfer = source;
        SetAction("停止导出");
        var outcome = "二维码导出已停止";
        try
        {
            _list.Validate();
            if (_mode == RosterCloudTransferMode.OfflineQr) await PlayFrames(source.Token);
            else outcome = await Share(source.Token);
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested) { }
        catch (Exception ex) { outcome = $"名单导出失败\n{ex.Message}"; }
        finally
        {
            _transfer = null;
            if (TopLevel.GetTopLevel(this) != null)
            {
                Reset();
                _action.IsEnabled = true;
                _message.Text = outcome;
            }
        }
    }

    private async Task PlayFrames(CancellationToken token)
    {
        _message.Text = "正在预生成全部二维码";
        var session = await new RosterTransferService().CreateExportSessionAsync(RosterTransferDocument.FromList(_list), token);
        token.ThrowIfCancellationRequested();
        _image.Effect = null;
        _image.Opacity = 1;
        _stats.IsVisible = true;
        _values[1].Text = $"{1000d / FrameMilliseconds:F1} 帧/秒";
        _values[2].Text = session.PayloadBytes switch
        {
            < 1024 => $"{session.PayloadBytes} B",
            < 1024 * 1024 => $"{session.PayloadBytes / 1024d:F1} KB",
            _ => $"{session.PayloadBytes / (1024d * 1024d):F1} MB"
        };
        _values[3].Text = session.RecordCount.ToString();
        _values[4].Text = session.SessionId[..8];
        _values[5].Text = "正在向其它设备发送";
        ToolTip.SetTip(_values[5], _values[5].Text);
        _message.Text = "";
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(FrameMilliseconds));
        var index = 0;
        do
        {
            token.ThrowIfCancellationRequested();
            SetImage(session.Frames[index]);
            _values[0].Text = $"{index + 1} / {session.Frames.Count}";
            _progress.Value = (double)(index + 1) / session.Frames.Count;
            index = (index + 1) % session.Frames.Count;
        } while (await timer.WaitForNextTickAsync(token));
    }

    private async Task<string> Share(CancellationToken token)
    {
        using var client = TransferKeys.CreateClient();
        var service = new RosterSyncTransferService(client);
        _message.Text = "正在准备加密传输…";
        var transfer = await service.CreateAsync(_list, _mode, token);
        var outcome = "已停止导出";
        try
        {
            token.ThrowIfCancellationRequested();
            if (transfer.PairingUrl != null)
            {
                _image.Opacity = 1;
                _image.Effect = null;
                SetImage(RosterTransferService.PairingQr(transfer.PairingUrl));
                _message.Text = "配对二维码已生成";
            }
            else
            {
                _code.Text = transfer.SessionCode;
                _session.IsVisible = true;
                _message.Text = "会话码已生成";
            }
            _portal.IsVisible = true;
            var remaining = transfer.ExpiresAt - DateTimeOffset.UtcNow;
            if (remaining > TimeSpan.Zero) await Task.Delay(remaining, token);
            outcome = "本次传输已过期";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally
        {
            SetImage(null);
            _code.Text = "";
            _portal.IsVisible = _session.IsVisible = false;
            _message.Text = "正在停止导出…";
            _action.IsEnabled = false;
            try { await service.RevokeAsync(transfer); }
            catch { outcome = "未能确认传输已撤销，传输码将在到期后失效"; }
        }
        return outcome;
    }
}
