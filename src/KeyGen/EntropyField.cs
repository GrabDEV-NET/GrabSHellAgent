using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using GrabSHell.App;
using GrabSHell.Core.Keys;

namespace GrabSHell.KeyGen;

/// <summary>The area for moving the mouse while a key is created, with a glowing trail. Can be skipped: the key then only uses the random numbers of Windows.</summary>
internal sealed class EntropyField : FrameworkElement
{
    private const int TrailLength = 70;
    private readonly MouseEntropy _entropy = new();
    private readonly Queue<Point> _trail = new();

    public bool IsCollecting { get; private set; }
    /// <summary>Enough was collected.</summary>
    public event Action? Completed;

    public EntropyField()
    {
        ClipToBounds = true;
        Loaded += (_, _) => Theme.Changed += InvalidateVisual;
        Unloaded += (_, _) => Theme.Changed -= InvalidateVisual;
    }

    public void Start()
    {
        IsCollecting = true;
        Cursor = Cursors.Cross;
        InvalidateVisual();
    }

    /// <summary>Returns what was collected, or null, and ends the collection.</summary>
    public byte[]? Take()
    {
        IsCollecting = false;
        Cursor = null;
        _trail.Clear();
        InvalidateVisual();
        return _entropy.Take();
    }

    /// <summary>Also for the check of the display.</summary>
    internal void Add(Point position)
    {
        if (!IsCollecting) return;
        _entropy.Add(position.X, position.Y, Stopwatch.GetTimestamp());
        _trail.Enqueue(position);
        if (_trail.Count > TrailLength) _trail.Dequeue();
        InvalidateVisual();
        if (_entropy.Progress >= 1) Completed?.Invoke();
    }

    protected override void OnMouseMove(MouseEventArgs e) => Add(e.GetPosition(this));

    protected override void OnRender(DrawingContext dc)
    {
        Brush Resource(string key) => TryFindResource(key) as Brush ?? Brushes.Gray;
        var accent = (Resource("BrandTextBrush") as SolidColorBrush)?.Color ?? Colors.DodgerBlue;
        Brush Tint(byte alpha) => new SolidColorBrush(Color.FromArgb(alpha, accent.R, accent.G, accent.B));
        var area = new Rect(0.5, 0.5, Math.Max(0, ActualWidth - 1), Math.Max(0, ActualHeight - 1));
        dc.DrawRoundedRectangle(Tint(IsCollecting ? (byte)0x20 : (byte)0x0C), new Pen(Tint(IsCollecting ? (byte)0xFF : (byte)0x50), IsCollecting ? 1.5 : 1), area, 7, 7);

        var points = _trail.ToArray();
        for (int i = 1; i < points.Length; i++)
        {
            double age = (double)i / points.Length;
            foreach (var (width, alpha) in new[] { (9.0, 0x18), (4.5, 0x40), (1.6, 0xFF) })
                dc.DrawLine(new Pen(Tint((byte)(alpha * age)), width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, points[i - 1], points[i]);
        }
        if (points.Length > 0)
        {
            dc.DrawEllipse(Tint(0x30), null, points[^1], 11, 11);
            dc.DrawEllipse(Tint(0xFF), null, points[^1], 3.5, 3.5);
        }

        double progress = _entropy.Progress;
        // A right-to-left window mirrors everything that is drawn, which would also mirror the letters.
        if (FlowDirection == FlowDirection.RightToLeft) dc.PushTransform(new ScaleTransform(-1, 1, ActualWidth / 2, 0));
        var text = new FormattedText(T.S(IsCollecting ? "entropy_move" : "entropy_hint"), CultureInfo.CurrentUICulture, FlowDirection, new Typeface(SystemFonts.MessageFontFamily, FontStyles.Normal, IsCollecting ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal),
            IsCollecting ? 15 : 13, Resource(IsCollecting ? "TextFillColorPrimaryBrush" : "TextFillColorSecondaryBrush"), VisualTreeHelper.GetDpi(this).PixelsPerDip) { MaxTextWidth = Math.Max(1, ActualWidth - 40), TextAlignment = TextAlignment.Center };
        dc.DrawText(text, new Point(FlowDirection == FlowDirection.RightToLeft ? ActualWidth - 20 : 20, (ActualHeight - text.Height) / 2 - 4));
        if (FlowDirection == FlowDirection.RightToLeft) dc.Pop();

        double full = Math.Max(0, ActualWidth - 28);
        dc.DrawRoundedRectangle(Tint(0x28), null, new Rect(14, ActualHeight - 14, full, 4), 2, 2);
        if (progress > 0) dc.DrawRoundedRectangle(Tint(0xFF), null, new Rect(14, ActualHeight - 14, full * progress, 4), 2, 2);
    }
}
