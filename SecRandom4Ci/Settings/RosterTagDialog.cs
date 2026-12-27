// Adapted from SECTL/SecRandom RosterTagDialog (GPL-3.0).
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using ClassIsland.Core.Controls;
using ClassIsland.Core.Icons;
using FluentAvalonia.UI.Controls;
using SecRandom4Ci.Rosters;
using static SecRandom4Ci.Settings.Ui;

namespace SecRandom4Ci.Settings;

internal static class RosterTagDialog
{
    public static async Task<bool> ShowAsync(Control owner, List<Member> members, Member? single)
    {
        var editor = new RosterTagEditor(members, single?.Tags ?? "");
        var body = new StackPanel { Spacing = 8, MinWidth = 240, MaxWidth = 390, Margin = new(0, 0, 8, 2) };
        var scroll = Scroll(body);
        scroll.MaxHeight = 480;
        var dialog = Dialog(single == null ? "批量标签" : "编辑标签", scroll, "保存");
        dialog.DefaultButton = ContentDialogButton.None;
        var host = TopLevel.GetTopLevel(owner);
        if (single != null)
        {
            var title = Text(Label(single));
            title.FontWeight = FontWeight.SemiBold;
            body.Children.Add(title);
            body.Children.Add(editor);
            if (await dialog.ShowAsync(host) != ContentDialogResult.Primary) return false;
            single.Tags = string.Join("、", editor.Tags);
            return true;
        }

        var mode = Options(["添加标签", "移除标签", "替换全部标签", "清空标签"], 0, width: double.NaN);
        var search = new TextBox { Watermark = "搜索名称、编号、分组或标签",
            InnerRightContent = new FluentIcon(FluentIcons.SearchFilled) { Margin = new(8, 0, 10, 0), IsHitTestVisible = false } };
        var selected = new HashSet<string>();
        var matches = members;
        var original = members.ToDictionary(m => m.RecordId, m => Member.SplitTags(m.Tags));
        var clear = new Button { Content = "清空选择" };
        var select = new Button { Content = "全选匹配项", Margin = new(0, 0, 6, 0) };
        var count = Hint("");
        var empty = Text("没有匹配的条目");
        var entries = new ItemsControl
        {
            ItemsPanel = new FuncTemplate<Panel?>(() => new VirtualizingStackPanel()),
            ItemTemplate = new FuncDataTemplate<Member>((member, _) =>
            {
                if (member == null) return null; // Cleared while the virtualizing panel recycles a row.
                var caption = Label(member);
                var name = Text(caption);
                var tags = Hint(member.Tags);
                tags.IsVisible = member.Tags.Length > 0;
                foreach (var label in new[] { name, tags })
                {
                    ToolTip.SetTip(label, label.Text);
                    label.TextWrapping = TextWrapping.NoWrap;
                    label.TextTrimming = TextTrimming.CharacterEllipsis;
                }
                var check = new CheckBox { Content = Stack(2, name, tags), IsChecked = selected.Contains(member.RecordId),
                    HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    Padding = new(8, 4, 12, 4) };
                AutomationProperties.SetName(check, caption);
                check.IsCheckedChanged += (_, _) =>
                {
                    if (check.IsChecked == true) selected.Add(member.RecordId); else selected.Remove(member.RecordId);
                    Update();
                };
                return check;
            })
        };
        var list = Scroll(entries);
        list.MaxHeight = 208;
        select.Click += (_, _) => { selected.UnionWith(matches.Select(m => m.RecordId)); Filter(); };
        clear.Click += (_, _) => { selected.Clear(); Filter(); };
        empty.Margin = new(0, 8);
        body.Children.Add(mode);
        body.Children.Add(editor);
        body.Children.Add(Stack(6, search, new WrapPanel { Children = { select, clear } }, count, empty, list));
        mode.SelectionChanged += (_, _) => { editor.IsVisible = mode.SelectedIndex != 3; Update(); };
        search.TextChanging += (_, _) => Filter();
        editor.Changed += Update;
        Filter();
        if (await dialog.ShowAsync(host) != ContentDialogResult.Primary) return false;
        foreach (var (member, tags) in Changes()) member.Tags = tags;
        return true;

        void Filter()
        {
            var query = search.Text?.Trim() ?? "";
            matches = members.Where(m => Label(m).Contains(query, StringComparison.OrdinalIgnoreCase) ||
                m.Tags.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
            entries.ItemsSource = matches;
            list.ScrollToHome();
            select.IsEnabled = matches.Count > 0;
            empty.IsVisible = matches.Count == 0;
            Update();
        }
        IEnumerable<(Member, string)> Changes()
        {
            var tags = editor.Tags;
            if (mode.SelectedIndex != 3 && tags.Length == 0) yield break;
            foreach (var member in members.Where(m => selected.Contains(m.RecordId)))
            {
                var before = original[member.RecordId];
                IEnumerable<string> after = mode.SelectedIndex switch
                {
                    0 => before.Union(tags, StringComparer.OrdinalIgnoreCase),
                    1 => before.Except(tags, StringComparer.OrdinalIgnoreCase), 2 => tags, _ => []
                };
                if (!after.SequenceEqual(before)) yield return (member, string.Join("、", after));
            }
        }
        void Update()
        {
            var changed = Changes().Count();
            count.Text = $"匹配 {matches.Count} 项，已选 {selected.Count} 项，将修改 {changed} 项";
            clear.IsEnabled = selected.Count > 0;
            dialog.IsPrimaryButtonEnabled = changed > 0;
        }
    }

    private static string Label(Member member) => string.Join("　",
        new[] { member.Number, member.Name, member.Group }.Where(s => !string.IsNullOrWhiteSpace(s)));
}
