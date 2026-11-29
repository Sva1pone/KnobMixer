using KnobMixer.Core;
using global::Windows.Storage.Streams;
using MediaSession = global::Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace KnobMixer.Windows;

public sealed partial class YandexMediaController
{
    private sealed record VisibleDetails(MediaSession Session, MediaTrack Track, DateTimeOffset Until);
    private sealed record ArtworkResult(MediaTrack Track, byte[]? Bytes);
    private readonly Dictionary<(string Source, string Track), byte[]> artworkCache = new();
    private readonly Dictionary<(string Source, string Track), DateTimeOffset> artworkRetry = new();
    private readonly HashSet<(string Source, string Track)> loadingArtwork = new();
    private VisibleDetails? visibleDetails;
    public event Action<MediaTrack>? TrackDetailsReady;

    private void WatchTrackDetails(MediaSession selected, MediaTrack track)
    {
        visibleDetails = track is { HasTitle: true, MetadataPending: false } && (track.Artwork is null || track.Album.Length == 0)
            ? new(selected, track, DateTimeOffset.UtcNow.AddSeconds(8)) : null;
        UpdatePoll();
    }

    private void UpdatePoll()
    {
        if (cancellation.IsCancellationRequested) return;
        var interval = pendingSwitch is not null ? SwitchPollInterval
            : visibleDetails is not null ? TimeSpan.FromMilliseconds(350) : PollInterval;
        poll.Change(interval, interval);
    }

    private async Task RefreshVisibleDetailsAsync()
    {
        if (visibleDetails is not { } visible) return;
        MediaTrack? latest = null;
        if (DateTimeOffset.UtcNow < visible.Until)
        {
            try
            {
                latest = ReferenceEquals(visible.Session, session) ? current
                    : await ReadTrackAsync(visible.Session, visible.Track, readArtwork: true);
            }
            catch (Exception error) when (error is System.Runtime.InteropServices.COMException or InvalidOperationException) { return; }
        }
        if (latest is null || latest.HasTitle && !latest.MetadataPending && !MediaMetadata.MatchesDetails(visible.Track, latest))
        {
            visibleDetails = null;
            UpdatePoll();
            return;
        }
        if (!latest.MetadataPending) PublishDetails(visible, latest);
    }

    private void PublishDetails(VisibleDetails visible, MediaTrack latest)
    {
        if (latest.Artwork is not null && latest.Album.Length > 0)
        {
            visibleDetails = null;
            UpdatePoll();
        }
        else visibleDetails = visible with { Track = latest };
        if (visible.Track.Artwork != latest.Artwork || visible.Track.Album != latest.Album || visible.Track.Artist != latest.Artist)
            TrackDetailsReady?.Invoke(latest);
    }

    private MediaTrack RequestArtwork(string source, MediaTrack track, IRandomAccessStreamReference? thumbnail)
    {
        var key = (source, track.Identity);
        if (artworkCache.TryGetValue(key, out var cached)) return track with { Artwork = cached };
        if (thumbnail is null || loadingArtwork.Count >= 2 || loadingArtwork.Contains(key)
            || artworkRetry.TryGetValue(key, out var retryAt) && DateTimeOffset.UtcNow < retryAt)
            return track;
        loadingArtwork.Add(key);
        _ = Task.Run(async () =>
        {
            byte[]? bytes = null;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(3));
            try { bytes = await ReadArtworkAsync(thumbnail, timeout.Token); }
            catch (OperationCanceledException) { }
            queue.Writer.TryWrite(new(null, Artwork: new(track, bytes)));
        });
        return track;
    }

    private void ApplyArtworkResult(ArtworkResult result)
    {
        var key = (result.Track.SourceId ?? "", result.Track.Identity);
        loadingArtwork.Remove(key);
        if (result.Bytes is not { } bytes)
        {
            if (artworkRetry.Count >= 16) artworkRetry.Remove(artworkRetry.Keys.First());
            artworkRetry[key] = DateTimeOffset.UtcNow.AddMilliseconds(850);
            return;
        }
        artworkRetry.Remove(key);
        if (artworkCache.Count >= 16) artworkCache.Remove(artworkCache.Keys.First());
        artworkCache[key] = bytes;
        if (current is { Artwork: null } latest && MediaMetadata.MatchesDetails(latest, result.Track))
            current = latest with { Artwork = bytes };
        if (visibleDetails is { Track.Artwork: null } visible && MediaMetadata.MatchesDetails(visible.Track, result.Track))
            PublishDetails(visible, visible.Track with { Artwork = bytes });
    }

    private static async Task<byte[]?> ReadArtworkAsync(IRandomAccessStreamReference reference, CancellationToken token)
    {
        try
        {
            using var stream = await reference.OpenReadAsync().AsTask(token);
            if (stream.Size is 0 or > 2_097_152) return null;
            using var reader = new DataReader(stream);
            var size = (uint)stream.Size;
            if (await reader.LoadAsync(size).AsTask(token) != size) return null;
            var bytes = new byte[(int)size];
            reader.ReadBytes(bytes);
            return bytes;
        }
        catch (Exception error) when (error is not OperationCanceledException) { return null; }
    }
}
