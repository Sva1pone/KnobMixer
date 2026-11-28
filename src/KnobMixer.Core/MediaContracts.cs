namespace KnobMixer.Core;

public enum MediaCommand { Next, Previous, TogglePlayback, Pause }
public sealed record MediaTrack(string Title, string Artist, string Album, bool Playing, byte[]? Artwork = null)
{
    public string Identity => Title + "\0" + Artist + "\0" + Album;
}
public sealed record MediaFeedback(MediaCommand? Command, MediaTrack? Previous, MediaTrack? Current, string Message,
    bool Success = true, bool TrackChanged = false);
public interface IMediaController { void Request(MediaCommand command); }

public static class YandexMediaIdentity
{
    public static bool Matches(string sourceId)
    {
        if (string.IsNullOrWhiteSpace(sourceId)) return false;
        var value = sourceId.Replace('\\', '/');
        var executable = value.Split('/')[^1];
        return executable.Equals("YandexMusic.exe", StringComparison.OrdinalIgnoreCase)
            || executable.Equals("Яндекс Музыка.exe", StringComparison.OrdinalIgnoreCase)
            || value.Equals("YandexMusic", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("YandexMusic_", StringComparison.OrdinalIgnoreCase)
            || value.Equals("ru.yandex.desktop.music", StringComparison.OrdinalIgnoreCase)
            || value.Equals("Yandex.Music", StringComparison.OrdinalIgnoreCase);
    }
}
