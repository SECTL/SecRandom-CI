// Adapted from SECTL/SecRandom, SecRandom.Core/Controls/EdgeCountdownRing.cs (GPL-3.0).
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using SecRandom4Ci.Floating;

namespace SecRandom4Ci.Notifications;

internal sealed class EdgeCountdownRing : Control
{
    private static readonly Color Start = Color.Parse("#2E8BFF"), End = Color.Parse("#EF4444");
    private static readonly Pen Track = new(new SolidColorBrush(Color.FromArgb(36, 128, 128, 128)), 6);
    private Size _size;
    private Point[] _points = [];
    private double _progress = 1;

    public double Progress
    {
        get => _progress;
        set { _progress = Math.Clamp(value, 0, 1); InvalidateVisual(); }
    }

    public override void Render(DrawingContext context)
    {
        var rect = new Rect(Bounds.Size).Deflate(3);
        if (rect.Width < 18 || rect.Height < 18) return;
        if (_size != Bounds.Size)
        {
            _size = Bounds.Size;
            var segments = Math.Clamp((int)((rect.Width + rect.Height) * 2 / 3), 32, 480);
            _points = new Point[segments + 1];
            for (var i = 0; i <= segments; i++)
                _points[i] = BorderedProgressRing.ResolvePoint((double)i / segments, rect, 9);
        }

        context.DrawRectangle(null, Track, rect, 9, 9);
        // The gap advances clockwise. The entire remaining stroke changes colour together.
        var elapsed = 1 - Progress;
        var color = QuickDrawLongPressGesture.LerpColor(Start, End, elapsed);
        var stroke = new Pen(new SolidColorBrush(Color.FromArgb(235, color.R, color.G, color.B)), 6,
            lineCap: PenLineCap.Round);
        var path = new StreamGeometry();
        using (var shape = path.Open())
        {
            shape.BeginFigure(BorderedProgressRing.ResolvePoint(elapsed, rect, 9), false);
            for (var i = 1 + (int)(elapsed * (_points.Length - 1)); i < _points.Length; i++)
                shape.LineTo(_points[i]);
            shape.EndFigure(false);
        }
        context.DrawGeometry(null, stroke, path);
    }
}
