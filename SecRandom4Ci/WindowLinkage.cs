using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Avalonia.Threading;
using SecRandom.Integration;
using SecRandom.Integration.Client;
using SecRandom4Ci.Notifications;

namespace SecRandom4Ci;

// The host only suppresses windows after verifying the signed SDK, process and user-approved pairing.
// Never change its persistent visibility or issue a window.hide command.
internal sealed class WindowLinkage(Func<IReadOnlyList<string>, ResultAnimation?, bool> notify, string? directory = null,
    Action<DrawResult>? committed = null) : IAsyncDisposable
{
    private const string AppId = "SecRandom.CI";
    private readonly string _directory = new IntegrationDiscovery(directory).DirectoryPath;
    private readonly SemaphoreSlim _gate = new(1);
    private NotificationReceiver? _receiver;
    private IAsyncDisposable? _lease;
    private string? _endpoint;
    private volatile bool _enabled;
    private volatile bool _disposed;
    internal string Message { get; private set; } = "";

    public async Task UpdateAsync(bool enabled, bool hideHost = true)
    {
        _enabled = enabled && !_disposed;
        var hostPath = Path.Combine(_directory, "host.json");
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!_enabled)
            {
                await StopAsync().ConfigureAwait(false);
                Message = "";
                return;
            }
            if (_receiver == null)
            {
                var sdk = typeof(NotificationReceiver).Assembly;
                var proof = Path.Combine(Path.GetDirectoryName(sdk.Location)!, "SecRandom.Integration.Client.official-proof.json");
                var receiver = new NotificationReceiver(new NotificationReceiverOptions(AppId, "ClassIsland 抽取",
                    sdk.GetName().Version!.ToString(), proof, _directory));
                receiver.NotificationReceived += ReceiveAsync;
                try { await receiver.StartAsync().ConfigureAwait(false); }
                catch { await receiver.DisposeAsync().ConfigureAwait(false); throw; }
                _receiver = receiver;
            }
            var host = JsonSerializer.Deserialize<IntegrationHostManifest>(await File.ReadAllTextAsync(hostPath).ConfigureAwait(false), IntegrationJson.Options);
            if (host == null || !IntegrationDiscovery.IsProcessAlive(host.ProcessId)) throw new IOException();
            // Receiving explicitly routed results does not require a window-hiding lease.
            if (!hideHost)
            {
                await ReleaseAsync().ConfigureAwait(false);
                Message = "";
                return;
            }
            if (_lease != null && host.Endpoint == _endpoint) return;
            await ReleaseAsync().ConfigureAwait(false);
            // SDK 1.2 assigns the instance ID on publication. Only use the manifest for this exact live receiver.
            var file = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(AppId))).ToLowerInvariant() + ".json";
            var manifest = JsonSerializer.Deserialize<IntegrationManifest>(await File.ReadAllTextAsync(Path.Combine(_directory, file))
                .ConfigureAwait(false), IntegrationJson.Options);
            if (manifest == null || manifest.AppId != AppId || manifest.ProcessId != Environment.ProcessId
                || manifest.Endpoint != _receiver.PipeName) throw new InvalidDataException();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            _lease = await new IntegrationIpcClient().AcquireLinkageAsync(AppId, manifest.InstanceId, hostPath, timeout.Token)
                .ConfigureAwait(false);
            _endpoint = host.Endpoint;
            Message = "已请求本体临时收起浮窗";
        }
        catch (Exception ex)
        {
            var receiverFailed = _receiver == null || ex is InvalidDataException;
            var missingHost = !File.Exists(hostPath);
            if (receiverFailed || missingHost) await StopAsync().ConfigureAwait(false);
            Message = receiverFailed ? "无法启动通知接收，请检查插件的 SDK 和签名证明"
                : missingHost ? "未找到 SecRandom 联动服务，请检查本体是否已启动"
                : !hideHost ? "无法连接 SecRandom 通知服务，请刷新状态"
                : "请在 SecRandom 的第三方联动中配对插件并允许临时隐藏悬浮窗";
        }
        finally { _gate.Release(); }
    }

    private async Task<bool> ReceiveAsync(DrawResult result, CancellationToken token)
    {
        if (result.Members is not { Count: > 0 } || token.IsCancellationRequested) return false;
        // Only receives a result when the user explicitly selects this SDK notification channel in SecRandom.
        return await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (_disposed || !_enabled || token.IsCancellationRequested) return false;
            committed?.Invoke(result);
            return notify(result.Members.Select(m => m.Name).ToArray(), AnimationContract.Get(result));
        });
    }

    private async Task ReleaseAsync()
    {
        if (_lease == null) return;
        var lease = _lease;
        _lease = null;
        _endpoint = null;
        try { await lease.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(4)).ConfigureAwait(false); }
        catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("SecRandom linkage release: {0}", ex.Message); }
    }

    private async Task StopAsync()
    {
        await ReleaseAsync().ConfigureAwait(false);
        if (_receiver == null) return;
        var receiver = _receiver;
        _receiver = null;
        receiver.NotificationReceived -= ReceiveAsync;
        try { await receiver.DisposeAsync().ConfigureAwait(false); }
        catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("SecRandom receiver close: {0}", ex.Message); }
    }

    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        await UpdateAsync(false).ConfigureAwait(false);
    }
}
