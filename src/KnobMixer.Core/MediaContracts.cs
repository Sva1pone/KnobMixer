namespace KnobMixer.Core;

public enum MediaCommand
{
    Next, Previous, TogglePlayback, Pause, NavigateForward, NavigateBackward,
    SwitchNext, SwitchPrevious, ToggleSelectedPlayback
}
public enum MediaFeedbackOrigin { Manual, Automatic }
public sealed record MediaTrack(string Title, string Artist, string Album, bool Playing, byte[]? Artwork = null,
    TimeSpan Position = default, TimeSpan Duration = default, bool MetadataPending = false, string? SourceId = null)
{
    public string Identity => Title + "\0" + Artist + "\0" + Album;
    public bool HasTitle => !string.IsNullOrWhiteSpace(Title);
}

public static class MediaMetadata
{
    public static bool ConfirmsChange(MediaTrack? previous, MediaTrack? incoming)
        => incoming is { HasTitle: true, MetadataPending: false }
            && (previous?.HasTitle != true || !string.Equals(incoming.Title, previous.Title, StringComparison.Ordinal)
                || DifferentMetadata(previous.Artist, incoming.Artist) || DifferentMetadata(previous.Album, incoming.Album));

    public static bool MatchesDetails(MediaTrack baseline, MediaTrack details)
        => string.Equals(baseline.SourceId, details.SourceId, StringComparison.OrdinalIgnoreCase)
            && details is { HasTitle: true, MetadataPending: false }
            && string.Equals(baseline.Title, details.Title, StringComparison.Ordinal)
            && !DifferentMetadata(baseline.Artist, details.Artist) && !DifferentMetadata(baseline.Album, details.Album);

    private static bool DifferentMetadata(string previous, string incoming)
        => !string.IsNullOrWhiteSpace(previous) && !string.IsNullOrWhiteSpace(incoming)
            && !string.Equals(previous, incoming, StringComparison.Ordinal);

    public static MediaTrack Merge(MediaTrack? previous, MediaTrack incoming)
    {
        if (!incoming.HasTitle)
            return previous is null ? incoming with { MetadataPending = true }
                : previous with { Playing = incoming.Playing, Position = incoming.Position, Duration = incoming.Duration, MetadataPending = true };
        if (previous is null || ConfirmsChange(previous, incoming)) return incoming;
        return incoming with
        {
            Artist = string.IsNullOrWhiteSpace(incoming.Artist) ? previous.Artist : incoming.Artist,
            Album = string.IsNullOrWhiteSpace(incoming.Album) ? previous.Album : incoming.Album,
            Artwork = incoming.Artwork ?? previous.Artwork
        };
    }
}
public sealed record MediaFeedback(MediaCommand? Command, MediaTrack? Previous, MediaTrack? Current, string Message,
    bool Success = true, bool TrackChanged = false, MediaFeedbackOrigin Origin = MediaFeedbackOrigin.Manual,
    string? ApplicationName = null)
{
    public bool IsNavigation => Command is MediaCommand.NavigateForward or MediaCommand.NavigateBackward;
    public bool IsTrackSwitch => Command is MediaCommand.Next or MediaCommand.Previous or MediaCommand.SwitchNext or MediaCommand.SwitchPrevious;
    public bool IsTargeted => IsNavigation || Command is MediaCommand.SwitchNext or MediaCommand.SwitchPrevious or MediaCommand.ToggleSelectedPlayback;
    public int Direction => Command is MediaCommand.Previous or MediaCommand.NavigateBackward or MediaCommand.SwitchPrevious ? -1 : 1;
}

public static class OverlayEventPolicy
{
    public static bool ShouldDisplayMedia(bool showOverlay, OverlaySettings settings, MediaFeedback feedback)
        => showOverlay && (settings.ShowAutomaticTrackChanges || feedback.Origin != MediaFeedbackOrigin.Automatic || !feedback.TrackChanged);
}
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
