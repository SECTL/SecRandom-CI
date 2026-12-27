using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using ClassIsland.Core.Controls;
using ClassIsland.Core.Icons;
using FluentAvalonia.UI.Controls;

namespace SecRandom4Ci.Settings;

internal static class Ui
{
    public static TextBlock Text(string label, double size = 14) => new()
    {
        Text = label, FontSize = size, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center
    };

    public static TextBlock Hint(string label)
    {
        var text = Text(label, 12);
        text.Bind(TextBlock.ForegroundProperty, text.GetResourceObservable("TextFillColorSecondaryBrush"));
        return text;
    }

    public static TextBlock Heading(string label) => new()
    {
        Text = label, FontSize = 20, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap,
        VerticalAlignment = VerticalAlignment.Center
    };

    public static Button ActionButton(string label, Action action, bool accent = false)
    {
        var button = new Button { Content = label, VerticalAlignment = VerticalAlignment.Center };
        if (accent) button.Classes.Add("accent");
        button.Click += (_, _) => action();
        return button;
    }

    public static Button IconButton(string glyph, string label, Action action)
    {
        var button = ActionButton(label, action);
        button.Content = new FluentIcon(glyph) { FontSize = 16 };
        button.Width = button.Height = 32;
        button.Padding = default;
        button.Background = Brushes.Transparent;
        button.BorderThickness = default;
        button.HorizontalContentAlignment = HorizontalAlignment.Center;
        ToolTip.SetTip(button, label);
        AutomationProperties.SetName(button, label);
        return button;
    }

    public static ComboBox Options(IEnumerable<string> labels, int index, Action<int>? select = null, double width = 156)
    {
        var box = new ComboBox { ItemsSource = labels.ToArray(), SelectedIndex = index, Width = width,
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Center };
        if (select != null) box.SelectionChanged += (_, _) => { if (box.SelectedIndex >= 0) select(box.SelectedIndex); };
        return box;
    }

    public static Grid Columns(string widths, params Control[] children)
    {
        var grid = new Grid { ColumnDefinitions = new(widths) };
        for (var i = 0; i < children.Length; i++)
        {
            Grid.SetColumn(children[i], i);
            grid.Children.Add(children[i]);
        }
        return grid;
    }

    public static Grid Rows(string heights, params Control[] children)
    {
        var grid = new Grid { RowDefinitions = new(heights) };
        for (var i = 0; i < children.Length; i++)
        {
            Grid.SetRow(children[i], i);
            grid.Children.Add(children[i]);
        }
        return grid;
    }

    public static StackPanel Inline(params Control[] children)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        foreach (var child in children) row.Children.Add(child);
        return row;
    }

    public static WrapPanel Row(params Control[] children)
    {
        var row = new WrapPanel();
        foreach (var child in children)
        {
            child.Margin = new Thickness(0, 2, 6, 2);
            row.Children.Add(child);
        }
        return row;
    }

    public static StackPanel Column(params Control[] children)
    {
        var panel = new StackPanel { Spacing = 8 };
        foreach (var child in children) panel.Children.Add(child);
        return panel;
    }

    public static Border Frame(Control child)
    {
        var frame = new Border { CornerRadius = new(4), BorderThickness = new(1), ClipToBounds = true, Child = child };
        frame.Bind(Border.BackgroundProperty, frame.GetResourceObservable("CardBackgroundFillColorDefaultBrush"));
        frame.Bind(Border.BorderBrushProperty, frame.GetResourceObservable("ControlElevationBorderBrush"));
        return frame;
    }

    // Match SecRandom.Core's page-container even outside the main app's style scope.
    public static T PageContainer<T>(T panel) where T : Panel
    {
        panel.Classes.Add("page-container");
        panel.Margin = new(12, 12, 18, 12);
        panel.MaxWidth = 960;
        if (panel is StackPanel stack) stack.Spacing = 4;
        return panel;
    }

    public static Control Section(string glyph, string title)
    {
        var section = Inline(new FluentIcon(glyph) { FontSize = 16 }, Text(title));
        section.Spacing = 4;
        section.Margin = new Thickness(0, 0, 0, 4);
        return section;
    }

    public static Separator Divider() => new() { Margin = new(0, 12, 0, 4) };

    public static SettingsExpander Setting(string glyph, string title, string? description, Control? footer = null)
    {
        if (footer != null) AutomationProperties.SetName(footer, title);
        return new SettingsExpander { Header = title, Description = description, IconSource = new FluentIconSource(glyph), Footer = footer };
    }

    public static SettingsExpander Navigate(string glyph, string title, string description, Action open)
    {
        var entry = Setting(glyph, title, description);
        entry.IsClickEnabled = true;
        entry.ActionIconSource = new FluentIconSource(FluentIcons.ChevronRightRegular);
        entry.Click += (_, _) => open();
        return entry;
    }

    public static Control PageTitle(string title, Action back) => Inline(
        IconButton(FluentIcons.ArrowLeftRegular, "返回抽取设置", back), Heading(title));

    public static ScrollViewer Scroll(Control content) => new()
    {
        Content = content, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto
    };

    public static TextBlock Secondary(string label, bool tertiary = false)
    {
        var text = Text(label);
        text.Bind(TextBlock.ForegroundProperty, text.GetResourceObservable(
            tertiary ? "TextFillColorTertiaryBrush" : "TextFillColorSecondaryBrush"));
        return text;
    }

    public static StackPanel Stack(double spacing, params Control[] children)
    {
        var panel = Column(children);
        panel.Spacing = spacing;
        return panel;
    }

    public static StackPanel Field(string label, Control input)
    {
        AutomationProperties.SetName(input, label);
        return Stack(4, Text(label), input);
    }

    public static Control TransferField(string label, Control input)
    {
        AutomationProperties.SetName(input, label);
        return Stack(1, new Label { Content = label, Target = input }, input);
    }

    // ClassIsland 2.1 uses Avalonia 11, before the built-in GroupBox.
    public static Control Group(string title, Control body)
    {
        var caption = Text(title);
        caption.FontWeight = FontWeight.SemiBold;
        var border = new Border { CornerRadius = new(6), BorderThickness = new(1), Padding = new(12), Child = body };
        border.Bind(Border.BorderBrushProperty, border.GetResourceObservable("ControlStrokeColorDefaultBrush"));
        return Stack(6, caption, border);
    }

    public static Button AccentButton(string glyph, string label, Action action)
    {
        var button = ActionButton(label, action, true);
        button.Content = Inline(new FluentIcon(glyph) { FontSize = 16 }, Text(label));
        AutomationProperties.SetName(button, label);
        return button;
    }

    public static Grid TransferDrawer(string title, string name, double spacing, Control footer, params Control[] sections)
    {
        var heading = Heading(title);
        heading.FontSize = 28;
        var content = Stack(spacing, heading, Secondary($"目标名单：{name}"));
        foreach (var section in sections) content.Children.Add(section);
        content.Margin = new(16, 16, 16, 8);
        footer.Margin = new(16, 8, 16, 16);
        return Rows("*,Auto", Scroll(content), footer);
    }

    public static ContentDialog Dialog(string title, Control content, string action) => new()
    {
        Title = title, Content = content, PrimaryButtonText = action, CloseButtonText = "取消",
        DefaultButton = ContentDialogButton.Primary
    };
}
