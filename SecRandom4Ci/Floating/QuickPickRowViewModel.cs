using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Media;

namespace SecRandom4Ci.Floating;

/// <summary>快选滑轨里一行的视图模型：文字、行高/字号与选中态样式。</summary>
internal sealed class QuickPickRowViewModel : INotifyPropertyChanged
{
    private string _text = "";
    private double _rowHeight = 44;
    private double _labelFontSize = 18;
    private bool _isActive;
    private FontWeight _fontWeight = FontWeight.SemiBold;
    private IBrush _foreground = Brushes.Black;
    private IBrush? _background;
    private IBrush? _borderBrush;
    private Thickness _borderThickness;
    private BoxShadows _boxShadow;

    public QuickPickRowViewModel(int count)
    {
        Count = count;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public int Count { get; }

    public string Text
    {
        get => _text;
        set => SetField(ref _text, value);
    }

    public double RowHeight
    {
        get => _rowHeight;
        set => SetField(ref _rowHeight, value);
    }

    public double LabelFontSize
    {
        get => _labelFontSize;
        set => SetField(ref _labelFontSize, value);
    }

    public bool IsActive
    {
        get => _isActive;
        set => SetField(ref _isActive, value);
    }

    public FontWeight FontWeight
    {
        get => _fontWeight;
        set => SetField(ref _fontWeight, value);
    }

    public IBrush Foreground
    {
        get => _foreground;
        set => SetField(ref _foreground, value);
    }

    public IBrush? Background
    {
        get => _background;
        set => SetField(ref _background, value);
    }

    public IBrush? BorderBrush
    {
        get => _borderBrush;
        set => SetField(ref _borderBrush, value);
    }

    public Thickness BorderThickness
    {
        get => _borderThickness;
        set => SetField(ref _borderThickness, value);
    }

    public BoxShadows BoxShadow
    {
        get => _boxShadow;
        set => SetField(ref _boxShadow, value);
    }

    private void SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
