// Adapted from SECTL/SecRandom RosterTagEditor (GPL-3.0).
using Avalonia;
using Avalonia.Controls;
using Avalonia.Automation;
using Avalonia.Media;
using ClassIsland.Core.Controls;
using Avalonia.Input;
using ClassIsland.Core.Icons;
using Avalonia.Interactivity;
using SecRandom4Ci.Rosters;
using static SecRandom4Ci.Settings.Ui;

namespace SecRandom4Ci.Settings;

internal sealed class RosterTagEditor : UserControl
{
    public event Action? Changed;
    private readonly TextBox _input = new() { Watermark = "用逗号、空格、顿号或分号分隔标签",
        AcceptsReturn = true, MaxLines = 2, TextWrapping = TextWrapping.Wrap };
    private readonly ScrollViewer _selection;
    private readonly StackPanel _availablePanel;
    private readonly WrapPanel _chosen = new(), _suggestions = new();
    private readonly Button _add;
    private readonly string[] _available;
    private readonly List<string> _tags;
    private static readonly StringComparer Comparer = StringComparer.OrdinalIgnoreCase;

    public RosterTagEditor(IEnumerable<Member> members, string current = "")
    {
        _available = members.SelectMany(m => Member.SplitTags(m.Tags)).GroupBy(tag => tag, Comparer)
            .OrderByDescending(g => g.Count()).Select(g => g.Key).ToArray();
        _tags = Member.SplitTags(current).ToList();
        _add = ActionButton("添加标签", () => Accept(Tags));
        _add.Content = new FluentIcon(FluentIcons.AddFilled) { FontSize = 16 };
        AutomationProperties.SetName(_input, _input.Watermark);
        AutomationProperties.SetName(_add, "添加标签");
        ToolTip.SetTip(_add, "添加标签");
        _input.TextChanging += (_, _) => Suggest();
        _input.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            Accept(Tags);
        }, RoutingStrategies.Tunnel);
        _selection = Scroll(_chosen);
        var options = Scroll(_suggestions);
        _selection.MaxHeight = options.MaxHeight = 80;
        _availablePanel = Stack(4, Hint("名单中的标签"), options);
        Content = Stack(6, Columns("*,6,Auto", _input, new Panel(), _add), _selection, _availablePanel);
        Refresh();
    }

    // Save also takes text that has not yet been committed with Enter.
    public string[] Tags => _tags.Union(Member.SplitTags(_input.Text ?? ""), Comparer).ToArray();

    private void Accept(string[] values)
    {
        _tags.Clear();
        _tags.AddRange(values);
        _input.Text = "";
        Refresh();
        _selection.ScrollToEnd();
        _input.Focus();
    }

    private static Button Chip(string tag, Action click, bool selected = false)
    {
        var chip = ActionButton(tag, click, selected);
        var label = Text(tag);
        label.MaxWidth = selected ? 180 : 200;
        label.TextWrapping = TextWrapping.NoWrap;
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        if (selected)
        {
            var row = Inline(label, new FluentIcon(FluentIcons.DismissFilled) { FontSize = 12 });
            row.Spacing = 6;
            chip.Content = row;
        }
        else chip.Content = label;
        chip.Margin = new(0, 0, 6, 4);
        chip.Padding = new(10, 4);
        chip.CornerRadius = new(16);
        ToolTip.SetTip(chip, tag);
        AutomationProperties.SetName(chip, selected ? $"移除标签 {tag}" : tag);
        return chip;
    }

    private void Refresh()
    {
        _chosen.Children.Clear();
        foreach (var tag in _tags)
            _chosen.Children.Add(Chip(tag, () => { _tags.Remove(tag); Refresh(); }, true));
        _selection.IsVisible = _tags.Count > 0;
        Suggest();
    }

    private void Suggest()
    {
        var text = _input.Text ?? "";
        var pending = Member.SplitTags(text);
        _add.IsEnabled = pending.Length > 0;
        var query = pending.Length > 0 && text.EndsWith(pending[^1], StringComparison.Ordinal) ? pending[^1] : "";
        var completed = query == "" ? pending : pending[..^1];
        var suggestions = _available.Except(_tags, Comparer).Except(completed, Comparer)
            .Where(tag => tag.Contains(query, StringComparison.OrdinalIgnoreCase)).Take(24);
        _suggestions.Children.Clear();
        foreach (var tag in suggestions)
            _suggestions.Children.Add(Chip(tag, () => Accept(_tags.Union(completed.Append(tag), Comparer).ToArray())));
        _availablePanel.IsVisible = _suggestions.Children.Count > 0;
        Changed?.Invoke();
    }
}
