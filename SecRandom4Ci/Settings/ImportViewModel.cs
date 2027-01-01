using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentAvalonia.UI.Controls;
using SecRandom4Ci.Rosters;
using SecRandom4Ci.Transfer;

namespace SecRandom4Ci.Settings;

internal sealed partial class ImportViewModel : ObservableObject
{
    private const string Ready = "等待摄像头扫描二维码";
    private static readonly string[] Modes = ["Excel/CSV", "扫码快速导入", "无网扫码导入", "会话码导入", "粘贴导入"];
    private readonly MemberList _target;
    private readonly Action<ImportPlan?> _finish;
    private CancellationTokenSource _operation = new();
    private List<Member>? _incoming;
    private RosterImportRegionSelector? _region;
    private RosterTransferService _qr = new();
    private RosterTransferService.RosterQrImportAccumulator? _frames;
    private int _modeIndex;
    private string _message = "";
    private string _fileName = "尚未选择文件";
    private bool _isRegionVisible;
    private string _pasteText = "";
    private string _sessionCode = "";
    private bool _resultsVisible;
    private Member[]? _previewRows;
    private bool _isSubmitEnabled;
    private Bitmap? _scannerImage;
    private string[] _cameraNames = [];
    private int _cameraIndex = -1;
    private bool _cameraVisible;
    private bool _isScannerBusy;
    private double _scannerProgress;
    private string _scannerStat0 = "-";
    private string _scannerStat1 = "-";
    private string _scannerStat2 = "-";
    private string _scannerStat3 = "0/0/0";
    private string _scannerStat4 = "-";
    private string _scannerStat5 = "-";
    private string _scannerInput = "";
    private bool _isManualExpanded;
    private enum SourceMode { File, QuickQr, OfflineQr, Session, Paste }

    public ImportViewModel(MemberList target, Action<ImportPlan?> finish)
    {
        _target = target;
        _finish = finish;
        SelectMode(SourceMode.File);
    }

    public Control? Owner { get; set; }
    public string TargetText => $"目标名单：{_target.Name}";
    public string[] ModeOptions { get; } = Modes;
    public RosterImportRegionSelector? Region { get => _region; set => SetProperty(ref _region, value); }
    public bool IsFileMode => _modeIndex == 0;
    public bool IsScannerMode => _modeIndex is 1 or 2;
    public bool IsOfflineQr => _modeIndex == 2;
    public bool IsSessionMode => _modeIndex == 3;
    public bool IsPasteMode => _modeIndex == 4;
    public string ManualHeader => IsOfflineQr ? "粘贴离线二维码文本" : "粘贴快捷传输链接";
    public string ManualWatermark => IsOfflineQr ? "离线二维码文本，每行一帧" : "快捷传输链接";
    public bool StopVisible => _isScannerBusy;
    public bool ActionsVisible => !_isScannerBusy;
    public bool CameraEnabled => !_isScannerBusy;
    public bool ResetEnabled => !_isScannerBusy;
    public bool ReceiveEnabled => !_isScannerBusy;
    public bool ResetVisible => IsOfflineQr;

    public int ModeIndex
    {
        get => _modeIndex;
        set
        {
            if (!SetProperty(ref _modeIndex, value)) return;
            OnPropertyChanged(nameof(IsFileMode));
            OnPropertyChanged(nameof(IsScannerMode));
            OnPropertyChanged(nameof(IsOfflineQr));
            OnPropertyChanged(nameof(IsSessionMode));
            OnPropertyChanged(nameof(IsPasteMode));
            OnPropertyChanged(nameof(ManualHeader));
            OnPropertyChanged(nameof(ManualWatermark));
            OnPropertyChanged(nameof(ResetVisible));
            SelectMode((SourceMode)value);
        }
    }

    public string Message { get => _message; set => SetProperty(ref _message, value); }
    public string FileName { get => _fileName; set => SetProperty(ref _fileName, value); }
    public bool IsRegionVisible { get => _isRegionVisible; set => SetProperty(ref _isRegionVisible, value); }
    public bool ResultsVisible { get => _resultsVisible; set => SetProperty(ref _resultsVisible, value); }
    public Member[]? PreviewRows { get => _previewRows; set => SetProperty(ref _previewRows, value); }
    public bool IsSubmitEnabled { get => _isSubmitEnabled; set => SetProperty(ref _isSubmitEnabled, value); }
    public Bitmap? ScannerImage { get => _scannerImage; set => SetProperty(ref _scannerImage, value); }
    public string[] CameraNames { get => _cameraNames; set => SetProperty(ref _cameraNames, value); }
    public int CameraIndex { get => _cameraIndex; set => SetProperty(ref _cameraIndex, value); }
    public bool CameraVisible { get => _cameraVisible; set => SetProperty(ref _cameraVisible, value); }
    public double ScannerProgress { get => _scannerProgress; set => SetProperty(ref _scannerProgress, value); }
    public string ScannerStat0 { get => _scannerStat0; set => SetProperty(ref _scannerStat0, value); }
    public string ScannerStat1 { get => _scannerStat1; set => SetProperty(ref _scannerStat1, value); }
    public string ScannerStat2 { get => _scannerStat2; set => SetProperty(ref _scannerStat2, value); }
    public string ScannerStat3 { get => _scannerStat3; set => SetProperty(ref _scannerStat3, value); }
    public string ScannerStat4 { get => _scannerStat4; set => SetProperty(ref _scannerStat4, value); }
    public string ScannerStat5 { get => _scannerStat5; set => SetProperty(ref _scannerStat5, value); }
    public string ScannerInput { get => _scannerInput; set => SetProperty(ref _scannerInput, value ?? ""); }
    public bool IsManualExpanded { get => _isManualExpanded; set => SetProperty(ref _isManualExpanded, value); }

    public string PasteText
    {
        get => _pasteText;
        set
        {
            if (!SetProperty(ref _pasteText, value ?? "")) return;
            if (!IsPasteMode) return;
            IsRegionVisible = false;
            Preview(null, "");
        }
    }

    public string SessionCode
    {
        get => _sessionCode;
        set
        {
            var code = RosterSyncTransferService.NormalizeSessionCode(value);
            if (!SetProperty(ref _sessionCode, code)) return;
            CancelOperation();
            Preview(null, "");
            if (code.Length != 12) return;
            Message = "正在验证会话码";
            Run(token => ReceiveCloud(code, true, token));
        }
    }

    public void Detach() => _operation.Cancel();

    [RelayCommand]
    private void Cancel() => _finish(null);

    [RelayCommand]
    private void PickWorkbook() => Run(PickWorkbookAsync);

    [RelayCommand]
    private void PreviewPaste()
    {
        try { OpenSheets([Spreadsheet.ParseText(PasteText ?? "")]); }
        catch (Exception ex) { Preview(null, ex.Message); }
    }

    [RelayCommand]
    private async Task SubmitAsync()
    {
        if (_incoming is not { Count: > 0 } rows || TopLevel.GetTopLevel(Owner) is not { } owner) return;
        var token = _operation.Token;
        IsSubmitEnabled = false;
        try
        {
            var duplicates = Duplicate.Keep;
            var names = rows.Where(m => m.Name.Length > 0).GroupBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1).Select(g => g.Key).Order().ToArray();
            if (names.Length > 0)
            {
                var dialog = new ContentDialog
                {
                    Title = "发现重复名称",
                    Content = new RosterDialogContent
                    {
                        DataContext = new RosterDialogMessageViewModel
                        {
                            Message = $"以下 {names.Length} 个名称重复：\n{string.Join('\n', names.Take(10))}\n\n" +
                                      "可以保留重名并继续导入，系统会用内部标识区分记录"
                        }
                    },
                    PrimaryButtonText = "保留重名导入",
                    SecondaryButtonText = "自动重命名",
                    CloseButtonText = "返回修改",
                    DefaultButton = ContentDialogButton.Primary
                };
                var result = await dialog.ShowAsync(owner);
                if (result == ContentDialogResult.None || token.IsCancellationRequested) return;
                if (result == ContentDialogResult.Secondary) duplicates = Duplicate.Rename;
            }

            var replace = true;
            if (_target.Rows.Count > 0)
            {
                var dialog = new ContentDialog
                {
                    Title = "覆盖当前名单",
                    Content = new RosterDialogContent
                    {
                        DataContext = new RosterDialogMessageViewModel
                        {
                            Message = $"当前名单已有 {_target.Rows.Count} 名成员，本次将导入 {rows.Count} 名成员\n" +
                                      "覆盖导入会替换当前名单内容，追加导入会保留原有成员"
                        }
                    },
                    PrimaryButtonText = "覆盖导入",
                    SecondaryButtonText = "追加导入",
                    CloseButtonText = "取消",
                    DefaultButton = ContentDialogButton.Close
                };
                var result = await dialog.ShowAsync(owner);
                if (result == ContentDialogResult.None || token.IsCancellationRequested) return;
                replace = result == ContentDialogResult.Primary;
            }

            var conflict = Conflict.Reject;
            var existing = replace ? Array.Empty<Member>() : _target.Rows.ToArray();
            var numbers = existing.Concat(rows).Select(m => m.Number.Trim()).Where(n => n.Length > 0)
                .GroupBy(n => n, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToArray();
            var overlap = names.Length == 0 && existing.Select(m => m.Name.Trim()).Where(n => n.Length > 0)
                .Intersect(rows.Select(m => m.Name), StringComparer.OrdinalIgnoreCase).Any();
            if (numbers.Length > 0 || overlap)
            {
                var conflictModel = new ImportConflictDialogViewModel(numbers, overlap);
                var dialog = new ContentDialog
                {
                    Title = "处理名单冲突",
                    Content = new ImportConflictDialog { DataContext = conflictModel },
                    PrimaryButtonText = "导入",
                    CloseButtonText = "取消",
                    DefaultButton = ContentDialogButton.Close
                };
                if (await dialog.ShowAsync(owner) != ContentDialogResult.Primary || token.IsCancellationRequested) return;
                if (numbers.Length > 0) conflict = conflictModel.NumberIndex switch
                {
                    1 => Conflict.Clear,
                    2 => Conflict.Update,
                    _ => Conflict.Skip
                };
                if (overlap) duplicates = (Duplicate)conflictModel.NameIndex;
            }
            if (ReferenceEquals(_incoming, rows) && !token.IsCancellationRequested)
                _finish(ImportPlan.Prepare(_target.Rows, rows, replace, conflict, duplicates));
        }
        catch (InvalidDataException ex) { Message = ex.Message; }
        finally { IsSubmitEnabled = _incoming is { Count: > 0 }; }
    }

    [RelayCommand]
    private void StartScan() => Run(ScanAsync);

    [RelayCommand]
    private void ChooseQrImage() => Run(ChooseQrImageAsync);

    [RelayCommand]
    private void StopScan()
    {
        CancelOperation();
        Message = Ready;
    }

    [RelayCommand]
    private void ResetFrames()
    {
        CancelOperation();
        _frames = null;
        ScannerProgress = 0;
        ScannerStat0 = "-";
        ScannerStat1 = "-";
        ScannerStat2 = "-";
        ScannerStat3 = "0/0/0";
        ScannerStat4 = "-";
        ScannerStat5 = "-";
        ScannerInput = "";
        Preview(null, Ready);
    }

    [RelayCommand]
    private void ReceiveManual() => Run(async token =>
    {
        var data = (ScannerInput ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        await ReadAsync(data, token);
    });

    private void SelectMode(SourceMode mode)
    {
        CancelOperation();
        Region?.Clear();
        IsRegionVisible = mode == SourceMode.File;
        Preview(null, "");
        switch (mode)
        {
            case SourceMode.File:
                Message = "请选择文件后确认列映射";
                FileName = "尚未选择文件";
                break;
            case SourceMode.Paste:
                _pasteText = "";
                OnPropertyChanged(nameof(PasteText));
                break;
            case SourceMode.Session:
                _sessionCode = "";
                OnPropertyChanged(nameof(SessionCode));
                break;
            default:
                _qr = new RosterTransferService();
                _frames = null;
                ResetScanner();
                Message = Ready;
                break;
        }
    }

    private void ResetScanner()
    {
        SetScannerBusy(false);
        CameraNames = [];
        CameraIndex = -1;
        CameraVisible = false;
        (ScannerImage as IDisposable)?.Dispose();
        ScannerImage = null;
        ScannerInput = "";
        ScannerProgress = 0;
        ScannerStat0 = "-";
        ScannerStat1 = "-";
        ScannerStat2 = "-";
        ScannerStat3 = "0/0/0";
        ScannerStat4 = "-";
        ScannerStat5 = "-";
        IsManualExpanded = false;
    }

    private void SetScannerBusy(bool busy)
    {
        if (_isScannerBusy == busy) return;
        _isScannerBusy = busy;
        OnPropertyChanged(nameof(StopVisible));
        OnPropertyChanged(nameof(ActionsVisible));
        OnPropertyChanged(nameof(CameraEnabled));
        OnPropertyChanged(nameof(ResetEnabled));
        OnPropertyChanged(nameof(ReceiveEnabled));
    }

    private async Task PickWorkbookAsync(CancellationToken token)
    {
        var provider = TopLevel.GetTopLevel(Owner)!.StorageProvider;
        var files = await provider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "选择成员名单文件",
            FileTypeFilter = [new FilePickerFileType("Excel 或 CSV") { Patterns = ["*.xlsx", "*.xls", "*.csv"] }]
        });
        token.ThrowIfCancellationRequested();
        if (files.Count == 0) return;
        FileName = files[0].Name;
        Region?.Clear();
        Preview(null, "正在读取…");
        await using var stream = await files[0].OpenReadAsync();
        if (stream.CanSeek && stream.Length > 32 * 1024 * 1024) throw new InvalidDataException("名单文件不能超过 32 MB");
        var sheets = await Task.Run(() => Spreadsheet.Read(stream, files[0].Name), token);
        token.ThrowIfCancellationRequested();
        OpenSheets(sheets);
    }

    private void OpenSheets(List<Sheet> sheets)
    {
        var available = sheets.Where(s => s.Rows.Count > 0).ToList();
        if (available.Count == 0) throw new InvalidDataException("请先选择或粘贴名单");
        IsRegionVisible = true;
        Region?.Load(available);
    }

    public void Preview(List<Member>? rows, string status)
    {
        _incoming = rows;
        ResultsVisible = rows != null;
        PreviewRows = rows?.Take(3).ToArray();
        IsSubmitEnabled = rows is { Count: > 0 };
        Message = rows == null ? status : IsRegionVisible
            ? $"已读取 {rows.Count} 行，标签自动按逗号、顿号、分号、空白、竖线或斜杠等拆分并去重"
            : $"已接收 {rows.Count} 条名单记录，可以导入";
    }

    private async Task ChooseQrImageAsync(CancellationToken token)
    {
        var files = await TopLevel.GetTopLevel(Owner)!.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "选择二维码图片",
            AllowMultiple = IsOfflineQr,
            FileTypeFilter = [new FilePickerFileType("二维码图片") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp"] }]
        });
        token.ThrowIfCancellationRequested();
        if (files.Count == 0) return;
        var texts = new List<string>();
        foreach (var file in files)
        {
            await using var stream = await file.OpenReadAsync();
            if (await _qr.DecodeQrTextAsync(stream, token) is { } text) texts.Add(text);
        }
        await ReadAsync(texts, token);
    }

    private async Task ScanAsync(CancellationToken token)
    {
        SetScannerBusy(true);
        Preview(null, "正在启动摄像头…");
        try
        {
            var cameras = await Task.Run(QrCamera.List, token);
            token.ThrowIfCancellationRequested();
            if (cameras.Length == 0) throw new InvalidOperationException("没有可用的摄像头，请检查权限或选择二维码图片");
            var index = Math.Clamp(CameraIndex, 0, cameras.Length - 1);
            CameraNames = cameras.Select(c => c.Name).ToArray();
            CameraIndex = index;
            CameraVisible = cameras.Length > 1;
            Message = Ready;
            string? link = null;
            await foreach (var frame in cameras[index].Frames(token))
            {
                token.ThrowIfCancellationRequested();
                using var stream = new MemoryStream(frame, false);
                var old = ScannerImage;
                ScannerImage = Bitmap.DecodeToWidth(stream, 480);
                (old as IDisposable)?.Dispose();
                stream.Position = 0;
                var text = await _qr.DecodeQrTextAsync(stream, token);
                if (text == null) continue;
                if (IsOfflineQr && text.StartsWith("SRQR2", StringComparison.Ordinal))
                {
                    await ReadAsync([text], token);
                    if (_incoming != null) break;
                }
                else if (!IsOfflineQr && RosterSyncTransferService.IsQuickPairing(text)) { link = text; break; }
            }
            if (link != null) await ReadAsync([link], token);
        }
        finally
        {
            (ScannerImage as IDisposable)?.Dispose();
            ScannerImage = null;
            SetScannerBusy(false);
        }
    }

    private async Task ReadAsync(IReadOnlyList<string> data, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (data.Count == 0) throw new InvalidDataException("未识别到二维码，请选择清晰完整的图片或填写传输内容");
        Preview(null, "正在接收二维码数据");
        if (!IsOfflineQr)
        {
            if (data.Count != 1) throw new InvalidDataException("请一次接收一份名单");
            await ReceiveCloud(data[0], false, token);
            return;
        }
        _frames ??= _qr.CreateImportAccumulator();
            var frames = _frames!;
        foreach (var text in data.OrderByDescending(t => t.StartsWith("SRQR2M|", StringComparison.Ordinal))) frames.Add(text);
        ScannerStat3 = $"{frames.AcceptedFrames}/{frames.DuplicateFrames}/{frames.RejectedFrames}";
        if (frames.TotalFrames == 0)
        {
            Message = "请先扫描本次传输的首帧，确认二维码版本和校验密钥一致";
            return;
        }
        var elapsed = Math.Max(0, (DateTimeOffset.UtcNow - frames.StartedAt).TotalSeconds);
        ScannerProgress = (double)frames.AcceptedFrames / frames.TotalFrames;
        ScannerStat0 = $"{frames.AcceptedFrames} / {frames.TotalFrames}";
        ScannerStat1 = $"{frames.AcceptedFrames / Math.Max(.1, elapsed):F1} 帧/秒";
        ScannerStat2 = $"{frames.ReceivedBytes} B / {frames.PayloadLength} B";
        ScannerStat4 = frames.SessionId[..8];
        ScannerStat5 = $"{elapsed:F1} s";
        if (!frames.IsComplete) return;
        var document = frames.GetCompletedDocument();
        _frames = null;
        ReceiveDocument(document);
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

    private void CancelOperation()
    {
        _operation.Cancel();
        _operation.Dispose();
        _operation = new CancellationTokenSource();
    }

    private async void Run(Func<CancellationToken, Task> action)
    {
        CancelOperation();
        var token = _operation.Token;
        try { await action(token); }
        catch (Exception) when (token.IsCancellationRequested) { }
        catch (OperationCanceledException) { Preview(null, "接收已取消或超时"); }
        catch (Exception ex) { Preview(null, $"导入失败\n{ex.Message}"); }
    }
}
