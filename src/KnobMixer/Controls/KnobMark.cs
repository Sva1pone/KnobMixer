using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KnobMixer.Controls;

public sealed class KnobMark : Image
{
    private static readonly Lazy<BitmapSource> Artwork = new(LoadArtwork);
    public KnobMark() { Source = Artwork.Value; Stretch = Stretch.Uniform; RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality); }

    private static BitmapSource LoadArtwork()
    {
        var image = new BitmapImage(new Uri("pack://application:,,,/KnobMixer;component/Assets/Brand/Knob.png"));
        var pixels = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        var stride = pixels.PixelWidth * 4;
        var data = new byte[stride * pixels.PixelHeight]; pixels.CopyPixels(data, stride, 0);
        var left = pixels.PixelWidth; var top = pixels.PixelHeight; var right = -1; var bottom = -1;
        for (var y = 0; y < pixels.PixelHeight; y++)
            for (var x = 0; x < pixels.PixelWidth; x++)
                if (data[y * stride + x * 4 + 3] > 20)
                { left = Math.Min(left, x); top = Math.Min(top, y); right = Math.Max(right, x); bottom = Math.Max(bottom, y); }
        if (right < left) { image.Freeze(); return image; }
        const int padding = 12;
        left = Math.Max(0, left - padding); top = Math.Max(0, top - padding);
        right = Math.Min(pixels.PixelWidth - 1, right + padding); bottom = Math.Min(pixels.PixelHeight - 1, bottom + padding);
        var framed = new CroppedBitmap(image, new(left, top, right - left + 1, bottom - top + 1)); framed.Freeze(); return framed;
    }
}