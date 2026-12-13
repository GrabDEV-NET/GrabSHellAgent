using System.Windows;
using System.Windows.Media;

namespace GrabSHell.App;

/// <summary>
/// Glowing lines of the futuristic designs. Drawn as several translucent lines instead of a blur effect, which would have to be
/// calculated again with every output of a terminal next to it.
/// </summary>
internal sealed class Glow : FrameworkElement
{
    private static readonly (double Width, byte Alpha)[] Layers = [(9, 0x10), (6, 0x1C), (3.5, 0x38), (1.4, 0xFF)];
    private bool _active = true;

    /// <summary>The line at the top of the window instead of a frame.</summary>
    public bool IsLine { get; set; }
    public bool IsActive { get => _active; set { _active = value; InvalidateVisual(); } }

    public Glow()
    {
        IsHitTestVisible = false;
        Loaded += (_, _) => { Theme.Changed += InvalidateVisual; InvalidateVisual(); };
        Unloaded += (_, _) => Theme.Changed -= InvalidateVisual;
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (Theme.Colors is not { Glow: true } colors || ActualWidth < 40 || ActualHeight < 4) return;
        foreach (var (width, alpha) in Layers)
        {
            if (!_active) break;
            var pen = new Pen(new SolidColorBrush(colors.AccentColor.ToColor(alpha)), width) { LineJoin = PenLineJoin.Round };
            pen.Freeze();
            if (IsLine)
            {
                // Runs along the title bar, with a step to the right end.
                double step = ActualWidth * 0.78, low = ActualHeight - 2;
                var line = new StreamGeometry();
                using (var g = line.Open())
                {
                    g.BeginFigure(new Point(0, low), false, false);
                    g.PolyLineTo([new(step, low), new(step + low, 1), new(ActualWidth, 1)], true, true);
                }
                line.Freeze();
                dc.DrawGeometry(null, pen, line);
            }
            else dc.DrawRoundedRectangle(null, pen, new Rect(0.5, 0.5, ActualWidth - 1, ActualHeight - 1), 7, 7);
        }
    }
}
