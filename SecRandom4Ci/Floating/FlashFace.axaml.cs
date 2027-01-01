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
internal sealed partial class FlashFace : UserControl
{
    private readonly FlashFaceViewModel _viewModel = new();
    private readonly TextBlock _caption;
    private readonly FluentIcon _icon;
    private readonly StackPanel _combo;

    public FlashFace()
    {
        InitializeComponent();
        DataContext = _viewModel;
        _caption = (TextBlock)this.FindResource("CaptionContent")!;
        _icon = (FluentIcon)this.FindResource("IconContent")!;
        _combo = (StackPanel)this.FindResource("ComboContent")!;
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

    internal void UpdateRing(Color accent) => _viewModel.ApplyRingTheme(accent);

    public void Apply(Preferences s, bool collapsed = false, bool left = false)
    {
        Width = Height = Extent(s, collapsed);
        var inset = collapsed ? 4 : 6;
        var size = Width - inset * 2;
        _viewModel.FrameOpacity = Math.Clamp(s.Opacity, 20, 100) / 100d;
        _viewModel.ButtonSize = size;
        _viewModel.ButtonMargin = new Thickness(inset);
        _viewModel.ButtonPadding = new Thickness(Math.Max(2, size * .08));
        if (collapsed)
        {
            var text = NormalizeHandleText(s.DockText);
            var scale = text.Length switch { <= 1 => .42, 2 => .34, _ => .26 };
            switch (s.DockStyle)
            {
                case 0:
                    _viewModel.IconGlyph = FluentIcons.PeopleFilled;
                    _viewModel.IconFontSize = size * .62;
                    Button.Content = _icon;
                    break;
                case 2:
                    _viewModel.IconGlyph = left ? FluentIcons.ChevronLeftFilled : FluentIcons.ChevronRightFilled;
                    _viewModel.IconFontSize = size * .62;
                    Button.Content = _icon;
                    break;
                default:
                    _viewModel.CaptionText = text.Length == 0 ? "抽" : text;
                    _viewModel.CaptionFontSize = size * scale;
                    Button.Content = _caption;
                    break;
            }
            return;
        }
        switch (s.Style)
        {
            case 1:
                _viewModel.IconGlyph = FluentIcons.PeopleFilled;
                _viewModel.IconFontSize = size * .64;
                Button.Content = _icon;
                break;
            case 2:
                _viewModel.CaptionText = "抽取";
                _viewModel.CaptionFontSize = Math.Max(10, size * .28);
                Button.Content = _caption;
                break;
            default:
                _viewModel.IconGlyph = FluentIcons.PeopleFilled;
                _viewModel.ComboSpacing = Math.Max(1, size * .04);
                _viewModel.ComboIconFontSize = size * .46;
                _viewModel.ComboCaptionFontSize = Math.Max(8, size * .16);
                Button.Content = _combo;
                break;
        }
    }
}
