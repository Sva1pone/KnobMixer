using System.Windows.Media;
using System.Windows.Media.Animation;

namespace KnobMixer.Controls;

public sealed class OverlayMotionSurface : FrameworkElement
{
    public static readonly DependencyProperty PhaseProperty = DependencyProperty.Register(nameof(Phase), typeof(double), typeof(OverlayMotionSurface),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty EnergyProperty = DependencyProperty.Register(nameof(Energy), typeof(double), typeof(OverlayMotionSurface),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty SweepProperty = DependencyProperty.Register("Sweep", typeof(double), typeof(OverlayMotionSurface),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    public double Phase { get => (double)GetValue(PhaseProperty); set => SetValue(PhaseProperty, value); }
    public double Energy { get => (double)GetValue(EnergyProperty); set => SetValue(EnergyProperty, value); }
    private int direction = 1;
    private Color color = Color.FromRgb(185, 166, 211);
    public Color AccentColor { get; set; } = Color.FromRgb(191, 164, 222);
    private double sweepStrength;

    public void Respond(int turn, double intensity, bool muted, bool animate, bool trackChange = false)
    {
        direction = turn < 0 ? -1 : 1; color = muted ? Color.FromRgb(210, 161, 180) : AccentColor;
        sweepStrength = intensity;
        BeginAnimation(SweepProperty, animate && trackChange && intensity > 0
            ? new DoubleAnimation(.01, 1, TimeSpan.FromMilliseconds(440))
                { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop }
            : null);
        if (!animate || intensity <= 0) { BeginAnimation(EnergyProperty, null); Energy = 0; return; }
        var frames = new DoubleAnimationUsingKeyFrames();
        frames.KeyFrames.Add(new LinearDoubleKeyFrame(Energy, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        frames.KeyFrames.Add(new EasingDoubleKeyFrame(intensity, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(100)), new QuadraticEase()));
        frames.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1100)), new CubicEase { EasingMode = EasingMode.EaseOut }));
        BeginAnimation(EnergyProperty, frames);
        BeginAnimation(PhaseProperty, new DoubleAnimation(Phase, Phase + 1, TimeSpan.FromMilliseconds(1100)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
    }

    protected override void OnRender(DrawingContext context)
    {
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        var ambient = new RadialGradientBrush(Color.FromArgb(35, AccentColor.R, AccentColor.G, AccentColor.B), Colors.Transparent)
            { Center = new(.07, .12), GradientOrigin = new(.07, .12), RadiusX = .8, RadiusY = .9 };
        context.DrawRectangle(ambient, null, new Rect(0, 0, ActualWidth, ActualHeight));
        var crest = new StreamGeometry();
        var wavePhase = Energy * Math.Sin(Phase * Math.PI * 2) * direction;
        var bottom = ActualHeight;
        var width = ActualWidth;
        using (var path = crest.Open())
        {
            path.BeginFigure(new(width * .30, bottom + .5), false, false);
            path.BezierTo(new(width * .57, bottom + 2), new(width * (.70 + .09 * wavePhase), bottom - 25),
                new(width * (.82 + .08 * wavePhase), bottom - 21), true, false);
            path.BezierTo(new(width * .91, bottom - 19), new(width * .94, bottom - 10),
                new(width, bottom - 7), true, false);
        }
        for (var layer = 5; layer >= 1; layer--)
        {
            var tint = Color.FromArgb((byte)(layer == 1 ? 135 : 24), AccentColor.R, AccentColor.G, AccentColor.B);
            var sheen = new LinearGradientBrush(Colors.Transparent, tint, 0);
            sheen.GradientStops.Add(new(tint, .78));
            context.DrawGeometry(null, new Pen(sheen, layer * 1.4), crest);
        }
        var sweep = (double)GetValue(SweepProperty);
        if (sweep > 0 && sweep < 1)
        {
            var centerX = direction > 0 ? sweep : 1 - sweep;
            var highlight = Color.FromArgb((byte)(180 * sweepStrength * Math.Sin(sweep * Math.PI)), color.R, color.G, color.B);
            var trail = new RadialGradientBrush(highlight, Colors.Transparent)
                { Center = new(centerX, 0), GradientOrigin = new(centerX, 0), RadiusX = .22, RadiusY = 1 };
            context.DrawRectangle(trail, null, new Rect(0, 0, width, 2));
        }
        if (Energy < .001) return;
        var fraction = Phase - Math.Floor(Phase);
        var center = direction > 0 ? fraction * 1.6 - .3 : 1.3 - fraction * 1.6;
        var illumination = Color.FromArgb((byte)Math.Clamp(100 * Energy * Math.Sin(fraction * Math.PI), 0, 255), color.R, color.G, color.B);
        var beam = new RadialGradientBrush(illumination, Colors.Transparent) { Center = new(center, .6), GradientOrigin = new(center, .6), RadiusX = .55, RadiusY = 1.2 };
        context.DrawRectangle(beam, null, new Rect(0, 0, ActualWidth, ActualHeight));
        for (var ribbon = 0; ribbon < 3; ribbon++)
        {
            var geometry = new StreamGeometry();
            using (var path = geometry.Open())
            {
                var baseline = ActualHeight * (.82 + ribbon * .055);
                for (var i = 0; i <= 24; i++)
                {
                    var x = ActualWidth * i / 24;
                    var y = baseline + Math.Sin(i / 24d * Math.PI * 2 + Phase * direction * Math.PI * 2 + ribbon * .6) * (7 + ribbon * 2) * Energy;
                    if (i == 0) path.BeginFigure(new(x, y), false, false);
                    else path.LineTo(new(x, y), true, false);
                }
            }
            var brush = new LinearGradientBrush();
            brush.GradientStops.Add(new(Colors.Transparent, 0));
            brush.GradientStops.Add(new(Color.FromArgb((byte)(Energy * (60 - ribbon * 12)), color.R, color.G, color.B), .5));
            brush.GradientStops.Add(new(Colors.Transparent, 1));
            context.DrawGeometry(null, new Pen(brush, ribbon == 0 ? 1.2 : .7), geometry);
        }
    }
}
