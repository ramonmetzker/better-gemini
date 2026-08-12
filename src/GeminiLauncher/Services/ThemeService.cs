using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace GeminiLauncher.Services;

public sealed class ThemeService : IDisposable
{
    private const int UseImmersiveDarkMode = 20;
    private const int BorderColor = 34;
    private const int CaptionColor = 35;
    private const int TextColor = 36;
    private const int SystemBackdropType = 38;
    private readonly Window _window;
    private bool _disposed;

    public ThemeService(Window window)
    {
        _window = window;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        SystemParameters.StaticPropertyChanged += OnSystemParametersChanged;
    }

    public void Apply()
    {
        var captureTheme = Environment.GetEnvironmentVariable("GEMINI_LAUNCHER_CAPTURE_THEME");
        var highContrast = SystemParameters.HighContrast ||
                           captureTheme?.Equals("high-contrast", StringComparison.OrdinalIgnoreCase) == true;
        var dark = !highContrast && (IsDarkMode() ||
                   captureTheme?.Equals("dark", StringComparison.OrdinalIgnoreCase) == true);
        var resources = Application.Current.Resources;

        Set(resources, "TextPrimaryBrush", highContrast ? SystemColors.WindowTextColor : dark ? Color.FromRgb(0xF5, 0xF5, 0xF5) : Color.FromRgb(0x1A, 0x1A, 0x1A));
        Set(resources, "TextSecondaryBrush", highContrast ? SystemColors.WindowTextColor : dark ? Color.FromRgb(0xC5, 0xC5, 0xC5) : Color.FromRgb(0x5D, 0x5D, 0x5D));
        var windowColor = highContrast ? SystemColors.WindowColor : dark ? Color.FromRgb(0x20, 0x20, 0x20) : Color.FromRgb(0xF3, 0xF3, 0xF3);
        Set(resources, "WindowFallbackBrush", windowColor);
        Set(resources, "WindowSurfaceBrush", highContrast ? windowColor : Color.FromArgb(0xFA, windowColor.R, windowColor.G, windowColor.B));
        Set(resources, "CardBrush", highContrast ? SystemColors.WindowColor : dark ? Color.FromRgb(0x2B, 0x2B, 0x2B) : Color.FromRgb(0xFB, 0xFB, 0xFB));
        Set(resources, "ControlBrush", highContrast ? SystemColors.ControlColor : dark ? Color.FromRgb(0x33, 0x33, 0x33) : Color.FromRgb(0xFF, 0xFF, 0xFF));
        Set(resources, "ControlStrokeBrush", highContrast ? SystemColors.ControlTextColor : dark ? Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x24, 0, 0, 0));
        Set(resources, "StrokeBrush", highContrast ? SystemColors.WindowTextColor : dark ? Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x14, 0, 0, 0));
        Set(resources, "CaptionHoverBrush", highContrast ? SystemColors.HighlightColor : dark ? Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x0D, 0, 0, 0));

        var accent = highContrast ? SystemColors.HighlightColor : SystemParameters.WindowGlassColor;
        if (accent.A < 0x80)
        {
            accent = Color.FromRgb(0x00, 0x67, 0xC0);
        }

        Set(resources, "AccentBrush", accent);
        Set(resources, "FocusBrush", highContrast ? SystemColors.HotTrackColor : accent);
        Set(resources, "AccentTextBrush", highContrast ? SystemColors.HighlightTextColor : IsLight(accent) ? Colors.Black : Colors.White);
        Set(resources, "SuccessBrush", highContrast ? SystemColors.WindowTextColor : dark ? Color.FromRgb(0x6C, 0xD9, 0x7E) : Color.FromRgb(0x0F, 0x7B, 0x0F));
        Set(resources, "ErrorBrush", highContrast ? SystemColors.WindowTextColor : dark ? Color.FromRgb(0xFF, 0x99, 0x8F) : Color.FromRgb(0xC4, 0x2B, 0x1C));

        var fallback = resources["WindowFallbackBrush"] as Brush ?? Brushes.Transparent;
        _window.Background = ApplyDwm(dark, highContrast, windowColor) ? Brushes.Transparent : fallback;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        SystemParameters.StaticPropertyChanged -= OnSystemParametersChanged;
        _disposed = true;
    }

    private static void Set(ResourceDictionary resources, string key, Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        resources[key] = brush;
    }

    private static bool IsDarkMode()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int value && value == 0;
        }
        catch
        {
            return false;
        }
    }

    private static bool IsLight(Color color) =>
        (0.2126 * color.R + 0.7152 * color.G + 0.0722 * color.B) > 150;

    private bool ApplyDwm(bool dark, bool highContrast, Color windowColor)
    {
        var handle = new WindowInteropHelper(_window).Handle;
        if (handle == IntPtr.Zero)
        {
            return false;
        }

        try
        {
            var darkValue = dark ? 1 : 0;
            _ = DwmSetWindowAttribute(handle, UseImmersiveDarkMode, ref darkValue, sizeof(int));

            if (!highContrast)
            {
                var captionColor = ToColorRef(windowColor);
                var textColor = ToColorRef(dark ? Colors.White : Color.FromRgb(0x1A, 0x1A, 0x1A));
                _ = DwmSetWindowAttribute(handle, CaptionColor, ref captionColor, sizeof(int));
                _ = DwmSetWindowAttribute(handle, BorderColor, ref captionColor, sizeof(int));
                _ = DwmSetWindowAttribute(handle, TextColor, ref textColor, sizeof(int));
            }

            var backdrop = highContrast || !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) ? 1 : 2;
            var result = DwmSetWindowAttribute(handle, SystemBackdropType, ref backdrop, sizeof(int));
            var source = HwndSource.FromHwnd(handle);
            if (result == 0 && backdrop == 2 && source?.CompositionTarget is not null)
            {
                source.CompositionTarget.BackgroundColor = Colors.Transparent;
                var margins = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
                return DwmExtendFrameIntoClientArea(handle, ref margins) == 0;
            }
        }
        catch (DllNotFoundException)
        {
            // Solid resource colors remain the reliable fallback.
        }
        catch (EntryPointNotFoundException)
        {
            // Solid resource colors remain the reliable fallback.
        }

        return false;
    }

    private static int ToColorRef(Color color) => color.R | (color.G << 8) | (color.B << 16);

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e) =>
        _window.Dispatcher.BeginInvoke(Apply);

    private void OnSystemParametersChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) =>
        _window.Dispatcher.BeginInvoke(Apply);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr window, ref Margins margins);

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins
    {
        public int Left;
        public int Right;
        public int Top;
        public int Bottom;
    }
}
