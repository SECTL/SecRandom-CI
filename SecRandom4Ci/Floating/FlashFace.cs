// Adapted from SECTL/SecRandom, Views/FloatingWindow.axaml and CreateButton (GPL-3.0).
using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ClassIsland.Core.Controls;
using ClassIsland.Core.Icons;
using SecRandom4Ci.Rosters;

namespace SecRandom4Ci.Floating;

// Both the live preview and the real window use the host's Fluent button template.
internal sealed class FlashFace : Panel
{
    private readonly Border _frame = new() { CornerRadius = new(8), BorderThickness = new(2), ClipToBounds = true };
    internal readonly Button Button = new()
    {
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
        Focusable = false, MinWidth = 0, MinHeight = 0
    };
    internal readonly BorderedProgressRing Ring = new()
    {
        CornerRadius = 9, StrokeThickness = 3, Margin = new(2.5), IsHitTestVisible = false
    };

    public FlashFace()
    {
        _frame.Bind(Border.BackgroundProperty, _frame.GetResourceObservable("SolidBackgroundFillColorQuarternaryBrush"));
        _frame.Bind(Border.BorderBrushProperty, _frame.GetResourceObservable("SurfaceStrokeColorDefaultBrush"));
        Children.Add(_frame);
        Children.Add(Button);
        Children.Add(Ring);
    }

    public static double Extent(Preferences s, bool collapsed) => collapsed
        ? Math.Clamp(s.DockSize, 28, 96) + 8 : Math.Clamp(s.Size, 32, 160) + 12;

    internal static FluentIcon Icon(string glyph, double size) => new(glyph, size)
    {
        FontSize = size, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
    };

    // Same character and length rules as SecRandom.Core's FloatingWindowDockHandle.
    public static int HandleTextLimit => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh" ? 1 : 4;

    public static string NormalizeHandleText(string? text, int maxLength = 4)
    {
        var result = new StringBuilder();
        foreach (var rune in (text ?? "").Trim().EnumerateRunes())
        {
            if (Rune.IsControl(rune) || rune.Value is >= 0x1F000 and <= 0x1FAFF or >= 0x2600 and <= 0x27BF
                or >= 0x2B00 and <= 0x2BFF or >= 0xFE00 and <= 0xFE0F or 0x200D or 0x20E3
                or 0x3030 or 0x303D or 0x3297 or 0x3299 or 0x00A9 or 0x00AE or 0x203C or 0x2049 or 0x2122 or 0x2139 or 0x24C2)
                continue;
            result.Append(rune.ToString());
            if (--maxLength == 0) break;
        }
        return result.ToString();
    }

    public void Apply(Preferences s, bool collapsed = false, bool left = false)
    {
        Width = Height = Extent(s, collapsed);
        var inset = collapsed ? 4 : 6;
        var size = Width - inset * 2;
        _frame.Opacity = Math.Clamp(s.Opacity, 20, 100) / 100d;
        Button.Width = Button.Height = size;
        Button.Margin = new(inset);
        Button.Padding = new(Math.Max(2, size * .08));
        if (collapsed)
        {
            var text = NormalizeHandleText(s.DockText);
            var scale = text.Length switch { <= 1 => .42, 2 => .34, _ => .26 };
            Button.Content = s.DockStyle switch
            {
                0 => Icon(FluentIcons.PeopleFilled, size * .62),
                2 => Icon(left ? FluentIcons.ChevronLeftFilled : FluentIcons.ChevronRightFilled, size * .62),
                _ => Caption(text.Length == 0 ? "抽" : text, size * scale)
            };
            return;
        }
        Button.Content = s.Style switch
        {
            1 => Icon(FluentIcons.PeopleFilled, size * .64),
            2 => Caption("抽取", Math.Max(10, size * .28)),
            _ => new StackPanel
            {
                Spacing = Math.Max(1, size * .04), HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { Icon(FluentIcons.PeopleFilled, size * .46), Caption("抽取", Math.Max(8, size * .16)) }
            }
        };
    }

    private static TextBlock Caption(string text, double size) => new()
    {
        Text = text, FontSize = size, TextAlignment = TextAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
    };
}
