using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KnobMixer.Services;

public sealed class ApplicationIcons
{
    private readonly Dictionary<string, ImageSource?> cache = new(StringComparer.OrdinalIgnoreCase);

    public ImageSource? Get(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        if (cache.TryGetValue(path, out var saved)) return saved;
        ImageSource? image = null;
        try
        {
            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
            if (icon is not null)
            {
                var bitmap = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(32, 32));
                bitmap.Freeze(); image = bitmap;
            }
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or System.ComponentModel.Win32Exception) { }
        cache[path] = image;
        return image;
    }
}
