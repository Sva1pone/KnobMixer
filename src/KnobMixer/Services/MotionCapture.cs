using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace KnobMixer.Services;

public static class MotionCapture
{
    public static void Record(string path, Action<bool> complete, bool trackSwitch = false)
    {
        var media = trackSwitch ? null : new YandexMediaController();
        var overlay = new OverlayWindow { MediaProvider = () => media?.Current ?? new("Текущий трек", "Исполнитель", "", true) };
        overlay.ApplySettings(new() { Theme = OverlayTheme.Dark });
        var previous = new MediaTrack("Тихий город", "Исполнитель", "Огни города", true, trackSwitch ? DemoArtwork(false) : null,
            Position: TimeSpan.FromSeconds(85), Duration: TimeSpan.FromSeconds(214));
        var next = previous with { Title = "Ночной поезд", Album = "После полуночи",
            Artwork = trackSwitch ? DemoArtwork(true) : null, Position = TimeSpan.FromSeconds(12) };
        if (trackSwitch) overlay.DisplayMedia(new(null, null, previous, "Сейчас играет"));
        else overlay.Display(new("music", "Яндекс Музыка", new(true, "Громкость", .2, false, ["Яндекс Музыка"])));
        var encoder = new GifBitmapEncoder();
        var frame = 0;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
        timer.Tick += (_, _) =>
        {
            try
            {
                if (trackSwitch)
                {
                    if (frame == 10) overlay.DisplayMedia(new(MediaCommand.SwitchNext, previous, next, "Следующий трек", TrackChanged: true));
                    if (frame == 32) overlay.DisplayMedia(new(MediaCommand.SwitchPrevious, next, previous, "Предыдущий трек", TrackChanged: true));
                }
                else
                {
                    if (frame == 10) overlay.Display(new("music", "Яндекс Музыка", new(true, "Громкость", .68, false, ["Яндекс Музыка"])));
                    if (frame == 26) overlay.Display(new("music", "Яндекс Музыка", new(true, "Звук выключен", .68, true, ["Яндекс Музыка"]), AudioFeedbackKind.Muted));
                    if (frame == 38) overlay.Display(new("music", "Яндекс Музыка", new(true, "Звук возвращён", .38, false, ["Яндекс Музыка"]), AudioFeedbackKind.Restored));
                }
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
                timer.Stop(); overlay.Close(); media?.Dispose(); Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                SaveTimedGif(encoder, path);
                complete(true);
            }
            catch (Exception error)
            {
                timer.Stop(); overlay.Close(); media?.Dispose(); File.WriteAllText(Path.ChangeExtension(path, ".error.txt"), error.ToString()); complete(false);
            }
        };
        timer.Start();
    }

    private static byte[] DemoArtwork(bool night)
    {
        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
        {
            var sky = new LinearGradientBrush(night ? Color.FromRgb(27, 32, 78) : Color.FromRgb(103, 39, 66),
                night ? Color.FromRgb(80, 93, 143) : Color.FromRgb(227, 102, 91), 75);
            drawing.DrawRectangle(sky, null, new Rect(0, 0, 112, 112));
            var moon = new SolidColorBrush(night ? Color.FromRgb(177, 231, 223) : Color.FromRgb(255, 195, 135));
            drawing.DrawEllipse(moon, null, new Point(71, 44), 21, 21);
            drawing.DrawGeometry(new SolidColorBrush(Color.FromRgb(27, 29, 53)), null,
                Geometry.Parse(night ? "M0,83 L29,62 56,82 88,67 112,79 112,112 0,112 Z"
                    : "M0,74 L18,81 47,66 70,86 102,73 112,75 112,112 0,112 Z"));
        }
        var image = new RenderTargetBitmap(112, 112, 96, 96, PixelFormats.Pbgra32);
        image.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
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
