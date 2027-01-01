using ClassIsland.Core.Abstractions.Automation;
using ClassIsland.Core.Attributes;

namespace SecRandom4Ci.Automations;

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
