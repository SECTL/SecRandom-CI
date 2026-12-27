using ClassIsland.Core.Abstractions.Automation;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Enums;
using ClassIsland.Core.Extensions.Registry;
using ClassIsland.Shared;
using Microsoft.Extensions.DependencyInjection;
using SecRandom.Integration;
using SecRandom.Integration.Client;
using SecRandom4Ci.Enums;
using SecRandom4Ci.Models.Automations.Actions;
using SecRandom4Ci.Models.Automations.Rules;

namespace SecRandom4Ci.Automations;

internal static class AutomationRegistration
{
    internal static void Register(IServiceCollection services)
    {
        services.AddSingleton(sp => sp.GetRequiredService<FlashController>().Results);
        services.AddTrigger<ReceivedNotificationTrigger>();
        services.AddRule<LastCalledPersonRuleSettings, LastCalledPersonRuleSettingsControl>(
            AutomationResults.RuleId, "SecRandom 上次抽到", "\uECF9",
            value => IAppHost.TryGetService<AutomationResults>()?.Matches(value) == true);
        services.AddAction<ResetRecordAction, ResetRecordActionSettingsControl>();
    }

    internal static void Start(AutomationResults results)
    {
        if (IAppHost.TryGetService<IRulesetService>() is { } rules) results.Changed += rules.NotifyStatusChanged;
        if (!IPluginService.LoadedPlugins.Any(p => p.LoadStatus == PluginLoadStatus.Loaded && p.Manifest.Id == "lrs2187.sai")) return;
        try { SaiBlocks.Register(results); }
        catch (Exception e) { System.Diagnostics.Trace.TraceWarning("SuperAutoIsland 积木注册失败：{0}", e.Message); }
    }
}

[TriggerInfo(AutomationResults.TriggerId, "SecRandom 发送最终抽选结果时", "\uECF9")]
internal sealed class ReceivedNotificationTrigger(AutomationResults results) : TriggerBase
{
    public override void Loaded()
    {
        results.Completed -= Trigger;
        results.Completed += Trigger;
    }

    public override void UnLoaded() => results.Completed -= Trigger;
}

[ActionInfo(AutomationResults.ResetId, "重置 SecRandom 记录", "\uED09")]
internal sealed class ResetRecordAction : ActionBase<ResetRecordActionSettings>
{
    protected override async Task OnInvoke()
    {
        await base.OnInvoke();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(InterruptCancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        await ResetAsync(new AutomationClient(), Settings.Mode, timeout.Token);
    }

    internal static Task ResetAsync(AutomationClient client, SecRandomRecordMode mode, CancellationToken token) =>
        client.ResetDrawAsync(mode switch
        {
            SecRandomRecordMode.RollCall => DrawChannel.RollCall,
            SecRandomRecordMode.Lottery => DrawChannel.Lottery,
            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        }, token);
}
