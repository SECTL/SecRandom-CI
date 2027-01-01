using ClassIsland.Core.Abstractions.Automation;
using ClassIsland.Core.Attributes;
using SecRandom.Integration;
using SecRandom.Integration.Client;
using SecRandom4Ci.Enums;
using SecRandom4Ci.Models.Automations.Actions;

namespace SecRandom4Ci.Automations;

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
