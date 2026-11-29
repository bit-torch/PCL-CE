using Avalonia;
using Avalonia.Media;
using PCL.Kernel.App;

namespace PCL.Desktop.Services;

/// <summary>运行时应用强调色与界面字体。</summary>
public static class AppearanceService
{
    public static void Apply(LauncherSettings settings)
    {
        if (Application.Current is not { } application)
            return;

        if (Color.TryParse(settings.AccentColor, out var accent))
        {
            application.Resources["AccentColor"] = accent;
            application.Resources["AccentBrush"] = new SolidColorBrush(accent);
            application.Resources["AccentHoverBrush"] = new SolidColorBrush(Shade(accent, 0.82));
            application.Resources["AccentSoftBrush"] = new SolidColorBrush(Blend(accent, Colors.White, 0.9));
        }

        if (!string.IsNullOrWhiteSpace(settings.UiFontFamily))
            application.Resources["AppFontFamily"] = new FontFamily(settings.UiFontFamily);
    }

    private static Color Shade(Color color, double factor) => Color.FromArgb(
        color.A,
        (byte)Math.Clamp(color.R * factor, 0, 255),
        (byte)Math.Clamp(color.G * factor, 0, 255),
        (byte)Math.Clamp(color.B * factor, 0, 255));

    private static Color Blend(Color source, Color target, double amount) => Color.FromArgb(
        source.A,
        (byte)(source.R + (target.R - source.R) * amount),
        (byte)(source.G + (target.G - source.G) * amount),
        (byte)(source.B + (target.B - source.B) * amount));
}
