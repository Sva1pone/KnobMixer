using System.Windows.Media;

namespace KnobMixer.Services;

public sealed record OverlayPalette(Color Text, Color Secondary, Color Accent, Color Top, Color Middle, Color Bottom, Color Rim)
{
    public static OverlayPalette From(OverlaySettings settings)
    {
        var dark = settings.Theme == OverlayTheme.Dark || settings.Theme == OverlayTheme.System && ThemeService.SystemIsDark;
        var accent = settings.Accent switch
        {
            OverlayAccent.Blue => Color.FromRgb(155, 181, 208),
            OverlayAccent.Rose => Color.FromRgb(208, 166, 189),
            _ => Color.FromRgb(191, 164, 222)
        };
        return dark ? new(Color.FromRgb(247, 242, 251), Color.FromRgb(218, 208, 227), accent,
            Color.FromRgb(107, 98, 119), Color.FromRgb(72, 66, 82), Color.FromRgb(62, 55, 75), Color.FromRgb(175, 157, 196))
            : new(Color.FromRgb(46, 36, 59), Color.FromRgb(101, 86, 118), Color.FromRgb((byte)(accent.R * .72), (byte)(accent.G * .66), (byte)(accent.B * .8)),
                Color.FromRgb(255, 252, 255), Color.FromRgb(238, 229, 247), Color.FromRgb(225, 212, 239), Color.FromRgb(174, 153, 196));
    }

    public Brush Surface(int opacity)
    {
        var alpha = (byte)Math.Round(opacity * 255d / 100);
        var brush = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 1) };
        brush.GradientStops.Add(new(Color.FromArgb(alpha, Top.R, Top.G, Top.B), 0));
        brush.GradientStops.Add(new(Color.FromArgb(alpha, Middle.R, Middle.G, Middle.B), .42));
        brush.GradientStops.Add(new(Color.FromArgb(alpha, Bottom.R, Bottom.G, Bottom.B), 1));
        return brush;
    }
}
