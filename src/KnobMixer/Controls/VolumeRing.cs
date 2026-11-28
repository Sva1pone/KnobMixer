using System.Globalization;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace KnobMixer.Controls;

public sealed class VolumeRing : FrameworkElement
{
    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(nameof(Progress), typeof(double), typeof(VolumeRing), new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty MutedProperty = DependencyProperty.Register(nameof(Muted), typeof(bool), typeof(VolumeRing), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
    public double Progress { get => (double)GetValue(ProgressProperty); set => SetValue(ProgressProperty, value); }
    public bool Muted { get => (bool)GetValue(MutedProperty); set => SetValue(MutedProperty, value); }
    public bool ShowLabel { get; set; } = true;
    public Color AccentColor { get; set; } = Color.FromRgb(191, 164, 222);
    public Brush LabelBrush { get; set; } = Brushes.White;
    public static readonly DependencyProperty ArcOffsetProperty = DependencyProperty.Register(nameof(ArcOffset), typeof(double), typeof(VolumeRing), new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    public double ArcOffset { get => (double)GetValue(ArcOffsetProperty); set => SetValue(ArcOffsetProperty, value); }

    public void Respond(int direction, bool animate)
    {
        BeginAnimation(ArcOffsetProperty, null); ArcOffset = 0;
        if (animate) BeginAnimation(ArcOffsetProperty, new DoubleAnimation(-12 * direction, 0, TimeSpan.FromMilliseconds(300)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    public void SetLevel(double value, bool muted, bool animate)
    {
        Muted = muted;
        value = Math.Clamp(value, 0, 1);
        if (animate) BeginAnimation(ProgressProperty, new DoubleAnimation(value, TimeSpan.FromMilliseconds(150)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
        else { BeginAnimation(ProgressProperty, null); Progress = value; }
    }

    protected override void OnRender(DrawingContext context)
    {
        base.OnRender(context);
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        var radius = Math.Max(1, Math.Min(ActualWidth, ActualHeight) / 2 - 5);
        var amount = Math.Clamp(Progress, 0, 1);
        context.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)), 5), center, radius, radius);
        var color = Muted ? Color.FromRgb(210, 161, 180) : AccentColor;
        var pen = new Pen(new SolidColorBrush(color), 5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        context.PushTransform(new RotateTransform(ArcOffset, center.X, center.Y));
        if (amount >= .9999) context.DrawEllipse(null, pen, center, radius, radius);
        else if (amount > .0001)
        {
            var angle = amount * Math.PI * 2 - Math.PI / 2;
            var geometry = new StreamGeometry();
            using (var path = geometry.Open())
            {
                path.BeginFigure(new(center.X, center.Y - radius), false, false);
                path.ArcTo(new(center.X + radius * Math.Cos(angle), center.Y + radius * Math.Sin(angle)), new(radius, radius), 0, amount > .5, SweepDirection.Clockwise, true, false);
            }
            context.DrawGeometry(null, pen, geometry);
        }
        context.Pop();
        if (Muted)
        {
            context.PushTransform(new TranslateTransform(center.X - 13, center.Y - 12));
            context.DrawGeometry(Brushes.White, null, Geometry.Parse("M3,9 L8,9 14,4 14,20 8,15 3,15 Z"));
            var cross = new Pen(Brushes.White, 1.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            context.DrawLine(cross, new(18, 9), new(24, 15)); context.DrawLine(cross, new(24, 9), new(18, 15));
            context.Pop();
        }
        else if (ShowLabel)
        {
            var text = new FormattedText($"{Math.Round(amount * 100)}%", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI Semibold"), ActualWidth < 64 ? 16 : 20, LabelBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            context.DrawText(text, new(center.X - text.Width / 2, center.Y - text.Height / 2));
        }
    }
}
