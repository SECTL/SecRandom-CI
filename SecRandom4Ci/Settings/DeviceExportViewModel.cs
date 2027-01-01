using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SecRandom4Ci.Rosters;
using SecRandom4Ci.Transfer;

namespace SecRandom4Ci.Settings;

internal sealed partial class DeviceExportViewModel : ObservableObject
{
    private readonly MemberList _list;
    private readonly RosterCloudTransferMode _mode;
    private CancellationTokenSource? _transfer;
    private const int FrameMilliseconds = 150;
    private const string PublicHost = "secrandom.sectl.cn";
    private Bitmap? _qrImage;
    private IEffect? _qrEffect;
    private double _qrOpacity = .35;
    private string _code = "";
    private string _message = "";
    private string _actionLabel = "导出至其它设备";
    private bool _isActionEnabled = true;
    private bool _isSessionVisible;
    private bool _isPortalVisible;
    private bool _isStatsVisible;
    private double _progressValue;
    private string _frameText = "";
    private string _speedText = "";
    private string _sizeText = "";
    private string _countText = "";
    private string _sessionText = "";
    private string _stateText = "";

    public DeviceExportViewModel(MemberList list, RosterCloudTransferMode mode)
    {
        _list = list;
        _mode = mode;
        Reset();
    }

    public Control? Owner { get; set; }
    public bool IsSessionCode => _mode == RosterCloudTransferMode.SessionCode;
    public bool IsQrVisible => _mode != RosterCloudTransferMode.SessionCode;
    public string Title => IsSessionCode ? "会话码导出" : "二维码导出";
    public string PortalHost => PublicHost;

    public Bitmap? QrImage { get => _qrImage; set => SetProperty(ref _qrImage, value); }
    public IEffect? QrEffect { get => _qrEffect; set => SetProperty(ref _qrEffect, value); }
    public double QrOpacity { get => _qrOpacity; set => SetProperty(ref _qrOpacity, value); }
    public string Code { get => _code; set => SetProperty(ref _code, value); }
    public string Message { get => _message; set => SetProperty(ref _message, value); }
    public string ActionLabel { get => _actionLabel; set => SetProperty(ref _actionLabel, value); }
    public bool IsActionEnabled { get => _isActionEnabled; set => SetProperty(ref _isActionEnabled, value); }
    public bool IsSessionVisible { get => _isSessionVisible; set => SetProperty(ref _isSessionVisible, value); }
    public bool IsPortalVisible { get => _isPortalVisible; set => SetProperty(ref _isPortalVisible, value); }
    public bool IsStatsVisible { get => _isStatsVisible; set => SetProperty(ref _isStatsVisible, value); }
    public double ProgressValue { get => _progressValue; set => SetProperty(ref _progressValue, value); }
    public string FrameText { get => _frameText; set => SetProperty(ref _frameText, value); }
    public string SpeedText { get => _speedText; set => SetProperty(ref _speedText, value); }
    public string SizeText { get => _sizeText; set => SetProperty(ref _sizeText, value); }
    public string CountText { get => _countText; set => SetProperty(ref _countText, value); }
    public string SessionText { get => _sessionText; set => SetProperty(ref _sessionText, value); }
    public string StateText { get => _stateText; set => SetProperty(ref _stateText, value); }

    public void Detach()
    {
        _transfer?.Cancel();
        SetImage(null);
        Code = "";
    }

    private void SetImage(byte[]? png)
    {
        var old = QrImage as IDisposable;
        using var stream = png == null ? null : new MemoryStream(png, false);
        QrImage = stream == null ? null : new Bitmap(stream);
        if (old != null) Dispatcher.UIThread.Post(old.Dispose, DispatcherPriority.Background);
    }

    private void Reset()
    {
        IsStatsVisible = IsPortalVisible = IsSessionVisible = false;
        Code = "";
        QrOpacity = .35;
        QrEffect = new BlurEffect { Radius = 9 };
        if (_mode != RosterCloudTransferMode.SessionCode) SetImage(RosterTransferService.PairingQr("SecRandom"));
        Message = _mode == RosterCloudTransferMode.OfflineQr ? "开始导出后，将显示可由其它设备扫描的二维码" :
            "点击导出后，名单会在本机加密并上传至 SecRandom Sync";
        ActionLabel = "导出至其它设备";
    }

    [RelayCommand]
    private void Toggle() => _ = ToggleAsync();

    private async Task ToggleAsync()
    {
        if (_transfer != null)
        {
            IsActionEnabled = false;
            _transfer.Cancel();
            return;
        }
        using var source = new CancellationTokenSource();
        _transfer = source;
        ActionLabel = "停止导出";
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
            if (TopLevel.GetTopLevel(Owner) != null)
            {
                Reset();
                IsActionEnabled = true;
                Message = outcome;
            }
        }
    }

    private async Task PlayFrames(CancellationToken token)
    {
        Message = "正在预生成全部二维码";
        var session = await new RosterTransferService().CreateExportSessionAsync(RosterTransferDocument.FromList(_list), token);
        token.ThrowIfCancellationRequested();
        QrEffect = null;
        QrOpacity = 1;
        IsStatsVisible = true;
        SpeedText = $"{1000d / FrameMilliseconds:F1} 帧/秒";
        SizeText = session.PayloadBytes switch
        {
            < 1024 => $"{session.PayloadBytes} B",
            < 1024 * 1024 => $"{session.PayloadBytes / 1024d:F1} KB",
            _ => $"{session.PayloadBytes / (1024d * 1024d):F1} MB"
        };
        CountText = session.RecordCount.ToString();
        SessionText = session.SessionId[..8];
        StateText = "正在向其它设备发送";
        Message = "";
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(FrameMilliseconds));
        var index = 0;
        do
        {
            token.ThrowIfCancellationRequested();
            SetImage(session.Frames[index]);
            FrameText = $"{index + 1} / {session.Frames.Count}";
            ProgressValue = (double)(index + 1) / session.Frames.Count;
            index = (index + 1) % session.Frames.Count;
        } while (await timer.WaitForNextTickAsync(token));
    }

    private async Task<string> Share(CancellationToken token)
    {
        using var client = TransferKeys.CreateClient();
        var service = new RosterSyncTransferService(client);
        Message = "正在准备加密传输…";
        var transfer = await service.CreateAsync(_list, _mode, token);
        var outcome = "已停止导出";
        try
        {
            token.ThrowIfCancellationRequested();
            if (transfer.PairingUrl != null)
            {
                QrOpacity = 1;
                QrEffect = null;
                SetImage(RosterTransferService.PairingQr(transfer.PairingUrl));
                Message = "配对二维码已生成";
            }
            else
            {
                Code = transfer.SessionCode ?? "";
                IsSessionVisible = true;
                Message = "会话码已生成";
            }
            IsPortalVisible = true;
            var remaining = transfer.ExpiresAt - DateTimeOffset.UtcNow;
            if (remaining > TimeSpan.Zero) await Task.Delay(remaining, token);
            outcome = "本次传输已过期";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally
        {
            SetImage(null);
            Code = "";
            IsPortalVisible = IsSessionVisible = false;
            Message = "正在停止导出…";
            IsActionEnabled = false;
            try { await service.RevokeAsync(transfer); }
            catch { outcome = "未能确认传输已撤销，传输码将在到期后失效"; }
        }
        return outcome;
    }

    [RelayCommand]
    private Task CopyCodeAsync() => CopyTextAsync(Code);

    [RelayCommand]
    private Task CopyLinkAsync() => CopyTextAsync(PublicHost);

    private async Task CopyTextAsync(string? text)
    {
        if (text is not { Length: > 0 } value || TopLevel.GetTopLevel(Owner)?.Clipboard is not { } clipboard) return;
        try { await clipboard.SetTextAsync(value); }
        catch { Message = "无法复制到剪贴板"; }
    }

    [RelayCommand]
    private async Task OpenSiteAsync()
    {
        try
        {
            if (TopLevel.GetTopLevel(Owner) is { } owner &&
                await owner.Launcher.LaunchUriAsync(new Uri("https://secrandom.sectl.cn"))) return;
        }
        catch (Exception) { /* Some platforms have no URI launcher. */ }
        Message = "无法打开浏览器，请手动访问 secrandom.sectl.cn";
    }
}
