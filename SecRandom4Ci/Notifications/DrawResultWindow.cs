// Adapted from SECTL/SecRandom, Views/MainPages/QuickDrawPage and App.axaml.cs (GPL-3.0).
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using SecRandom4Ci.Floating;

namespace SecRandom4Ci.Notifications;

internal sealed class DrawResultWindow : Window
{
    private readonly QuickDrawResultGridPanel _cards = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly ScrollViewer _scroll = new()
    {
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center
    };
    private readonly EdgeCountdownRing _ring = new() { Margin = new(6), IsHitTestVisible = false };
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
        Title = "SecRandom 抽取结果";
        SystemDecorations = SystemDecorations.None;
        ShowInTaskbar = false;
        CanResize = false;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        WindowStartupLocation = WindowStartupLocation.Manual;
        SizeToContent = SizeToContent.WidthAndHeight;
        _focus = new(this);
        _focus.Apply(focusFree: true, topmost: true);
        _scroll.Content = _cards;
        var hint = new TextBlock
        {
            Text = "连续点击 3 次关闭窗口", FontSize = 12, Opacity = .68,
            Margin = new(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Center
        };
        hint.Bind(TextBlock.ForegroundProperty, hint.GetResourceObservable("TextFillColorPrimaryBrush"));
        Grid.SetRow(hint, 1);
        var surface = new Border
        {
            Margin = new(6), CornerRadius = new(8), BorderThickness = new(1), Opacity = .8,
            Child = new Grid { RowDefinitions = new("*,Auto"), Margin = new(10, 8), Children = { _scroll, hint } }
        };
        surface.Bind(Border.BackgroundProperty, surface.GetResourceObservable("SolidBackgroundFillColorBaseBrush"));
        surface.Bind(Border.BorderBrushProperty, surface.GetResourceObservable("ControlElevationBorderBrush"));
        Content = new Panel { Children = { surface, _ring } };
        surface.PointerPressed += OnPress;
        surface.PointerMoved += OnMove;
        surface.PointerReleased += OnRelease;
        surface.PointerCaptureLost += (_, e) => { if (e.Pointer == _press?.Pointer) _press = null; };
        _timer.Tick += (_, _) =>
        {
            if (_elapsed.Elapsed < _reveal) return;
            _ring.Progress = 1 - (_elapsed.Elapsed - _reveal) / _duration;
            if (_ring.Progress <= 0) Close();
        };
        Opened += (_, _) => { _focus.Apply(focusFree: true, topmost: true); FitScreen(); };
        SizeChanged += (_, e) => Center(e.NewSize);
        ScalingChanged += (_, _) => FitScreen();
        Screens.Changed += OnScreensChanged;
        Closed += (_, _) => { _timer.Stop(); Screens.Changed -= OnScreensChanged; };
    }

    public void Present(IReadOnlyList<string> names, int seconds, ResultAnimation? animation = null)
    {
        _timer.Stop();
        _press = null;
        _clicks = 0;
        _cards.Children.Clear();
        _scroll.Offset = default;
        var size = names.Count switch { 1 => 62, 2 => 59, 3 => 56, 4 => 53, _ => 50 };
        var labels = new List<TextBlock>(names.Count);
        foreach (var name in names)
        {
            var text = new TextBlock
            {
                Text = name, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
                FontWeight = FontWeight.SemiBold, FontSize = size, MaxWidth = 360,
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center
            };
            labels.Add(text);
            text.Bind(TextBlock.ForegroundProperty, text.GetResourceObservable("TextFillColorPrimaryBrush"));
            var card = new Border
            {
                Margin = new(4), Padding = new(14, 10), CornerRadius = new(8), BorderThickness = new(1),
                MinWidth = 128, Child = text
            };
            card.Bind(Border.BackgroundProperty, card.GetResourceObservable("CardBackgroundFillColorDefaultBrush"));
            card.Bind(Border.BorderBrushProperty, card.GetResourceObservable("AccentFillColorDefaultBrush"));
            _cards.Children.Add(card);
            // Keep a duplicate-name suffix together when its closing bracket would wrap.
            var number = name.LastIndexOf('（');
            if (number > 0 && name.EndsWith('）'))
            {
                var suffix = new FormattedText(name[number..], System.Globalization.CultureInfo.CurrentCulture,
                    text.FlowDirection, new Typeface(text.FontFamily, text.FontStyle, text.FontWeight), size, text.Foreground);
                text.FontSize = Math.Clamp(Math.Floor(size * (text.MaxWidth - 8) / suffix.Width), size * .6, size);
            }
        }
        animation?.Attach(labels);
        _reveal = animation?.Duration ?? TimeSpan.Zero;
        _duration = TimeSpan.FromSeconds(Math.Clamp(seconds, 0, 60));
        _ring.IsVisible = _duration > TimeSpan.Zero;
        _ring.Progress = 1;
        FitScreen();
        if (!IsVisible) Show();
        _focus.ReassertTopmost();
        _elapsed.Restart();
        if (_ring.IsVisible) _timer.Start();
    }

    private void OnScreensChanged(object? sender, EventArgs e) => FitScreen();

    private void FitScreen()
    {
        var area = Screens.Primary?.WorkingArea ?? new PixelRect(0, 0, 1280, 720);
        var scale = Screens.Primary?.Scaling ?? RenderScaling;
        MaxWidth = Math.Max(1, area.Width / scale - 32);
        MaxHeight = Math.Max(1, area.Height / scale - 32);
        MinWidth = Math.Min(280, MaxWidth);
        MinHeight = Math.Min(160, MaxHeight);
        _cards.InvalidateMeasure();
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
