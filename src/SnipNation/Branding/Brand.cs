using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using SnipNation.Windows;

namespace SnipNation.Branding;

internal enum AppTheme
{
    Dark,
    Light
}

internal static class Brand
{
    internal static readonly FontFamily FontFamily =
        new(new Uri("pack://application:,,,/SnipNation;component/"), "./Assets/Fonts/#Inter");

    internal static Color ColorFor(string role) => (Color)Application.Current.FindResource($"Brand{role}");

    internal static SolidColorBrush BrushFor(string key) => (SolidColorBrush)Application.Current.FindResource(key);

    internal static AppTheme Theme { get; private set; }

    internal static void ApplyTheme(AppTheme theme)
    {
        if (Theme == theme)
            return;

        Theme = theme;
        var light = theme == AppTheme.Light;
        var application = Application.Current;
#pragma warning disable WPF0001
        application.ThemeMode = light ? ThemeMode.Light : ThemeMode.Dark;
#pragma warning restore WPF0001
        SetBrush("PaneBrush", light ? "LightBackground" : "Background");
        SetBrush("AccentBrush", light ? "LightAccent" : "Accent");
        SetBrush("InkBrush", light ? "Background" : "Foreground");
        SetBrush("MutedInkBrush", light ? "LightMuted" : "Muted");
        SetBrush("DividerBrush", light ? "LightMuted" : "Muted");
        SetBrush("HoverBrush", light ? "LightAccent" : "Accent");
        foreach (Window window in application.Windows)
            ApplyCaption(window);

        void SetBrush(string key, string role)
        {
            var brush = new SolidColorBrush(ColorFor(role)) { Opacity = BrushFor(key).Opacity };
            brush.Freeze();
            application.Resources[key] = brush;
        }
    }

    internal static uint Argb(string role)
    {
        var color = ColorFor(role);
        return (uint)color.A << 24 | (uint)color.R << 16 | (uint)color.G << 8 | color.B;
    }

    internal static void ApplyCaption(Window window)
    {
        const int borderColor = 34;
        const int captionColor = 35;
        const int textColor = 36;
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == 0)
            return;
        var background = ToColorRef(BrushFor("PaneBrush").Color);
        var foreground = ToColorRef(BrushFor("InkBrush").Color);
        NativeMethods.DwmSetWindowAttribute(handle, borderColor, in background, sizeof(int));
        NativeMethods.DwmSetWindowAttribute(handle, captionColor, in background, sizeof(int));
        NativeMethods.DwmSetWindowAttribute(handle, textColor, in foreground, sizeof(int));
    }

    private static int ToColorRef(Color color) => color.R | color.G << 8 | color.B << 16;
}
