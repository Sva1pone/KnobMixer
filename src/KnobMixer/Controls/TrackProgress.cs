using System.Windows.Media;

namespace KnobMixer.Controls;

public sealed class TrackProgress : FrameworkElement
{
    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(nameof(Progress), typeof(double), typeof(TrackProgress),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    public double Progress { get => (double)GetValue(ProgressProperty); set => SetValue(ProgressProperty, value); }

    protected override void OnRender(DrawingContext context)
    {
        var radius = ActualHeight / 2;
        context.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(35, 255, 255, 255)), null,
            new Rect(0, 0, ActualWidth, ActualHeight), radius, radius);
        var width = ActualWidth * Math.Clamp(Progress, 0, 1);
        if (width > 0) context.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(185, 166, 211)), null,
            new Rect(0, 0, width, ActualHeight), radius, radius);
    }
}
