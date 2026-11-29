namespace KnobMixer.Core;

public enum OverlayAnchor { TopLeft, TopCenter, TopRight, CenterLeft, Center, CenterRight, BottomLeft, BottomCenter, BottomRight }
public enum OverlayTheme { System, Light, Dark }
public enum OverlayShape { Rounded, SoftRectangle }
public enum OverlayAccent { Lavender, Blue, Rose, Mint, Teal, Amber, Coral, Graphite }

public sealed record OverlaySettings
{
    public int Width { get; init; } = 300;
    public int ScalePercent { get; init; } = 100;
    public int OpacityPercent { get; init; } = 96;
    public OverlayAnchor Anchor { get; init; } = OverlayAnchor.BottomCenter;
    public int Monitor { get; init; } = -1;
    public int EdgeMargin { get; init; } = 20;
    public int OffsetX { get; init; }
    public int OffsetY { get; init; }
    public double VolumeSeconds { get; init; } = 1.4;
    public double TrackSeconds { get; init; } = 4;
    public bool ShowArtwork { get; init; } = true;
    public bool ShowAlbum { get; init; } = true;
    public bool ShowPreviousTrack { get; init; } = true;
    public bool ShowTimeline { get; init; } = true;
    public bool ShowTrackOnVolume { get; init; } = true;
    public bool ShowAutomaticTrackChanges { get; init; } = true;
    public int MotionIntensityPercent { get; init; } = 65;
    public OverlayTheme Theme { get; init; }
    public OverlayShape Shape { get; init; }
    public OverlayAccent Accent { get; init; }
    public bool ShowHints { get; init; }

    public OverlaySettings Normalize() => this with
    {
        Width = Math.Clamp(Width, 220, 640), ScalePercent = Math.Clamp(ScalePercent, 60, 160),
        OpacityPercent = Math.Clamp(OpacityPercent, 50, 100),
        MotionIntensityPercent = Math.Clamp(MotionIntensityPercent, 0, 100),
        Theme = Enum.IsDefined(Theme) ? Theme : OverlayTheme.System,
        Shape = Enum.IsDefined(Shape) ? Shape : OverlayShape.Rounded,
        Accent = Enum.IsDefined(Accent) ? Accent : OverlayAccent.Lavender,
        Anchor = Enum.IsDefined(Anchor) ? Anchor : OverlayAnchor.BottomCenter,
        Monitor = Math.Max(-2, Monitor), EdgeMargin = Math.Clamp(EdgeMargin, 0, 300),
        OffsetX = Math.Clamp(OffsetX, -3000, 3000), OffsetY = Math.Clamp(OffsetY, -3000, 3000),
        VolumeSeconds = double.IsFinite(VolumeSeconds) ? Math.Clamp(VolumeSeconds, .5, 10) : 1.4,
        TrackSeconds = double.IsFinite(TrackSeconds) ? Math.Clamp(TrackSeconds, 1, 15) : 4
    };
}

public static class OverlayPlacement
{
    public static (int X, int Y) OffsetsForPosition(double x, double y, double left, double top, double workWidth,
        double workHeight, double width, double height, OverlaySettings settings, double dpiScale = 1)
    {
        var origin = Calculate(left, top, workWidth, workHeight, width, height, settings with { OffsetX = 0, OffsetY = 0 }, dpiScale);
        return ((int)Math.Round((x - origin.X) / dpiScale), (int)Math.Round((y - origin.Y) / dpiScale));
    }

    public static (double X, double Y) Calculate(double left, double top, double workWidth, double workHeight,
        double width, double height, OverlaySettings settings, double dpiScale = 1)
    {
        settings = settings.Normalize();
        var column = (int)settings.Anchor % 3;
        var row = (int)settings.Anchor / 3;
        var margin = settings.EdgeMargin * dpiScale;
        var x = left + (column == 0 ? margin : column == 1 ? (workWidth - width) / 2 : workWidth - width - margin);
        var y = top + (row == 0 ? margin : row == 1 ? (workHeight - height) / 2 : workHeight - height - margin);
        return (Math.Clamp(x + settings.OffsetX * dpiScale, left, left + Math.Max(0, workWidth - width)),
            Math.Clamp(y + settings.OffsetY * dpiScale, top, top + Math.Max(0, workHeight - height)));
    }
}
