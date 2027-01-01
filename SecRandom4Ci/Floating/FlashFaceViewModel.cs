using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Media;

namespace SecRandom4Ci.Floating;

/// <summary>浮窗按钮外观的视图模型：尺寸、内边距、透明度、文字/图标内容与进度环主题色。</summary>
internal sealed class FlashFaceViewModel : INotifyPropertyChanged
{
    private double _frameOpacity = 1;
    private double _buttonSize;
    private Thickness _buttonMargin;
    private Thickness _buttonPadding;
    private string _captionText = "";
    private double _captionFontSize;
    private string _iconGlyph = "";
    private double _iconFontSize;
    private double _comboSpacing;
    private double _comboIconFontSize;
    private double _comboCaptionFontSize;
    private Color _ringStartColor = QuickDrawLongPressGesture.RingStartColor;
    private Color _ringEndColor = QuickDrawLongPressGesture.RingEndColor;
    private IBrush? _ringTrackBrush;

    public event PropertyChangedEventHandler? PropertyChanged;

    public double FrameOpacity
    {
        get => _frameOpacity;
        set => SetField(ref _frameOpacity, value);
    }

    public double ButtonSize
    {
        get => _buttonSize;
        set => SetField(ref _buttonSize, value);
    }

    public Thickness ButtonMargin
    {
        get => _buttonMargin;
        set => SetField(ref _buttonMargin, value);
    }

    public Thickness ButtonPadding
    {
        get => _buttonPadding;
        set => SetField(ref _buttonPadding, value);
    }

    public string CaptionText
    {
        get => _captionText;
        set => SetField(ref _captionText, value);
    }

    public double CaptionFontSize
    {
        get => _captionFontSize;
        set => SetField(ref _captionFontSize, value);
    }

    public string IconGlyph
    {
        get => _iconGlyph;
        set => SetField(ref _iconGlyph, value);
    }

    public double IconFontSize
    {
        get => _iconFontSize;
        set => SetField(ref _iconFontSize, value);
    }

    public double ComboSpacing
    {
        get => _comboSpacing;
        set => SetField(ref _comboSpacing, value);
    }

    public double ComboIconFontSize
    {
        get => _comboIconFontSize;
        set => SetField(ref _comboIconFontSize, value);
    }

    public double ComboCaptionFontSize
    {
        get => _comboCaptionFontSize;
        set => SetField(ref _comboCaptionFontSize, value);
    }

    public Color RingStartColor
    {
        get => _ringStartColor;
        set => SetField(ref _ringStartColor, value);
    }

    public Color RingEndColor
    {
        get => _ringEndColor;
        set => SetField(ref _ringEndColor, value);
    }

    public IBrush? RingTrackBrush
    {
        get => _ringTrackBrush;
        set => SetField(ref _ringTrackBrush, value);
    }

    public void ApplyRingTheme(Color accent)
    {
        RingStartColor = accent;
        RingEndColor = QuickDrawLongPressGesture.Lighten(accent, .45);
        RingTrackBrush = new SolidColorBrush(Color.FromArgb(56, accent.R, accent.G, accent.B));
    }

    private void SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
