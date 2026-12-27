using System.Diagnostics;
using SecRandom.Integration;
using SecRandom4Ci.Models.Automations.Rules;
using SecRandom4Ci.Notifications;

namespace SecRandom4Ci.Automations;

// Feed the rule, trigger and data block from the same committed round on the UI thread.
internal sealed class AutomationResults
{
    internal const string RuleId = "secrandom4ci.rules.lastCalledPerson";
    internal const string TriggerId = "secrandom4ci.triggers.receivedNotification";
    internal const string ResetId = "secrandom4ci.actions.resetRecord";
    internal const string PeopleId = "secrandom4ci.data.lastCalledPeople";
    private readonly Queue<string> _recent = new();
    private DrawResult? _last;
    private string? _channel;
    internal event Action? Changed;
    internal event Action? Completed;

    internal void AcceptLinked(DrawResult result) => Accept(result, AnimationContract.Channel(result));
    internal void AcceptLocal(DrawResult result) => Accept(result, "quick");

    private void Accept(DrawResult result, string? channel)
    {
        if (result.Members.Count == 0 || string.IsNullOrWhiteSpace(result.RoundId) ||
            result.RoundId.StartsWith("test-", StringComparison.Ordinal) || result.RosterId == ":numbers" ||
            AnimationContract.Get(result)?.NumberDraw == true || channel is "number" or "test") return;
        if (channel == null && result.RosterKind == RosterKind.Prizes) channel = "lottery";
        if (channel is not (null or "lottery" or "quick" or "roll_call")) return;
        if (_recent.Contains(result.RoundId)) return;
        _recent.Enqueue(result.RoundId);
        if (_recent.Count > 128) _recent.Dequeue();
        _last = result;
        _channel = channel;
        Notify(Changed);
        Notify(Completed);
    }

    private static void Notify(Action? handlers)
    {
        if (handlers == null) return;
        foreach (Action handler in handlers.GetInvocationList())
        {
            try { handler(); }
            catch (Exception ex) { Trace.TraceWarning("SecRandom 自动化执行失败：{0}", ex.Message); }
        }
    }

    internal bool Matches(object? value)
    {
        if (_last == null || value is not LastCalledPersonRuleSettings settings) return false;
        var selected = _channel switch
        {
            "quick" => settings.OnQuickDraw,
            "roll_call" => settings.OnRollCall,
            "lottery" => settings.OnLottery,
            // Older signed SDK senders do not distinguish a quick draw from a roll call.
            _ => settings.OnQuickDraw && settings.OnRollCall
        };
        return selected && _last.Members.Any(m =>
            (!settings.FilterByPersonName || _channel != "lottery" && m.Name == settings.PersonName) &&
            (!settings.FilterByGroupName || m.Group == settings.GroupName) &&
            (!settings.FilterByLotteryName || _channel == "lottery" && m.Name == settings.LotteryName));
    }

    internal string[] People() => _last?.Members.Select(m => string.IsNullOrWhiteSpace(m.Group)
        ? m.Name : $"{m.Group}-{m.Name}").ToArray() ?? [];
}
