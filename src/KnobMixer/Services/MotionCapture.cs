using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace KnobMixer.Services;

public static class MotionCapture
{
    public static void Record(string path, Action<bool> complete)
    {
        var media = new YandexMediaController();
        var overlay = new OverlayWindow { MediaProvider = () => media.Current ?? new("Текущий трек", "Исполнитель", "", true) };
        overlay.ApplySettings(new() { Theme = OverlayTheme.Dark });
        overlay.Display(new("music", "Яндекс Музыка", new(true, "Громкость", .2, false, ["Яндекс Музыка"])));
        var encoder = new GifBitmapEncoder();
        var frame = 0;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
        timer.Tick += (_, _) =>
        {
            try
            {
                if (frame == 10) overlay.Display(new("music", "Яндекс Музыка", new(true, "Громкость", .68, false, ["Яндекс Музыка"])));
                if (frame == 26) overlay.Display(new("music", "Яндекс Музыка", new(true, "Звук выключен", .68, true, ["Яндекс Музыка"]), AudioFeedbackKind.Muted));
                if (frame == 38) overlay.Display(new("music", "Яндекс Музыка", new(true, "Звук возвращён", .38, false, ["Яндекс Музыка"]), AudioFeedbackKind.Restored));
                overlay.UpdateLayout();
                var snapshot = new RenderTargetBitmap((int)Math.Ceiling(overlay.ActualWidth), (int)Math.Ceiling(overlay.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                snapshot.Render(overlay);
                var canvas = new DrawingVisual();
                using (var drawing = canvas.RenderOpen())
                {
                    drawing.DrawRectangle(new SolidColorBrush(Color.FromRgb(50, 49, 55)), null, new(0, 0, 420, 220));
                    drawing.DrawImage(snapshot, new((420 - snapshot.Width) / 2, (220 - snapshot.Height) / 2, snapshot.Width, snapshot.Height));
                }
                var bitmap = new RenderTargetBitmap(420, 220, 96, 96, PixelFormats.Pbgra32); bitmap.Render(canvas);
                var frameMetadata = new BitmapMetadata("gif");
                frameMetadata.SetQuery("/grctlext/Delay", (ushort)6); frameMetadata.SetQuery("/grctlext/Disposal", (byte)2);
                encoder.Frames.Add(BitmapFrame.Create(bitmap, null, frameMetadata, null));
                if (++frame < 54) return;
                timer.Stop(); overlay.Close(); media.Dispose(); Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                SaveTimedGif(encoder, path);
                complete(true);
            }
            catch (Exception error)
            {
                timer.Stop(); overlay.Close(); media.Dispose(); File.WriteAllText(Path.ChangeExtension(path, ".error.txt"), error.ToString()); complete(false);
            }
        };
        timer.Start();
    }

    private static void SaveTimedGif(GifBitmapEncoder encoder, string path)
    {
        using var buffer = new MemoryStream(); encoder.Save(buffer); var bytes = buffer.ToArray();
        var cursor = 13 + ((bytes[10] & 0x80) == 0 ? 0 : 3 * (1 << ((bytes[10] & 7) + 1)));
        using var writer = new BinaryWriter(File.Create(path)); writer.Write(bytes, 0, cursor);
        // WPF's GIF encoder drops frame delays and does not expose global loop metadata.
        writer.Write(new byte[] { 0x21, 0xFF, 11 }); writer.Write("NETSCAPE2.0"u8);
        writer.Write(new byte[] { 3, 1, 0, 0, 0 });
        var hasControl = false;
        while (cursor < bytes.Length)
        {
            if (bytes[cursor] == 0x3B) { writer.Write((byte)0x3B); break; }
            if (bytes[cursor] == 0x21)
            {
                var end = SkipBlocks(bytes, cursor + 2);
                if (bytes[cursor + 1] == 0xF9) { WriteControl(writer); hasControl = true; }
                else writer.Write(bytes, cursor, end - cursor);
                cursor = end; continue;
            }
            if (bytes[cursor] != 0x2C) throw new InvalidDataException("Invalid GIF image block");
            if (!hasControl) WriteControl(writer);
            var start = cursor; var packed = bytes[cursor + 9]; cursor += 10;
            if ((packed & 0x80) != 0) cursor += 3 * (1 << ((packed & 7) + 1));
            cursor = SkipBlocks(bytes, cursor + 1); writer.Write(bytes, start, cursor - start); hasControl = false;
        }
    }

    private static void WriteControl(BinaryWriter writer) => writer.Write(new byte[] { 0x21, 0xF9, 4, 8, 6, 0, 0, 0 });
    private static int SkipBlocks(byte[] bytes, int cursor)
    {
        while (bytes[cursor] != 0) cursor += bytes[cursor] + 1;
        return cursor + 1;
    }
}
