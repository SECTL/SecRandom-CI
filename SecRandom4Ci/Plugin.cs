using Avalonia.Controls;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Extensions.Registry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SecRandom.Integration;
using SecRandom.Integration.Client;

namespace SecRandom4Ci;

[PluginEntrance]
public sealed class Plugin : PluginBase
{
    public override void Initialize(HostBuilderContext context, IServiceCollection services) =>
        services.AddComponent<QuickDrawComponent>();
}

[ComponentInfo("33074abc-9908-4a79-a752-587776d64435", "SecRandom 闪抽", "\uECF9", "使用 SecRandom 当前名单和通知设置闪抽。")]
public sealed class QuickDrawComponent : ComponentBase
{
    private readonly Button _button = new() { Content = "连接中", MinWidth = 64, IsEnabled = false };
    private readonly DispatcherTimer _timer = new();
    private readonly AutomationClient _client = new();
    private CancellationTokenSource? _lifetime;
    private bool _drawing;
    private bool _checking;
    private long _generation;

    public QuickDrawComponent()
    {
        Content = _button;
        _button.Click += async (_, _) => await RunAsync(true);
        _timer.Tick += async (_, _) => await RunAsync(false);
        AttachedToVisualTree += async (_, _) =>
        {
            _lifetime = new();
            Display(false, "连接中", "正在检查 SecRandom 状态。");
            _timer.Interval = TimeSpan.FromSeconds(5);
            _timer.Start();
            await RunAsync(false);
        };
        DetachedFromVisualTree += (_, _) =>
        {
            _timer.Stop();
            ++_generation;
            _lifetime?.Cancel();
            _lifetime?.Dispose();
            _lifetime = null;
            _drawing = _checking = false;
        };
    }

    private async Task RunAsync(bool draw)
    {
        if (_lifetime is null || _drawing || (draw ? !_button.IsEnabled : _checking)) return;
        var generation = ++_generation;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(draw ? 60 : 2));
        if (draw)
        {
            _drawing = true;
            Display(false, "抽取中", "请等待 SecRandom 返回结果");
        }
        else _checking = true;
        try
        {
            if (draw) await _client.DrawAsync(DrawChannel.Quick, null, timeout.Token);
            else
            {
                var state = await _client.GetIntegrationStatusAsync(timeout.Token);
                if (generation != _generation) return;
                if (state.TryGetProperty("quickDraw", out var quick) && quick.TryGetProperty("enabled", out var enabled)
                    && !enabled.GetBoolean())
                {
                    Display(false, "已禁用", quick.TryGetProperty("message", out var text) ? text.GetString() : null);
                    return;
                }
            }
            if (generation == _generation) Display(true, "闪抽", "使用 SecRandom 闪抽");
        }
        catch (AutomationException ex)
        {
            if (generation != _generation) return;
            var blocked = ex.Code is "feature_disabled" or "ipc_disabled" or "oobe_required";
            Display(!blocked, blocked ? "已禁用" : "抽取失败", ex.Error.Message);
        }
        catch (Exception)
        {
            if (generation == _generation)
                Display(false, draw ? "未确认" : "未连接", draw ? "请检查 SecRandom 抽取记录，未自动重试。" : "请启动 SecRandom 并开启自动化 IPC。");
        }
        finally
        {
            if (generation == _generation) _drawing = _checking = false;
        }
    }

    private void Display(bool enabled, string label, string? reason)
    {
        _button.Content = label;
        _button.IsEnabled = enabled;
        ToolTip.SetTip(this, reason ?? "当前无法闪抽");
        _timer.Interval = TimeSpan.FromSeconds(enabled && label == "闪抽" ? 15 : 5);
    }
}
