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
