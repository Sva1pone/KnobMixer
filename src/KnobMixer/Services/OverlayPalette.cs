using System.Windows.Media;

namespace KnobMixer.Services;

public sealed record OverlayPalette(Color Text, Color Secondary, Color Accent, Color Top, Color Middle, Color Bottom, Color Rim)
{
    public static OverlayPalette From(OverlaySettings settings)
    {
        var dark = settings.Theme == OverlayTheme.Dark || settings.Theme == OverlayTheme.System && ThemeService.SystemIsDark;
        var (accent, darkInk, darkBase, lightBase) = settings.Accent switch
        {
            OverlayAccent.Blue => (Rgb(0xB7DAFF), Rgb(0x204B79), Rgb(0x203850), Rgb(0xD9E9FA)),
            OverlayAccent.Rose => (Rgb(0xF5BBD9), Rgb(0x783253), Rgb(0x472B3B), Rgb(0xF6DFEB)),
            OverlayAccent.Mint => (Rgb(0xB9ECC3), Rgb(0x2B5A36), Rgb(0x263F31), Rgb(0xDFF2E2)),
            OverlayAccent.Teal => (Rgb(0x9EE9E3), Rgb(0x115758), Rgb(0x203F42), Rgb(0xD3F1EE)),
            OverlayAccent.Amber => (Rgb(0xFFD48B), Rgb(0x67420C), Rgb(0x47351F), Rgb(0xF8EACD)),
            OverlayAccent.Coral => (Rgb(0xFFBAAA), Rgb(0x803E30), Rgb(0x482F2B), Rgb(0xF7DED7)),
            OverlayAccent.Graphite => (Rgb(0xDBDFE9), Rgb(0x3F495A), Rgb(0x303640), Rgb(0xE5E8EF)),
            _ => (Rgb(0xD8C0F4), Rgb(0x553677), Rgb(0x3D314D), Rgb(0xEBE1F6))
        };
        return dark ? new(Rgb(0xFAF7FF), Blend(Rgb(0xD7D9E2), accent, .28), accent,
            Blend(darkBase, accent, .16), darkBase, Blend(darkBase, Rgb(0x161722), .46), Blend(darkBase, accent, .58))
            : new(Rgb(0x262330), Blend(Rgb(0x444452), darkInk, .22), darkInk,
                Blend(lightBase, Colors.White, .70), lightBase, Blend(lightBase, accent, .35), Blend(lightBase, darkInk, .46));
    }

    private static Color Rgb(int color) => Color.FromRgb((byte)(color >> 16), (byte)(color >> 8), (byte)color);
    internal static Color Blend(Color first, Color second, double weight)
    {
        byte Channel(byte firstValue, byte secondValue) => (byte)Math.Round(firstValue + (secondValue - firstValue) * weight);
        return Color.FromRgb(Channel(first.R, second.R), Channel(first.G, second.G), Channel(first.B, second.B));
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
