using System.Text.Json;
using SecRandom.Integration;
using SecRandom.Integration.Client;

namespace SecRandom4Ci;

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
