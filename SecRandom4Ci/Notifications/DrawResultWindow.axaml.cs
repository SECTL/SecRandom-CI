using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SecRandom4Ci.Floating;

namespace SecRandom4Ci.Notifications;

internal sealed partial class DrawResultWindow : Window
{
    private readonly DrawResultWindowViewModel _viewModel = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly Stopwatch _elapsed = new();
    private readonly WindowsFocus _focus;
    private TimeSpan _duration, _reveal;
    private PointerPressedEventArgs? _press;
    private Point _start;
    private long _firstClick;
    private int _clicks;

    public DrawResultWindow()
    {
        InitializeComponent();
        DataContext = _viewModel;
        _focus = new(this);
        _focus.Apply(focusFree: true, topmost: true);
        Surface.PointerPressed += OnPress;
        Surface.PointerMoved += OnMove;
        Surface.PointerReleased += OnRelease;
        Surface.PointerCaptureLost += (_, e) =>
        {
            if (e.Pointer == _press?.Pointer) _press = null;
        };
        _timer.Tick += OnTick;
        Opened += (_, _) =>
        {
            _focus.Apply(focusFree: true, topmost: true);
            FitScreen();
        };
        SizeChanged += (_, e) => Center(e.NewSize);
        ScalingChanged += (_, _) => FitScreen();
        Screens.Changed += OnScreensChanged;
        Closed += (_, _) =>
        {
            _timer.Stop();
            Screens.Changed -= OnScreensChanged;
        };
    }

    public void Present(IReadOnlyList<string> names, int seconds, ResultAnimation? animation = null)
    {
        _timer.Stop();
        _press = null;
        _clicks = 0;
        _viewModel.Present(names);
        Scroll.Offset = default;
        _reveal = animation?.Duration ?? TimeSpan.Zero;
        _duration = TimeSpan.FromSeconds(Math.Clamp(seconds, 0, 60));
        Ring.IsVisible = _duration > TimeSpan.Zero;
        Ring.Progress = 1;
        FitScreen();
        if (!IsVisible) Show();
        // Item containers are generated during layout; make sure the name TextBlocks reflect this round
        // before the window is measured or the animation attaches.
        UpdateLayout();
        AttachAnimation(animation);
        _focus.ReassertTopmost();
        _elapsed.Restart();
        if (Ring.IsVisible) _timer.Start();
    }

    private void AttachAnimation(ResultAnimation? animation)
    {
        if (animation is null) return;
        animation.Attach(ResultCards.GetVisualDescendants().OfType<TextBlock>().ToArray());
    }

    private void OnScreensChanged(object? sender, EventArgs e) => FitScreen();

    private void OnTick(object? sender, EventArgs e)
    {
        if (_elapsed.Elapsed < _reveal) return;
        Ring.Progress = 1 - (_elapsed.Elapsed - _reveal) / _duration;
        if (Ring.Progress <= 0) Close();
    }

    private void FitScreen()
    {
        var area = Screens.Primary?.WorkingArea ?? new PixelRect(0, 0, 1280, 720);
        var scale = Screens.Primary?.Scaling ?? RenderScaling;
        MaxWidth = Math.Max(1, area.Width / scale - 32);
        MaxHeight = Math.Max(1, area.Height / scale - 32);
        MinWidth = Math.Min(280, MaxWidth);
        MinHeight = Math.Min(160, MaxHeight);
        ResultCards.InvalidateMeasure();
        foreach (var panel in ResultCards.GetVisualDescendants().OfType<QuickDrawResultGridPanel>())
            panel.InvalidateMeasure();
        Center(Bounds.Size);
    }

    private void Center(Size size)
    {
        var screen = Screens.Primary;
        if (screen == null) return;
        var area = screen.WorkingArea;
        Position = new PixelPoint(area.X + Math.Max(0, (int)((area.Width - size.Width * screen.Scaling) / 2)),
            area.Y + Math.Max(0, (int)((area.Height - size.Height * screen.Scaling) / 2)));
    }

    private void OnPress(object? sender, PointerPressedEventArgs e)
    {
        if (!e.Pointer.IsPrimary || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _press = e;
        _start = e.GetPosition(this);
    }

    private void OnMove(object? sender, PointerEventArgs e)
    {
        if (_press is not { } press || press.Pointer != e.Pointer || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var delta = e.GetPosition(this) - _start;
        if (Math.Abs(delta.X) < 4 && Math.Abs(delta.Y) < 4) return;
        _press = null;
        _clicks = 0;
        BeginMoveDrag(press);
    }

    private void OnRelease(object? sender, PointerReleasedEventArgs e)
    {
        if (_press?.Pointer != e.Pointer || e.InitialPressMouseButton != MouseButton.Left) return;
        _press = null;
        var now = Environment.TickCount64;
        if (_clicks == 0 || now - _firstClick > 500) { _firstClick = now; _clicks = 0; }
        if (++_clicks == 3) Close();
    }
}
