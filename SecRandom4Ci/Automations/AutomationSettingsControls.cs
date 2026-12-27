using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using ClassIsland.Core.Abstractions.Controls;
using SecRandom4Ci.Enums;
using SecRandom4Ci.Models.Automations.Actions;
using SecRandom4Ci.Models.Automations.Rules;
using static SecRandom4Ci.Settings.Ui;

namespace SecRandom4Ci.Automations;

internal sealed class ResetRecordActionSettingsControl : ActionSettingsControlBase<ResetRecordActionSettings>
{
    private readonly ComboBox _mode = new() { ItemsSource = new[] { "点名/闪抽", "抽奖" } };

    public ResetRecordActionSettingsControl()
    {
        Content = Inline(Text("重置本体"), _mode, Text("的已抽取名单"));
        _mode.SelectionChanged += (_, _) =>
        {
            if (_mode.SelectedIndex is 0 or 1) Settings.Mode = (SecRandomRecordMode)_mode.SelectedIndex;
        };
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _mode.SelectedIndex = (int)Settings.Mode;
    }
}

internal sealed class LastCalledPersonRuleSettingsControl : RuleSettingsControlBase<LastCalledPersonRuleSettings>
{
    public LastCalledPersonRuleSettingsControl()
    {
        var flyout = new Flyout();
        flyout.Opening += (_, _) => flyout.Content = Editor(Settings);
        Content = new Button { Content = "筛选上次结果…", Flyout = flyout };
    }

    internal static Control Editor(LastCalledPersonRuleSettings s)
    {
        static CheckBox Option(string title, bool current, Action<bool> save)
        {
            var toggle = new CheckBox { Content = title, IsChecked = current };
            toggle.IsCheckedChanged += (_, _) => save(toggle.IsChecked == true);
            return toggle;
        }

        static Control Filter(string title, bool enabled, Action<bool> setEnabled, string value, Action<string> save)
        {
            var input = new TextBox { Text = value, Width = 170, IsEnabled = enabled };
            input.TextChanged += (_, _) => save(input.Text ?? "");
            return Inline(Option(title, enabled, next => { input.IsEnabled = next; setEnabled(next); }), input);
        }

        return Stack(6, Text("结果类型"), Inline(Option("点名", s.OnRollCall, v => s.OnRollCall = v),
                Option("闪抽", s.OnQuickDraw, v => s.OnQuickDraw = v), Option("抽奖", s.OnLottery, v => s.OnLottery = v)),
            Filter("按姓名筛选", s.FilterByPersonName, v => s.FilterByPersonName = v, s.PersonName, v => s.PersonName = v),
            Filter("按组名筛选", s.FilterByGroupName, v => s.FilterByGroupName = v, s.GroupName, v => s.GroupName = v),
            Filter("按奖项筛选", s.FilterByLotteryName, v => s.FilterByLotteryName = v, s.LotteryName, v => s.LotteryName = v),
            Hint("同一项需满足全部勾选条件。仅筛选奖项时请取消姓名筛选。"));
    }
}
