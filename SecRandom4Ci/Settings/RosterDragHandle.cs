// Adapted from SECTL/SecRandom Controls/RosterDragHandle.cs (GPL-3.0).
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace SecRandom4Ci.Settings;

internal sealed partial class RosterDragHandle : UserControl
{
    public event Action<int, int>? Moved;

    public static readonly StyledProperty<ICommand?> MoveCommandProperty =
        AvaloniaProperty.Register<RosterDragHandle, ICommand?>(nameof(MoveCommand));

    public ICommand? MoveCommand
    {
        get => GetValue(MoveCommandProperty);
        set => SetValue(MoveCommandProperty, value);
    }

    private IPointer? _pointer;
    private Control? _row;
    private StackPanel? _panel;
    private ScrollViewer? _scroll;
    private DispatcherTimer? _timer;
    private Point _position;
    private double _startY;
    private int _from, _to;
    private bool _dragging;

    public RosterDragHandle()
    {
        InitializeComponent();
        PointerCaptureLost += (_, _) => Cancel();
        DetachedFromVisualTree += (_, _) => Cancel();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (_pointer != null ||
            e.Pointer.Type == PointerType.Mouse && !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;
        var row = this.FindAncestorOfType<ListBoxItem>();
        if (row?.GetVisualParent() is not StackPanel panel || panel.Children.Count < 2 ||
            panel.FindAncestorOfType<ScrollViewer>() is not { } scroll) return;
        _row = row;
        _panel = panel;
        _scroll = scroll;
        _from = _to = panel.Children.IndexOf(row);
        _startY = e.GetPosition(panel).Y;
        _pointer = e.Pointer;
        e.PreventGestureRecognition();
        e.Handled = true;
        e.Pointer.Capture(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (_pointer != e.Pointer || _scroll == null || _panel == null || _row == null) return;
        e.Handled = true;
        _position = e.GetPosition(_scroll);
        if (!_dragging)
        {
            if (Math.Abs(e.GetPosition(_panel).Y - _startY) < 5) return;
            _dragging = true;
            _row.ZIndex = 1;
            _row.Opacity = .8;
            _row.RenderTransform = new TranslateTransform();
            _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(30), DispatcherPriority.Input, ScrollAtEdge);
            _timer.Start();
        }
        Preview();
    }

    private void ScrollAtEdge(object? sender, EventArgs e)
    {
        if (_scroll == null) return;
        var step = _position.Y < 24 ? -10 : _position.Y > _scroll.Bounds.Height - 24 ? 10 : 0;
        if (step == 0) return;
        var offset = _scroll.Offset;
        _scroll.Offset = offset.WithY(offset.Y + step);
        if (_scroll.Offset == offset) return;
        Preview();
    }

    private void Preview()
    {
        if (_panel == null || _row?.RenderTransform is not TranslateTransform transform ||
            _scroll?.TranslatePoint(_position, _panel) is not { } point) return;
        var rows = _panel.Children;
        if (_from >= rows.Count || rows[_from] != _row || _to >= rows.Count)
        {
            Cancel();
            return;
        }
        var bounds = _row.Bounds;
        transform.Y = Math.Clamp(point.Y - _startY, -bounds.Top, rows[^1].Bounds.Bottom - bounds.Bottom);
        var center = bounds.Center.Y + transform.Y;
        var previous = _to;
        while (_to > 0 && center <= rows[_to - 1].Bounds.Bottom) _to--;
        while (_to < rows.Count - 1 && center >= rows[_to + 1].Bounds.Top) _to++;
        if (previous == _to) return;
        // 只更新刚跨过的行，长名单拖动时无需逐帧重建全部变换。
        for (var i = Math.Min(previous, _to); i <= Math.Max(previous, _to); i++)
        {
            if (i == _from) continue;
            var shift = i >= _to && i < _from ? bounds.Height + _panel.Spacing
                : i > _from && i <= _to ? -bounds.Height - _panel.Spacing : 0;
            if (shift == 0) rows[i].ClearValue(RenderTransformProperty);
            else rows[i].RenderTransform = new TranslateTransform(0, shift);
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (_pointer != e.Pointer) return;
        e.Handled = true;
        var move = _dragging && _from != _to;
        var from = _from;
        var to = _to;
        Cancel();
        if (!move) return;
        Moved?.Invoke(from, to);
        MoveCommand?.Execute(new RosterMoveRequest(from, to));
    }

    private void Cancel()
    {
        _timer?.Stop();
        _timer = null;
        if (_dragging && _panel != null && _row != null)
        {
            var rows = _panel.Children;
            for (var i = Math.Min(_from, _to); i <= Math.Max(_from, _to) && i < rows.Count; i++)
                rows[i].ClearValue(RenderTransformProperty);
            _row.ClearValue(OpacityProperty);
            _row.ClearValue(ZIndexProperty);
        }
        _dragging = false;
        _row = null;
        _scroll = null;
        _panel = null;
        var pointer = _pointer;
        _pointer = null;
        if (pointer?.Captured == this) pointer.Capture(null);
    }
}
