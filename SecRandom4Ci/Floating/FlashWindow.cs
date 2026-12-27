using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using ClassIsland.Core.Icons;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Gesture = SecRandom4Ci.Floating.QuickDrawLongPressGesture;

namespace SecRandom4Ci.Floating;

internal sealed class FlashWindow : Window
{
    private readonly FlashController _controller;
    private readonly WindowsFocus _focus;
    private readonly DispatcherTimer _hold = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly DispatcherTimer _collapse = new();
    private readonly DispatcherTimer _promotion = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private readonly FlashFace _face = new();
    private readonly QuickPickSlider _slider = new() { ExitText = "退出" };
    private readonly TextBlock _badge = new() { FontSize = 12, FontWeight = FontWeight.Bold,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _orb = new() { BorderBrush = Brush.Parse("#66FFFFFF"), BorderThickness = new(1),
        BoxShadow = BoxShadows.Parse("0 8 24 0 #66000000") };
    private readonly DispatcherTimer _notice = new() { Interval = TimeSpan.FromSeconds(4) };
    private IPointer? _pointer;
    private PixelPoint _start, _origin, _expanded;
    private long _pressedAt;
    private bool _secondary, _dragging, _picking, _touch, _docked, _collapsed, _left, _pressReady;
    private QuickPickLayout _layout;
    private double _orbCenterX;
    private double ExpandedSize => FlashFace.Extent(_controller.Settings, false);
    private Color ThemeColor(string key, Color fallback) => this.TryFindResource(key, ActualThemeVariant, out var value)
        ? value switch { Color c => c, ISolidColorBrush b => b.Color, _ => fallback } : fallback;
    private Color Accent => ThemeColor("SystemAccentColor", ThemeColor("AccentFillColorDefaultBrush", Colors.DodgerBlue));

    public FlashWindow(FlashController controller)
    {
        _controller = controller;
        Title = "SecRandom 抽取";
        SystemDecorations = SystemDecorations.None;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Background = Brushes.Transparent;
        CanResize = false;
        ShowInTaskbar = false;
        _focus = new(this);
        _focus.Apply(controller.Settings.DoNotStealFocus, controller.Settings.Topmost);
        WindowStartupLocation = WindowStartupLocation.Manual;
        Content = _face;
        _notice.Tick += (_, _) => DismissNotice();
        _hold.Tick += (_, _) => TickHold();
        _collapse.Tick += (_, _) =>
        {
            _collapse.Stop();
            if (_pointer == null && _docked && _controller.Settings.CanCollapse && !IsPointerOver) ShowFace(true);
        };
        PointerExited += (_, _) => ScheduleCollapse();
        // Own the gesture before the inner Fluent button can take pointer capture.
        AddHandler(PointerPressedEvent, Press, RoutingStrategies.Tunnel);
        PointerMoved += MovePointer;
        PointerReleased += Release;
        // Windows can report touch cancellation immediately before or after a promoted right press.
        PointerCaptureLost += (_, e) =>
        {
            if (e.Pointer != _pointer) return;
            if (_touch && !_secondary && !_dragging && _pressReady && _controller.Settings.LongPress)
                _promotion.Start();
            else CancelGesture();
        };
        _promotion.Tick += (_, _) => CancelGesture();
        Opened += (_, _) => ApplySettings(restoreDock: true);
        ActualThemeVariantChanged += (_, _) => UpdateRing();
        Closed += (_, _) =>
        {
            DismissNotice();
            ResetPointer();
            _collapse.Stop();
            _controller.Changed -= Refresh;
            Screens.Changed -= ScreensChanged;
        };
        Screens.Changed += ScreensChanged;
        _controller.Changed += Refresh;
    }

    private void ScreensChanged(object? sender, EventArgs e) => ApplySettings();

    public void ApplySettings(bool restoreDock = false)
    {
        if (_pointer != null) CancelGesture();
        var s = _controller.Settings;
        _focus.Apply(s.DoNotStealFocus, s.Topmost);
        _collapse.Interval = TimeSpan.FromSeconds(Math.Clamp(s.CollapseSeconds, 1, 60));
        var area = Screens.Primary?.WorkingArea ?? new PixelRect(0, 0, 1280, 720);
        var p = s.X.HasValue && s.Y.HasValue ? new PixelPoint(s.X.Value, s.Y.Value)
            : new PixelPoint(area.Right - Pixels(ExpandedSize + 52), area.Y + area.Height / 2);
        Place(p, _collapsed || restoreDock && s.X.HasValue && s.Y.HasValue);
    }

    private int Pixels(double dips) => (int)Math.Round(dips * RenderScaling);
    private PixelRect Area(PixelPoint p) => (Screens.ScreenFromPoint(p) ?? Screens.Primary)?.WorkingArea
        ?? new PixelRect(0, 0, 1280, 720);
    private static PixelPoint Clamp(PixelPoint p, PixelRect area, int width, int height) => new(
        Math.Clamp(p.X, area.X, Math.Max(area.X, area.Right - width)),
        Math.Clamp(p.Y, area.Y, Math.Max(area.Y, area.Bottom - height)));

    private void Place(PixelPoint p, bool collapse = false)
    {
        var area = Area(p);
        var size = Pixels(ExpandedSize);
        p = Clamp(p, area, size, size);
        _left = p.X + size / 2 < area.X + area.Width / 2;
        _docked = _controller.Settings.Dock && Math.Min(p.X - area.X, area.Right - p.X - size) <= 36;
        _expanded = _docked ? new PixelPoint(_left ? area.X : area.Right - size, p.Y) : p;
        ShowFace(collapse && _docked && _controller.Settings.CanCollapse);
    }

    private void ShowFace(bool collapsed)
    {
        _collapsed = collapsed;
        Content = _face;
        _face.Apply(_controller.Settings, collapsed, _left);
        Width = Height = _face.Width;
        var area = Area(_expanded);
        Position = collapsed ? Clamp(new PixelPoint(_left ? area.X : area.Right - Pixels(Width),
            _expanded.Y + Pixels((ExpandedSize - Height) / 2)), area, Pixels(Width), Pixels(Height)) : _expanded;
        UpdateRing();
        Refresh();
        ScheduleCollapse();
    }

    private void UpdateRing()
    {
        var accent = Accent;
        _face.Ring.StartColor = accent;
        _face.Ring.EndColor = Gesture.Lighten(accent, .45);
        _face.Ring.TrackBrush = new SolidColorBrush(Color.FromArgb(56, accent.R, accent.G, accent.B));
    }

    private void Refresh()
    {
        var status = _controller.Status;
        _face.Button.Opacity = status.Ready || _collapsed ? 1 : .65;
        ToolTip.SetTip(_face.Button, _collapsed ? "展开抽取" : status.Hint);
        if (status.Ready) DismissNotice();
    }

    private void DismissNotice()
    {
        _notice.Stop();
        ToolTip.SetIsOpen(_face.Button, false);
    }

    private void ShowNotice(string message)
    {
        // Closing the long-press picker swaps the visual tree. Wait for the button to
        // reattach before asking Avalonia to create its popup.
        ToolTip.SetTip(_face.Button, message);
        _notice.Start();
        Dispatcher.UIThread.Post(() =>
        {
            if (_notice.IsEnabled && IsVisible && TopLevel.GetTopLevel(_face.Button) == this)
                ToolTip.SetIsOpen(_face.Button, true);
        }, DispatcherPriority.Loaded);
    }

    private void ScheduleCollapse()
    {
        _collapse.Stop();
        if (_docked && !_collapsed && _controller.Settings.CanCollapse && _pointer == null) _collapse.Start();
    }

    private void Press(object? sender, PointerPressedEventArgs e)
    {
        _focus.ReassertTopmost();
        var point = e.GetCurrentPoint(this);
        var touch = e.Pointer.Type is PointerType.Touch or PointerType.Pen;
        var secondary = !touch && point.Properties.IsRightButtonPressed;
        if (_pointer != null)
        {
            if (!secondary || !_touch || _secondary || _dragging) return;
            var previous = _pointer;
            _promotion.Stop();
            _secondary = true;
            _pointer = e.Pointer;
            if (previous.Captured == this) previous.Capture(null);
            _pointer.Capture(this);
            e.Handled = true;
            return;
        }
        if (!touch && !secondary && !point.Properties.IsLeftButtonPressed) return;
        if (secondary && (_collapsed || !_controller.Settings.LongPress)) return;
        _collapse.Stop();
        DismissNotice();
        UpdateRing();
        _start = this.PointToScreen(point.Position);
        _origin = Position;
        _touch = touch;
        _secondary = secondary;
        _pressedAt = Environment.TickCount64;
        _pressReady = _controller.Status.Ready && !_collapsed;
        _pointer = e.Pointer;
        _pointer.Capture(this);
        if (_pressReady && _controller.Settings.LongPress) _hold.Start();
        e.Handled = true;
    }

    private void TickHold()
    {
        if (_promotion.IsEnabled) return;
        _face.Ring.Progress = Gesture.ResolveProgress(Environment.TickCount64 - _pressedAt, _controller.Settings.HoldMilliseconds);
        if (_face.Ring.Progress < 1) return;
        _hold.Stop();
        _face.Ring.Progress = 0;
        if (_pointer == null || _dragging) return;
        _picking = true;
        var side = Gesture.ResolvePickerOnLeft(_left);
        var rows = Gesture.ResolveRowCounts(side);
        var rowHeight = _touch ? 52d : 44d;
        var orb = Gesture.ResolveOrbSize(_controller.Settings.DockSize);
        _layout = Gesture.ResolveLayout(orb, _touch ? 96 : 78, rows.Count, rowHeight, side);
        var rect = _layout.PickerRect;
        var size = _layout.WindowSize;
        _orbCenterX = side ? size.Width - Gesture.SlabPadding - orb / 2 : Gesture.SlabPadding + orb / 2;
        var y = rect.Y + Gesture.ResolveRowCenterOffset(Gesture.ResolveRowIndex(rows, 1), rowHeight);
        var p = new PixelPoint(_start.X - Pixels(_orbCenterX), _start.Y - Pixels(y));
        var accent = Accent;
        var fill = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(.1, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(.9, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Gesture.Lighten(accent, .3), 0), new GradientStop(accent, 1) }
        };
        var surface = ThemeColor("SolidBackgroundFillColorQuarternaryBrush",
            ActualThemeVariant == ThemeVariant.Dark ? Color.FromRgb(44, 44, 44) : Colors.White);
        var backdrop = new Border
        {
            Width = rect.Width + 12, Height = rect.Height + 12, CornerRadius = new(18), BorderThickness = new(1),
            Background = new SolidColorBrush(Color.FromArgb(214, surface.R, surface.G, surface.B)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(46, accent.R, accent.G, accent.B)),
            BoxShadow = BoxShadows.Parse("0 8 22 0 #44000000")
        };
        Canvas.SetLeft(backdrop, rect.X - 6);
        Canvas.SetTop(backdrop, rect.Y - 6);
        _slider.ActiveForeground = new SolidColorBrush(ThemeColor("TextOnAccentFillColorPrimaryBrush", Colors.White));
        _slider.RowCounts = rows;
        _slider.SelectedCount = 1;
        _slider.RowHeight = rowHeight;
        _slider.LabelFontSize = rowHeight * .4;
        _slider.Width = rect.Width;
        _slider.RowBrush = Brushes.Transparent;
        _slider.ActiveRowBrush = fill;
        _slider.ActiveRowBorderBrush = new SolidColorBrush(Gesture.Lighten(accent, .35));
        _slider.ActiveRowShadow = BoxShadows.Parse($"0 0 18 2 #{accent.R:X2}{accent.G:X2}{accent.B:X2}");
        Canvas.SetLeft(_slider, rect.X);
        Canvas.SetTop(_slider, rect.Y);
        _orb.Width = _orb.Height = orb;
        _orb.CornerRadius = new(orb / 2);
        _orb.Background = fill;
        var peopleIcon = FlashFace.Icon(FluentIcons.PeopleFilled, orb * .46);
        peopleIcon.Foreground = _slider.ActiveForeground;
        var badge = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new(0, 0, -8, -4), MinWidth = 24, Height = 24, Padding = new(6, 0), CornerRadius = new(12),
            Background = new SolidColorBrush(surface), BorderThickness = new(1), Child = _badge
        };
        badge.Bind(Border.BorderBrushProperty, badge.GetResourceObservable("SurfaceStrokeColorDefaultBrush"));
        _orb.Child = new Panel { Children = { peopleIcon, badge } };
        Content = new Canvas { IsHitTestVisible = false, Children = { backdrop, _slider, _orb } };
        Width = size.Width;
        Height = size.Height;
        Position = Clamp(p, Area(_start), Pixels(Width), Pixels(Height));
        Select(_start);
    }

    private void Select(PixelPoint screen)
    {
        var point = (screen - Position).ToPoint(RenderScaling);
        var start = (_start - Position).ToPoint(RenderScaling);
        var rect = _layout.PickerRect;
        var count = Gesture.ShouldCancelForDrag(start, point, Gesture.ResolveSelectionActivationDistance(_touch))
            ? Gesture.ResolveCount(point.Y, rect.Y, rect.Height, _slider.RowCounts) : 1;
        _slider.SelectedCount = count;
        _badge.Text = count == 0 ? "退出" : count.ToString();
        var center = Gesture.ResolveOrbCenter(new Point(_orbCenterX, point.Y), _layout.WindowSize, _orb.Width);
        Canvas.SetLeft(_orb, center.X - _orb.Width / 2);
        Canvas.SetTop(_orb, center.Y - _orb.Height / 2);
    }

    private void MovePointer(object? sender, PointerEventArgs e)
    {
        if (e.Pointer != _pointer) return;
        var screen = this.PointToScreen(e.GetPosition(this));
        if (_picking) { Select(screen); return; }
        var delta = screen - _start;
        if (!_dragging && !Gesture.ShouldCancelForDrag(default, delta.ToPoint(RenderScaling), _touch)) return;
        _dragging = true;
        _hold.Stop();
        _face.Ring.Progress = 0;
        if (!_controller.Settings.Draggable) return;
        if (_collapsed)
        {
            var area = Area(_expanded);
            Position = Clamp(new PixelPoint(_origin.X, _origin.Y + delta.Y), area, Pixels(Width), Pixels(Height));
        }
        else Position = _origin + delta;
    }

    private void ResetPointer()
    {
        var pointer = _pointer;
        _pointer = null;
        _promotion.Stop();
        if (pointer?.Captured == this) pointer.Capture(null);
        _hold.Stop();
        _face.Ring.Progress = 0;
        if (_picking && Content is Canvas canvas)
        {
            if (_badge.Parent is Border badge) badge.Child = null;
            _orb.Child = null;
            canvas.Children.Clear();
        }
        _picking = _dragging = false;
    }

    private void CancelGesture()
    {
        ResetPointer();
        ShowFace(_collapsed);
    }

    private async void Release(object? sender, PointerReleasedEventArgs e)
    {
        if (_pointer != e.Pointer) return;
        e.Handled = true;
        MovePointer(sender, e);
        var drag = _dragging;
        var count = !_pressReady || drag ? 0 : _picking ? _slider.SelectedCount : _secondary ? 0 : 1;
        ResetPointer();
        if (drag && !_controller.Settings.Draggable) { ShowFace(_collapsed); return; }
        if (drag)
        {
            if (_collapsed)
            {
                var area = Area(_expanded);
                var size = Pixels(ExpandedSize);
                _expanded = Clamp(new PixelPoint(_expanded.X, Position.Y - Pixels((ExpandedSize - Height) / 2)), area, size, size);
                ShowFace(true);
            }
            else Place(Position);
            try { _controller.Store.Configure(_controller.Settings with { X = _expanded.X, Y = _expanded.Y }); }
            catch (Exception ex) { ShowNotice($"位置未保存。{ex.Message}"); }
            return;
        }
        var expanding = _collapsed;
        ShowFace(false);
        if (expanding) return;
        if (count > 0) await _controller.DrawAsync(count);
        if (IsVisible && (!_controller.Status.Ready || _controller.Status.Label == "仅单人"))
            ShowNotice(_controller.Status.Hint);
    }
}
