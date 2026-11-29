using System.Windows.Media;
using System.Windows.Media.Imaging;
using KnobMixer.Controls;

namespace KnobMixer.Services;

public static class DesignAssets
{
    public static void Export(string directory, bool liveMedia)
    {
        Directory.CreateDirectory(directory);
        using var media = liveMedia ? new YandexMediaController() : null;
        if (media is not null)
            for (var attempt = 0; media.Current is not { HasTitle: true } && attempt < 50; attempt++) Thread.Sleep(60);
        var track = media?.Current ?? new("Текущий трек", "Исполнитель", "", true);
        var icons = new ApplicationIcons();
        var musicPath = FindApplication("Яндекс Музыка", "YandexMusic");
        var browserPath = FindApplication("msedge", "chrome", "browser") ?? new[]
            { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft", "Edge", "Application", "msedge.exe") }.FirstOrDefault(File.Exists);
        var chatPath = FindApplication("Discord");
        ApplicationChoice[] choices = [new("music", "Яндекс Музыка", .38, false, true, musicPath), new("chat", "Discord", .5, false, true, chatPath), new("browser", "Браузер", .65, false, true, browserPath)];
        var overlay = new OverlayWindow { MediaProvider = () => track,
            ApplicationIconProvider = _ => icons.Get(musicPath), PreviewApplicationsProvider = () => choices };
        overlay.ApplySettings(new() { ShowAlbum = false, ShowPreviousTrack = false, ShowTimeline = false, Theme = OverlayTheme.Dark });
        overlay.ExportGuide("volume", Path.Combine(directory, "volume.png"));
        overlay.ExportGuide("selection", Path.Combine(directory, "selection.png"));
        overlay.ApplySettings(new() { ShowAlbum = false, ShowPreviousTrack = false, ShowTimeline = true, Theme = OverlayTheme.Dark });
        overlay.ExportMediaGuides(directory);
        overlay.Close();
        List<(int Size, byte[] Bytes)> images = [];
        foreach (var size in new[] { 16, 24, 32, 48, 64, 128, 256 })
        {
            var mark = new KnobMark { Width = size, Height = size };
            mark.Measure(new(size, size)); mark.Arrange(new(0, 0, size, size)); mark.UpdateLayout();
            var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32); bitmap.Render(mark);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var buffer = new MemoryStream(); encoder.Save(buffer); images.Add((size, buffer.ToArray()));
            if (size == 256) File.WriteAllBytes(Path.Combine(directory, "brand.png"), buffer.ToArray());
        }
        using var writer = new BinaryWriter(File.Create(Path.Combine(directory, "KnobMixer.ico")));
        writer.Write((short)0); writer.Write((short)1); writer.Write((short)images.Count);
        var offset = 6 + images.Count * 16;
        foreach (var image in images)
        {
            writer.Write((byte)(image.Size == 256 ? 0 : image.Size)); writer.Write((byte)(image.Size == 256 ? 0 : image.Size));
            writer.Write((short)0); writer.Write((short)1); writer.Write((short)32);
            writer.Write(image.Bytes.Length); writer.Write(offset); offset += image.Bytes.Length;
        }
        foreach (var image in images) writer.Write(image.Bytes);
    }

    private static string? FindApplication(params string[] names)
    {
        foreach (var name in names)
            foreach (var process in System.Diagnostics.Process.GetProcessesByName(name))
                using (process)
                    try { if (process.MainModule?.FileName is { } path) return path; }
                    catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        return null;
    }
}
