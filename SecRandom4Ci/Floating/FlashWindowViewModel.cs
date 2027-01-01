using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Media;
using ClassIsland.Core.Icons;

namespace SecRandom4Ci.Floating;

/// <summary>长按快选界面的视图模型：底衬、强调色芯片行与可移动圆球的主题画刷。</summary>
internal sealed class FlashWindowViewModel : INotifyPropertyChanged
{
    private IBrush _orbBackground = Brushes.Transparent;
    private IBrush _orbForeground = Brushes.White;
    private IBrush? _badgeBackground;
    private string _badgeText = "";
    private IBrush? _activeRowBrush;
    private IBrush? _activeRowBorderBrush;
    private BoxShadows _activeRowShadow;
    private IBrush? _backdropBackground;
    private IBrush? _backdropBorderBrush;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string OrbGlyph => FluentIcons.PeopleFilled;

    public IBrush OrbBackground
    {
        get => _orbBackground;
        set => SetField(ref _orbBackground, value);
    }

    public IBrush OrbForeground
    {
        get => _orbForeground;
        set => SetField(ref _orbForeground, value);
    }

    public IBrush? BadgeBackground
    {
        get => _badgeBackground;
        set => SetField(ref _badgeBackground, value);
    }

    public string BadgeText
    {
        get => _badgeText;
        set => SetField(ref _badgeText, value);
    }

    public IBrush? ActiveRowBrush
    {
        get => _activeRowBrush;
        set => SetField(ref _activeRowBrush, value);
    }

    public IBrush? ActiveRowBorderBrush
    {
        get => _activeRowBorderBrush;
        set => SetField(ref _activeRowBorderBrush, value);
    }

    public BoxShadows ActiveRowShadow
    {
        get => _activeRowShadow;
        set => SetField(ref _activeRowShadow, value);
    }

    public IBrush? BackdropBackground
    {
        get => _backdropBackground;
        set => SetField(ref _backdropBackground, value);
    }

    public IBrush? BackdropBorderBrush
    {
        get => _backdropBorderBrush;
        set => SetField(ref _backdropBorderBrush, value);
    }

    public void ApplyPickerTheme(Color accent, Color surface, Color foreground)
    {
        var fill = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(.1, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(.9, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(QuickDrawLongPressGesture.Lighten(accent, .3), 0), new GradientStop(accent, 1) }
        };
        OrbBackground = fill;
        ActiveRowBrush = fill;
        OrbForeground = new SolidColorBrush(foreground);
        ActiveRowBorderBrush = new SolidColorBrush(QuickDrawLongPressGesture.Lighten(accent, .35));
        ActiveRowShadow = BoxShadows.Parse($"0 0 18 2 #{accent.R:X2}{accent.G:X2}{accent.B:X2}");
        BadgeBackground = new SolidColorBrush(surface);
        BackdropBackground = new SolidColorBrush(Color.FromArgb(214, surface.R, surface.G, surface.B));
        BackdropBorderBrush = new SolidColorBrush(Color.FromArgb(46, accent.R, accent.G, accent.B));
    }

    private void SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
