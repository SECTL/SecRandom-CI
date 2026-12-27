using System.IO.Pipes;
using System.Reflection;
using System.Text;
using System.Text.Json;
using SecRandom.Integration;
using SecRandom.Integration.Client;
using SecRandom4Ci.Automations;
using SecRandom4Ci.Enums;
using Xunit;

namespace SecRandom4Ci.Tests;

public sealed class IpcTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("SecRandom.CI-IPC-").FullName;
    private readonly string _pipe = "SecRandom.CI-Test-" + Guid.NewGuid().ToString("N");
    private readonly CancellationTokenSource _timeout = new(TimeSpan.FromSeconds(15));
    public void Dispose()
    {
        _timeout.Cancel();
        _timeout.Dispose();
        Directory.Delete(_directory, true);
    }

    private async Task<JsonElement> Reply(object result)
    {
        using var server = new NamedPipeServerStream(_pipe, PipeDirection.InOut, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await server.WaitForConnectionAsync(_timeout.Token);
        using var reader = new StreamReader(server, Encoding.UTF8, leaveOpen: true);
        using var writer = new StreamWriter(server, new UTF8Encoding(false), leaveOpen: true);
        var request = JsonSerializer.Deserialize<JsonElement>((await reader.ReadLineAsync(_timeout.Token))!);
        await writer.WriteLineAsync(JsonSerializer.Serialize(new { version = request.GetProperty("version"), type = "rpc",
            id = request.GetProperty("id"), ok = true, result }));
        await writer.FlushAsync(_timeout.Token);
        return request;
    }

    [Fact]
    public async Task ToolbarAndMultiPickOnlyIssueQuickDrawRequests()
    {
        var link = new SecRandomLink(_pipe);
        var reply = Reply(new { automationIpcEnabled = true, quickDraw = new { enabled = false, message = "未上课" } });
        var status = await link.ProbeAsync(_timeout.Token);
        Assert.Equal("system.integration.status", (await reply).GetProperty("method").GetString());
        Assert.False(status.Ready);
        Assert.Equal("未上课", status.Hint);
        Assert.True(status.CanReceiveResults);
        reply = Reply(new { automationIpcEnabled = false });
        var disabled = await link.ProbeAsync(_timeout.Token);
        await reply;
        Assert.False(disabled.CanReceiveResults);
        foreach (var descriptor in new[] { "-", "{count?}" })
        {
            reply = Reply(new { methods = new[] { new { method = "draw.quick.trigger", parameters = descriptor } } });
            Assert.Equal(descriptor != "-", await link.SupportsCountAsync(_timeout.Token));
            Assert.Equal("system.capabilities", (await reply).GetProperty("method").GetString());
        }
        foreach (var count in new[] { 1, 5 })
        {
            reply = Reply(new { });
            await link.TriggerAsync(count, _timeout.Token);
            var request = await reply;
            Assert.Equal("draw.quick.trigger", request.GetProperty("method").GetString());
            if (count == 5) Assert.Equal(5, request.GetProperty("params").GetProperty("count").GetInt32());
        }
    }

    [Theory]
    [InlineData(SecRandomRecordMode.RollCall, "draw.rollCall.reset")]
    [InlineData(SecRandomRecordMode.Lottery, "draw.lottery.reset")]
    public async Task ResetActionTargetsOnlyTheSelectedChannel(SecRandomRecordMode mode, string expected)
    {
        var reply = Reply(new { state = "reset" });
        await ResetRecordAction.ResetAsync(new AutomationClient(_pipe), mode, _timeout.Token);
        Assert.Equal(expected, (await reply).GetProperty("method").GetString());
    }

    [Fact]
    public async Task MissingHostDoesNotReportInvalidSdkOrLeaveReceiverPublished()
    {
        await using var linkage = new WindowLinkage((_, _) => true, _directory);
        await linkage.UpdateAsync(true);
        Assert.Contains("未找到 SecRandom 联动服务", linkage.Message);
        Assert.Empty(Directory.GetFiles(_directory));
    }

    [Fact]
    public async Task OfficialReceiverPublishesAndReleasesOneTemporaryLease()
    {
        var host = new IntegrationHostManifest("SecRandom", _pipe, Environment.ProcessId, "test-host", IntegrationProtocol.ProtocolName);
        var path = Path.Combine(_directory, "host.json");
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(host, IntegrationJson.Options));
        await using var linkage = new WindowLinkage((_, _) => true, _directory);
        var acquire = Reply(new { accepted = true });
        await linkage.UpdateAsync(true);
        Assert.Contains("已请求", linkage.Message);
        var request = await acquire;
        Assert.Equal("linkage.acquire", request.GetProperty("method").GetString());
        var lease = request.GetProperty("params").Deserialize<LinkageLeaseRequest>(IntegrationJson.Options)!;
        var key = typeof(NotificationReceiver).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(a => a.Key == "SecRandomIntegrationPublicKey").Value;
        var discovery = new IntegrationDiscovery(_directory, key);
        var manifest = Assert.Single(discovery.Discover());
        Assert.Equal("SecRandom.CI", manifest.AppId);
        Assert.Equal(manifest.InstanceId, lease.InstanceId);
        Assert.Equal(manifest.ProcessId, lease.ProcessId);
        var release = Reply(new { accepted = true });
        await linkage.UpdateAsync(true);
        await linkage.UpdateAsync(false);
        var released = await release;
        Assert.Equal("linkage.release", released.GetProperty("method").GetString());
        Assert.Equal(lease, released.GetProperty("params").Deserialize<LinkageLeaseRequest>(IntegrationJson.Options));
        Assert.Equal(path, Assert.Single(Directory.GetFiles(_directory)));
    }
}
