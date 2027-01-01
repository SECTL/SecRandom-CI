using System.Reflection;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ClassIsland.Core.Abstractions.Automation;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Shared;
using ClassIsland.Shared.Models.Automation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SecRandom.Integration;
using SecRandom4Ci.Automations;
using SecRandom4Ci.Enums;
using SecRandom4Ci.Models.Automations.Actions;
using SecRandom4Ci.Models.Automations.Rules;
using SuperAutoIsland.Interface.Services;
using Xunit;

namespace SecRandom4Ci.Tests;

public sealed partial class FlashTests
{
    private static DrawResult Round(string id, string? channel, int kind = 0) => JsonSerializer.Deserialize<DrawResult>(
        JsonSerializer.Serialize(new
        {
            round_id = id, roster_id = "班级", roster_kind = kind, draw_channel = channel, idempotency_key = id,
            at = DateTimeOffset.UtcNow, members = new[] { new RosterMember("1", "甲", Group: "A"), new RosterMember("2", "乙", Group: "B") }
        }), IntegrationJson.Options)!;

    [Fact]
    public void RulesMatchOneMemberAndIgnoreRetriesNumbersAndPreviews()
    {
        var results = new AutomationResults();
        var rule = new LastCalledPersonRuleSettings { PersonName = "乙", FilterByGroupName = true, GroupName = "A", OnRollCall = false };
        Assert.Empty(results.People());
        Assert.False(results.Matches(rule));
        var calls = 0;
        results.Completed += () => calls++;
        results.AcceptLinked(Round("1", "quick"));
        Assert.False(results.Matches(rule));
        rule.GroupName = "B";
        Assert.True(results.Matches(rule));
        results.AcceptLinked(Round("2", "roll_call"));
        Assert.False(results.Matches(rule));
        results.AcceptLinked(Round("1", "quick"));
        results.AcceptLinked(Round("3", "test"));
        results.AcceptLinked(Round("test-42", null));
        results.AcceptLinked(Round("4", "number"));
        Assert.False(results.Matches(rule));
        Assert.Equal(2, calls);
        Assert.Equal(["A-甲", "B-乙"], results.People());
    }

    [Fact]
    public void OlderHostsRequireBothStudentChannelsButStillIdentifyPrizes()
    {
        var results = new AutomationResults();
        var rule = new LastCalledPersonRuleSettings { PersonName = "甲", OnQuickDraw = false };
        results.AcceptLinked(Round("1", null));
        Assert.False(results.Matches(rule));
        rule.OnQuickDraw = true;
        Assert.True(results.Matches(rule));
        results.AcceptLinked(Round("2", null, 1));
        Assert.False(results.Matches(rule));
        rule.FilterByPersonName = false;
        rule.FilterByLotteryName = true;
        rule.LotteryName = "乙";
        Assert.True(results.Matches(rule));
        rule.OnLottery = false;
        Assert.False(results.Matches(rule));
    }

    public class SaiProbe : DispatchProxy
    {
        public List<object?[]> Calls { get; } = [];
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Calls.Add(args!);
            return null;
        }
    }

    [Fact]
    public Task WorkflowResolvesOldIdsUpdatesBeforeTriggerAndUnsubscribes() => Session.Value.Dispatch(async () =>
    {
        Theme();
        using var controller = Local();
        controller.Configure(controller.Settings with { ShowFloat = false });
        var previous = IAppHost.Host;
        var sai = DispatchProxy.Create<ISaiServer, SaiProbe>();
        using var host = new HostBuilder().ConfigureServices(services =>
        {
            services.AddSingleton(controller);
            services.AddSingleton(sai);
            AutomationRegistration.Register(services);
        }).Build();
        IAppHost.Host = host;
        try
        {
            var trigger = host.Services.GetRequiredKeyedService<TriggerBase>("secrandom4ci.triggers.receivedNotification");
            var info = IRulesetService.Rules["secrandom4ci.rules.lastCalledPerson"];
            object? saved = JsonSerializer.SerializeToElement(new { OnRollCall = false, OnQuickDraw = true, FilterByPersonName = false });
            var control = Assert.IsType<LastCalledPersonRuleSettingsControl>(RuleSettingsControlBase.GetInstance(info, ref saved));
            var filters = LastCalledPersonRuleSettingsControl.Editor(control.Settings);
            var filterWindow = new Window { Width = 400, Height = 320, Content = filters };
            filterWindow.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                var boxes = filters.GetVisualDescendants().OfType<CheckBox>().ToArray();
                Assert.Equal(6, boxes.Length);
                boxes[1].IsChecked = false;
                Assert.False(control.Settings.OnQuickDraw);
                boxes[1].IsChecked = true;
            }
            finally { filterWindow.Close(); }
            var action = new ActionItem { Id = "secrandom4ci.actions.resetRecord", Settings = JsonSerializer.SerializeToElement(new { Mode = 1 }) };
            Assert.IsType<ResetRecordAction>(host.Services.GetRequiredKeyedService<ActionBase>(action.Id));
            Assert.IsType<ResetRecordActionSettingsControl>(ActionSettingsControlBase.GetInstance(action));
            Assert.Equal(SecRandomRecordMode.Lottery, Assert.IsType<ResetRecordActionSettings>(action.Settings).Mode);
            var observations = new List<bool>();
            var evt = typeof(TriggerBase).GetEvent("Triggered", BindingFlags.Instance | BindingFlags.NonPublic)!;
            EventHandler listener = (_, _) => observations.Add(info.Handle!(saved));
            evt.GetAddMethod(true)!.Invoke(trigger, [listener]);
            trigger.Loaded();
            trigger.Loaded();
            controller.Start();
            await controller.DrawAsync(2);
            Assert.True(Assert.Single(observations));
            var names = controller.Results.People();
            Assert.Equal(2, names.Length);
            Assert.All(names, s => Assert.Contains("组-", s));
            SaiBlocks.Register(controller.Results);
            var calls = ((SaiProbe)(object)sai).Calls;
            Assert.Equal("SecRandom-Ci", calls[0][0]);
#if NET10_0_OR_GREATER
            var register = new BlocksRegister("SecRandom-Ci");
            Assert.IsType<RegisterHandler>(calls[0][1])(register);
            Assert.Equal([AutomationResults.ResetId, AutomationResults.RuleId, AutomationResults.PeopleId], register.Items.Select(i => i.Id));
            var block = Assert.IsType<LastCalledPeopleBlock>(register.Blocks[AutomationResults.PeopleId]);
            Assert.Equal("Array", block.DataOutput);
            Assert.Equal(names, Assert.IsType<string[]>(await block.Handler(null)));
#else
            var metadata = Assert.IsType<SuperAutoIsland.Interface.RegisterData>(calls[0][1]);
            Assert.Equal(AutomationResults.RuleId, Assert.Single(metadata.Rules).Id);
            Assert.Equal(AutomationResults.ResetId, Assert.Single(metadata.Actions).Id);
            Assert.Equal(AutomationResults.PeopleId, Assert.Single(metadata.Data).Id);
            Assert.Equal(AutomationResults.PeopleId, calls[1][0]);
            Assert.Equal(string.Join("\n", names), await Assert.IsType<DataGetter>(calls[1][1])(null));
#endif
            trigger.UnLoaded();
            controller.Results.AcceptLinked(Round("next", "roll_call"));
            Assert.Single(observations);
            Assert.False(info.Handle!(saved));
        }
        finally { IAppHost.Host = previous; }
        return true;
    }, CancellationToken.None);
}
