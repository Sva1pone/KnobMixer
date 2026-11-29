using Microsoft.Win32;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KnobMixer.Controls;

public sealed class DesktopPreview : FrameworkElement
{
    public static readonly DependencyProperty OverlayImageProperty = DependencyProperty.Register(nameof(OverlayImage), typeof(ImageSource), typeof(DesktopPreview), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty GripBrushProperty = DependencyProperty.Register(nameof(GripBrush), typeof(Brush), typeof(DesktopPreview),
        new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));
    public ImageSource? OverlayImage { get => (ImageSource?)GetValue(OverlayImageProperty); set => SetValue(OverlayImageProperty, value); }
    public Brush GripBrush { get => (Brush)GetValue(GripBrushProperty); set => SetValue(GripBrushProperty, value); }
    private readonly ImageSource? wallpaper = LoadWallpaper();
    private readonly ImageSource fallback = new BitmapImage(new Uri("pack://application:,,,/KnobMixer;component/Assets/Guides/volume.png"));

    protected override void OnRender(DrawingContext context)
    {
        context.PushClip(new RectangleGeometry(new Rect(RenderSize), 10, 10));
        Brush backdrop = wallpaper is null ? new LinearGradientBrush(Color.FromRgb(148, 171, 221), Color.FromRgb(170, 155, 210), 70)
            : new ImageBrush(wallpaper) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Bottom };
        context.DrawRectangle(backdrop, null, new Rect(RenderSize));
        var source = OverlayImage ?? fallback;
        var width = Math.Max(1, ActualWidth - 12);
        var height = source is BitmapSource bitmap ? width * bitmap.Height / bitmap.Width : width / 2.2;
        height = Math.Min(height, ActualHeight - 65);
        context.DrawImage(source, new(6, ActualHeight - height - 42, width, height));
        var center = new Point(ActualWidth - 17, ActualHeight - height - 42);
        context.DrawEllipse(GripBrush, new Pen(new SolidColorBrush(Color.FromArgb(200, 245, 235, 255)), 1), center, 11, 11);
        var grip = new Pen(Brushes.White, 1.1);
        context.DrawLine(grip, new(center.X - 6, center.Y), new(center.X + 6, center.Y));
        context.DrawLine(grip, new(center.X, center.Y - 6), new(center.X, center.Y + 6));
        foreach (var sign in new[] { -1, 1 })
        {
            var axisX = center.X + sign * 6;
            var axisY = center.Y + sign * 6;
            context.DrawLine(grip, new(axisX, center.Y), new(axisX - sign * 2, center.Y - 2));
            context.DrawLine(grip, new(axisX, center.Y), new(axisX - sign * 2, center.Y + 2));
            context.DrawLine(grip, new(center.X, axisY), new(center.X - 2, axisY - sign * 2));
            context.DrawLine(grip, new(center.X, axisY), new(center.X + 2, axisY - sign * 2));
        }
        context.DrawRectangle(new SolidColorBrush(Color.FromArgb(225, 232, 233, 248)), null, new(0, ActualHeight - 29, ActualWidth, 29));
        var start = new SolidColorBrush(Color.FromRgb(62, 139, 224));
        for (var i = 0; i < 4; i++) context.DrawRectangle(start, null, new(13 + i % 2 * 7, ActualHeight - 21 + i / 2 * 7, 6, 6));
        context.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromRgb(83, 90, 125)), 1.5), new(47, ActualHeight - 16), 5, 5);
        context.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(83, 90, 125)), 1.5), new(51, ActualHeight - 12), new(55, ActualHeight - 8));
        context.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(222, 178, 67)), null, new(68, ActualHeight - 22, 17, 13), 2, 2);
        context.Pop();
    }

    private static ImageSource? LoadWallpaper()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop");
            var configured = key?.GetValue("WallPaper") as string;
            var stock = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Web", "Wallpaper", "Windows", "img0.jpg");
            var path = configured is not null && File.Exists(configured) ? configured : stock;
            if (!File.Exists(path)) return null;
            var image = new BitmapImage(); image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.DecodePixelWidth = 800;
            image.UriSource = new Uri(path); image.EndInit(); image.Freeze(); return image;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException) { return null; }
    }
}
