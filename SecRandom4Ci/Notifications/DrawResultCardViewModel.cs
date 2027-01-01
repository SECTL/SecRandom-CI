using System.Globalization;
using Avalonia.Media;

namespace SecRandom4Ci.Notifications;

internal sealed class DrawResultCardViewModel
{
    private const double MaxTextWidth = 360;
    private const double SuffixPadding = 8;
    private const double MinScale = 0.6;

    public DrawResultCardViewModel(string name, double baseFontSize)
    {
        Name = name;
        FontSize = ResolveFontSize(name, baseFontSize);
    }

    public string Name { get; }
    public double FontSize { get; }

    private static double ResolveFontSize(string name, double baseFontSize)
    {
        // Keep a duplicate-name suffix together when its closing bracket would wrap.
        var number = name.LastIndexOf('（');
        if (number <= 0 || !name.EndsWith('）')) return baseFontSize;
        var suffix = new FormattedText(name[number..], CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold), baseFontSize, Brushes.Black);
        return Math.Clamp(Math.Floor(baseFontSize * (MaxTextWidth - SuffixPadding) / suffix.Width),
            baseFontSize * MinScale, baseFontSize);
    }
}
