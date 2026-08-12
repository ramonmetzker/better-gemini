using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GeminiLauncher.Services;

internal static class UiCapture
{
    private const string CaptureEnvironmentVariable = "GEMINI_LAUNCHER_CAPTURE_PATH";

    public static async Task CaptureIfRequestedAsync(Window window)
    {
        var outputPath = Environment.GetEnvironmentVariable(CaptureEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            return;
        }

        await window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Render);
        var fallback = Application.Current.Resources["WindowFallbackBrush"] as Brush ?? Brushes.Transparent;
        var originalBackground = window.Background;
        window.Background = fallback;
        window.InvalidateVisual();
        (window.Content as UIElement)?.InvalidateVisual();
        window.UpdateLayout();
        await window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Render);

        var dpi = VisualTreeHelper.GetDpi(window);
        var width = Math.Max(1, (int)Math.Ceiling(window.ActualWidth * dpi.DpiScaleX));
        var height = Math.Max(1, (int)Math.Ceiling(window.ActualHeight * dpi.DpiScaleY));
        var bitmap = new RenderTargetBitmap(width, height, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bitmap.Render(window);
        window.Background = originalBackground;

        var directory = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        await using var stream = File.Create(outputPath);
        encoder.Save(stream);
        await stream.FlushAsync();
        Application.Current.Shutdown();
    }
}
