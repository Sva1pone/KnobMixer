using System.Windows.Media;
using System.Windows.Media.Animation;

namespace KnobMixer.Controls;

internal sealed class TrackSwitchCue : FrameworkElement
{
    private static readonly DependencyProperty TravelProperty = DependencyProperty.Register("Travel", typeof(double),
        typeof(TrackSwitchCue), new FrameworkPropertyMetadata(1d, FrameworkPropertyMetadataOptions.AffectsRender));
    private readonly Color accent;
    private readonly int direction;
    private readonly double intensity;

    public TrackSwitchCue(Color accent, int direction, double intensity)
    {
        this.accent = accent;
        this.direction = direction;
        this.intensity = intensity;
        Width = 36;
        Height = 36;
        IsHitTestVisible = false;
        if (intensity > 0)
            BeginAnimation(TravelProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(480))
            { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop });
    }

    protected override void OnRender(DrawingContext context)
    {
        var travel = (double)GetValue(TravelProperty);
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        var pulse = Math.Sin(travel * Math.PI) * intensity;
        var surface = new SolidColorBrush(Color.FromArgb((byte)(26 + pulse * 34), accent.R, accent.G, accent.B));
        var outline = new SolidColorBrush(Color.FromArgb((byte)(52 + pulse * 100), accent.R, accent.G, accent.B));
        context.DrawEllipse(surface, new Pen(outline, 1), center, 15, 15);
        context.PushTransform(new TranslateTransform(center.X, center.Y));
        context.PushTransform(new ScaleTransform(direction, 1));
        if (travel < 1)
        {
            var sweep = new StreamGeometry();
            var angle = travel * Math.PI * 1.8;
            using (var path = sweep.Open())
            {
                path.BeginFigure(new(0, -15), false, false);
                path.ArcTo(new Point(15 * Math.Sin(angle), -15 * Math.Cos(angle)), new Size(15, 15), 0,
                    angle > Math.PI, SweepDirection.Clockwise, true, false);
            }
            context.PushOpacity(pulse);
            context.DrawGeometry(null, new Pen(new SolidColorBrush(accent), 1.7), sweep);
            context.Pop();
            context.PushOpacity(pulse * .66);
            DrawArrow(context, -8 * (1 - travel) - 5, 1.2);
            context.Pop();
        }
        DrawArrow(context, -5 * (1 - travel), 1.65);
        context.Pop();
        context.Pop();
    }

    private void DrawArrow(DrawingContext context, double x, double thickness)
    {
        var stroke = new Pen(new SolidColorBrush(accent), thickness)
            { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        var arrow = new StreamGeometry();
        using (var path = arrow.Open())
        {
            path.BeginFigure(new(x - 6, 0), false, false);
            path.LineTo(new(x + 6, 0), true, false);
            path.BeginFigure(new(x + 1, -5), false, false);
            path.LineTo(new(x + 6, 0), true, false);
            path.LineTo(new(x + 1, 5), true, false);
        }
        context.DrawGeometry(null, stroke, arrow);
    }
}
