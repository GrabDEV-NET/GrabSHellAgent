#if DEBUG
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GrabSHell.App;

/// <summary>Pictures of all open windows for checking the design; not part of the release.</summary>
internal static class DebugShots
{
    public static async void Save(string file)
    {
        await SaveOpen(file);
        Application.Current.Shutdown();
    }

    public static async Task SaveOpen(string file)
    {
        await Task.Delay(1500);
        foreach (Window window in Application.Current.Windows)
        {
            if (!window.IsVisible) continue;
            var dpi = VisualTreeHelper.GetDpi(window);
            var image = new RenderTargetBitmap((int)(window.ActualWidth * dpi.DpiScaleX), (int)(window.ActualHeight * dpi.DpiScaleY), 96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
            var back = new DrawingVisual(); // plain designs have a transparent window
            using (var dc = back.RenderOpen()) dc.DrawRectangle(Theme.IsDark ? Brushes.Black : Brushes.White, null, new Rect(window.RenderSize));
            image.Render(back);
            image.Render(window);
            using var stream = File.Create($"{file}.{window.GetType().Name}.png");
            new PngBitmapEncoder { Frames = { BitmapFrame.Create(image) } }.Save(stream);
        }
    }
}
#endif
