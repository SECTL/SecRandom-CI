// The member-list subset of SecRandom's RosterRuleEditor (GPL-3.0).
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using FluentAvalonia.UI.Controls;
using SecRandom.Integration;
using SecRandom4Ci.Rosters;
using static SecRandom4Ci.Settings.Ui;

namespace SecRandom4Ci.Settings;

internal static class RosterRuleEditor
{
    public static async Task<MemberList?> ShowAsync(Control owner, List<MemberList> lists, MemberList? existing, Preferences defaults)
    {
        bool Taken(string value) => lists.Any(list => list != existing && list.Name.Equals(value, StringComparison.OrdinalIgnoreCase));
        var name = existing?.Name ?? "默认名单";
        for (var suffix = 2; existing == null && Taken(name); suffix++) name = $"默认名单 {suffix}";
        var input = new TextBox { Text = name, Watermark = "请输入名单名称" };
        var error = Text("");
        error.Bind(TextBlock.ForegroundProperty, error.GetResourceObservable("SystemFillColorCriticalBrush"));
        var nameField = Field("名单名称", input);
        nameField.Children.Add(error);
        var method = (int)(existing?.Mode ?? defaults.Mode);
        var fair = Options(["均匀优先", "随机优先"], (int)(existing?.Strategy ?? defaults.Strategy), width: double.NaN);
        var strategy = Field("公平抽取策略", fair);
        strategy.Children.Add(Hint("两种策略都先抽未抽过的成员，之后均匀优先按平均次数筛选，随机优先让抽取次数少的成员更容易被抽中"));
        var randomButton = Choice("随机抽取");
        var fairButton = Choice("公平抽取");
        randomButton.Click += (_, _) => Choose(0);
        fairButton.Click += (_, _) => Choose(1);
        var picker = Columns("*,6,*", randomButton, new Panel(), fairButton);
        var rules = Frame(Stack(10, Field("抽取方式", picker), strategy));
        rules.Padding = new(12);
        rules.CornerRadius = new(8);
        var body = Stack(12, nameField, rules);
        body.MinWidth = 240;
        body.MaxWidth = 380;
        body.Margin = new(0, 0, 8, 2);
        var scroll = Scroll(body);
        scroll.MaxHeight = 440;
        var dialog = Dialog(existing == null ? "新增名单" : "编辑名单", scroll, existing == null ? "新增" : "保存");
        input.TextChanging += (_, _) => Validate();
        Validate();
        body.AttachedToVisualTree += (_, _) => Choose(method);
        if (await dialog.ShowAsync(TopLevel.GetTopLevel(owner)) != ContentDialogResult.Primary) return null;
        var list = existing ?? new MemberList();
        list.Name = input.Text!.Trim();
        list.Mode = (DrawMode)method;
        list.Strategy = (FairDrawStrategy)fair.SelectedIndex;
        return list;

        void Validate()
        {
            var value = input.Text?.Trim() ?? "";
            error.Text = value.Length == 0 ? "名单名称不能为空" : Taken(value) ? $"名单“{value}”已存在" :
                value.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ? "名单名称不能包含文件名非法字符" : "";
            error.IsVisible = error.Text.Length > 0;
            dialog.IsPrimaryButtonEnabled = !error.IsVisible;
        }
        static Button Choice(string label)
        {
            var button = new Button { Content = label };
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.HorizontalContentAlignment = HorizontalAlignment.Center;
            button.CornerRadius = new(5);
            button.MinHeight = 36;
            return button;
        }
        void Choose(int index)
        {
            method = index;
            strategy.IsVisible = index == 1;
            foreach (var button in new[] { randomButton, fairButton })
                button.BorderBrush = (IBrush?)button.FindResource(button == (index == 0 ? randomButton : fairButton)
                    ? "AccentFillColorDefaultBrush" : "CardStrokeColorDefaultBrush");
        }
    }
}
