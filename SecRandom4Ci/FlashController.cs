using System.Text.Json;
using Avalonia.Threading;
using SecRandom.Integration;
using SecRandom.Integration.Client;
using SecRandom4Ci.Automations;
using SecRandom4Ci.Floating;
using SecRandom4Ci.Notifications;
using SecRandom4Ci.Rosters;

namespace SecRandom4Ci;

internal record FlashStatus(bool Ready, string Label, string Hint)
{
    // The host may disable quick draw while still routing roll calls and lotteries here.
    internal bool CanReceiveResults { get; init; } = Ready;
}

internal interface IFlashLink
{
    Task<FlashStatus> ProbeAsync(CancellationToken token);
    Task<bool> SupportsCountAsync(CancellationToken token);
    Task TriggerAsync(int count, CancellationToken token);
}

internal sealed class SecRandomLink(string? pipeName = null) : IFlashLink
{
    private readonly AutomationClient _client = new(pipeName);

    public async Task<FlashStatus> ProbeAsync(CancellationToken token)
    {
        var state = await _client.GetIntegrationStatusAsync(token);
        if (state.TryGetProperty("automationIpcEnabled", out var ipc) && ipc.ValueKind == JsonValueKind.False)
            return new(false, "已禁用", "请在 SecRandom 中开启自动化 IPC");
        if (state.TryGetProperty("quickDraw", out var quick) && quick.TryGetProperty("enabled", out var enabled)
            && !enabled.GetBoolean())
            return new(false, "已禁用", quick.TryGetProperty("message", out var text) && text.GetString() is { } reason
                ? reason : "SecRandom 当前不允许抽取") { CanReceiveResults = true };
        return new(true, "抽取", "单击抽取");
    }

    public async Task<bool> SupportsCountAsync(CancellationToken token)
    {
        var capabilities = await _client.GetCapabilitiesAsync(token);
        return capabilities.TryGetProperty("methods", out var methods) && methods.EnumerateArray().Any(m =>
            m.GetProperty("method").GetString() == "draw.quick.trigger" &&
            m.GetProperty("parameters").GetString()?.Contains("count", StringComparison.Ordinal) == true);
    }

    public async Task TriggerAsync(int count, CancellationToken token)
    {
        if (count == 1) await _client.DrawAsync(DrawChannel.Quick, null, token);
        else await _client.CallAsync("draw.quick.trigger", new { count }, token);
    }
}

// One instance for the entire ClassIsland lifetime. Closing the floating window must not
// cancel an already dispatched request or release the draw gate while it may still be running.
public sealed class FlashController : IDisposable
{
    internal RosterStore Store { get; }
    internal AutomationResults Results { get; } = new();
    internal Preferences Settings => Store.Settings;
    internal FlashStatus Status { get; private set; } = new(false, "连接中", "正在检查 SecRandom 状态");
    internal event Action? Changed;
    internal event Action<IReadOnlyList<string>, ResultAnimation?>? IslandResult;
    internal DrawResultWindow? ResultWindow { get; private set; }
    private readonly IFlashLink _link;
    private readonly WindowLinkage _linkage;
    internal string LinkageStatus => _linkage.Message;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly DispatcherTimer _timer = new();
    private FlashWindow? _window;
    private long _generation;
    private bool _drawing, _checking, _started, _disposed;
    private long _nextClick;

    internal FlashController(RosterStore store, IFlashLink link, string? integrationDirectory = null)
    {
        Store = store;
        _link = link;
        _linkage = new(PresentResult, integrationDirectory, Results.AcceptLinked);
        _timer.Tick += async (_, _) => await RefreshAsync();
    }

    internal void Start()
    {
        if (_started || _disposed) return;
        _started = true;
        Apply();
    }

    internal void Configure(Preferences options)
    {
        if (_drawing) throw new InvalidOperationException("请等待本次抽取结束");
        var previous = Settings;
        Store.Configure(options);
        if (previous.Linked != options.Linked || !options.Channels.HasFlag(ResultChannels.Floating))
            ResultWindow?.Close();
        // Roster edits can change availability without changing the preferences. A visual
        // adjustment, however, must not interrupt a probe or renew a linkage lease.
        if (previous != options && previous.Linked == options.Linked && previous.ShowFloat == options.ShowFloat &&
            previous.HideHostFloat == options.HideHostFloat && previous.LongPress == options.LongPress)
        {
            _window?.ApplySettings();
            Changed?.Invoke();
            return;
        }
        Apply();
    }

    private void Apply()
    {
        ++_generation;
        _checking = false;
        _timer.Stop();
        if (Settings.Linked) Display(new(false, "连接中", "正在检查 SecRandom 状态"));
        if (_started && Settings.ShowFloat)
        {
            _window ??= new FlashWindow(this);
            _window.ApplySettings();
            if (!_window.IsVisible) _window.Show();
        }
        else if (_window != null) { _window.Close(); _window = null; }
        if (!Settings.Linked) _ = _linkage.UpdateAsync(false);
        _ = RefreshAsync();
    }

    private void Display(FlashStatus status)
    {
        Status = status;
        Changed?.Invoke();
    }

    private void Schedule(int seconds)
    {
        if (!_started || _disposed) return;
        _timer.Stop();
        _timer.Interval = TimeSpan.FromSeconds(seconds);
        _timer.Start();
    }

    private FlashStatus LocalStatus() => Store.LoadError != null ? new(false, "读取失败", Store.LoadError)
        : Store.Active.Available == 0 ? new(false, "无名单", "请在插件设置的名单管理中添加并启用成员")
        : new(true, "抽取", $"单击从“{Store.Active.Name}”抽取" + (Settings.LongPress ? "，长按选择人数" : ""));

    internal async Task RefreshAsync()
    {
        if (_disposed || _drawing || _checking) return;
        _timer.Stop();
        if (!Settings.Linked) { Display(LocalStatus()); return; }
        _checking = true;
        var generation = _generation;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));
        FlashStatus state;
        try { state = await _link.ProbeAsync(timeout.Token); }
        catch (AutomationException e) { state = Failure(e); }
        catch { state = new(false, "未连接", "请启动 SecRandom 并开启自动化 IPC"); }
        if (generation != _generation) return;
        if (_started)
        {
            await _linkage.UpdateAsync(state.CanReceiveResults, state.Ready && Settings.HideHostFloat && Settings.ShowFloat);
            if (generation != _generation) return;
        }
        _checking = false;
        Display(state.Ready && Settings.LongPress ? state with { Hint = state.Hint + "，长按选择人数" } : state);
        Schedule(state.Ready ? 15 : 5);
    }

    private static FlashStatus Failure(AutomationException e) => new(false, e.Code switch
    {
        "busy" => "忙碌中",
        "feature_disabled" or "ipc_disabled" or "oobe_required" or "blocked_by_class_time" or "draw_locked"
            or "authorization_denied" => "已禁用",
        "timeout" => "未确认",
        _ => "抽取失败"
    }, e.Code == "timeout" ? "请检查 SecRandom 记录，未自动重试" : e.Error.Message);

    internal async Task DrawAsync(int count)
    {
        if (_disposed || _drawing || !Status.Ready || count is < 1 or > 5 || Environment.TickCount64 < _nextClick) return;
        ++_generation;
        _drawing = true;
        _checking = false;
        _timer.Stop();
        var ready = Status;
        Display(new(false, "抽取中", "请等待抽取完成"));
        var sent = false;
        try
        {
            if (Settings.Linked)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(3));
                if (count > 1 && !await _link.SupportsCountAsync(timeout.Token))
                {
                    Display(new(true, "仅单人", "当前 SecRandom 未声明支持多人抽取，请升级本体或单击抽取"));
                    return;
                }
                timeout.CancelAfter(TimeSpan.FromSeconds(60));
                sent = true;
                await _link.TriggerAsync(count, timeout.Token);
                if (!_disposed) Display(ready);
            }
            else
            {
                var names = Store.DrawRound(count, out var result);
                Results.AcceptLocal(result);
                Display(LocalStatus());
                if (!PresentResult(names))
                    Display(new(false, "已抽取", $"提醒显示失败，本次结果为 {string.Join("、", names)}"));
            }
        }
        catch (AutomationException e) { if (!_disposed) Display(Failure(e)); }
        catch (Exception e)
        {
            if (!_disposed) Display(sent ? new(false, "未确认", "请检查 SecRandom 抽取记录，未自动重试")
                : Settings.Linked ? new(false, "未连接", "未能确认本体支持多人抽取，未发起请求")
                : new(false, "抽取失败", e.Message));
        }
        finally
        {
            _drawing = false;
            _nextClick = Environment.TickCount64 + 300;
            if (Settings.Linked || !Status.Ready) Schedule(Status.Ready ? 15 : 5);
        }
    }

    // Both destinations consume the same committed round. Never retry a draw on display failure.
    private bool PresentResult(IReadOnlyList<string> names, ResultAnimation? animation = null)
    {
        if (_disposed || names.Count == 0) return false;
        var shown = false;
        if (Settings.Channels.HasFlag(ResultChannels.Island) && IslandResult is { } island)
        {
            try { island(names, animation); shown = true; }
            catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("ClassIsland 提醒失败：{0}", ex.Message); }
        }
        if (Settings.Channels.HasFlag(ResultChannels.Floating))
        {
            try
            {
                if (ResultWindow == null)
                {
                    ResultWindow = new DrawResultWindow();
                    ResultWindow.Closed += (_, _) => ResultWindow = null;
                }
                ResultWindow.Present(names, Settings.ResultSeconds, animation);
                shown = true;
            }
            catch (Exception ex)
            {
                ResultWindow?.Close();
                System.Diagnostics.Trace.TraceWarning("SecRandom 浮窗通知失败：{0}", ex.Message);
            }
        }
        return shown;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ++_generation;
        _timer.Stop();
        _lifetime.Cancel();
        _lifetime.Dispose();
        _window?.Close();
        ResultWindow?.Close();
        _ = _linkage.DisposeAsync();
    }
}
