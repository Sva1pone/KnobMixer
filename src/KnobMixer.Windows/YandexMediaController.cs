using System.Threading.Channels;
using KnobMixer.Core;
using global::Windows.Media.Control;
using global::Windows.Storage.Streams;

namespace KnobMixer.Windows;

public sealed record MediaSessionInfo(string SourceId, string Title, string Artist, bool Playing, bool YandexMusic,
    string Album = "", double PositionSeconds = 0, double DurationSeconds = 0);

public sealed partial class YandexMediaController : IMediaController, IDisposable
{
    private sealed record Work(MediaCommand? Command, MediaNavigationTarget? Target = null, long QueuedAt = 0);
    private readonly Channel<Work> queue = Channel.CreateUnbounded<Work>(new() { SingleReader = true });
    private readonly CancellationTokenSource cancellation = new();
    private readonly Timer poll;
    private readonly Task worker;
    private GlobalSystemMediaTransportControlsSessionManager? manager;
    private GlobalSystemMediaTransportControlsSession? session;
    private volatile MediaTrack? current;
    private int probePending;
    private bool initialized;
    private MediaCommand? pendingTrackCommand;
    private MediaTrack? pendingPrevious;
    private DateTime pendingUntil;
    public MediaTrack? Current => current;
    public Task Completion => worker;
    public event Action<MediaFeedback>? FeedbackReady;

    public YandexMediaController()
    {
        worker = Task.Run(RunAsync);
        poll = new(_ => Probe(), null, TimeSpan.Zero, TimeSpan.FromSeconds(1));
    }

    public void Request(MediaCommand command) => queue.Writer.TryWrite(new(command));
    public void Request(MediaCommand command, MediaNavigationTarget? target)
        => queue.Writer.TryWrite(new(command, target, System.Diagnostics.Stopwatch.GetTimestamp()));
    private void Probe()
    {
        if (Interlocked.CompareExchange(ref probePending, 1, 0) == 0) queue.Writer.TryWrite(new(null));
    }

    private async Task RunAsync()
    {
        try
        {
            await foreach (var work in queue.Reader.ReadAllAsync(cancellation.Token))
            {
                if (work.QueuedAt != 0)
                {
                    if (System.Diagnostics.Stopwatch.GetElapsedTime(work.QueuedAt) < TimeSpan.FromSeconds(2))
                        await NavigateAsync(work);
                    continue;
                }
                if (work.Command is null) Interlocked.Exchange(ref probePending, 0);
                try
                {
                    manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                    var before = current;
                    await RefreshAsync();
                    if (work.Command is { } command) await ExecuteAsync(command);
                    else if (initialized && before is not null && current is { } after)
                    {
                        var changed = after.HasTitle && !after.MetadataPending && before.Identity != after.Identity;
                        if (changed || before.Playing != after.Playing)
                        {
                            var pending = changed && DateTime.UtcNow < pendingUntil ? pendingTrackCommand : null;
                            FeedbackReady?.Invoke(new(pending, pending is null ? before : pendingPrevious, after,
                                changed ? pending == MediaCommand.Next ? "Следующий трек" : pending == MediaCommand.Previous ? "Предыдущий трек" : "Сейчас играет"
                                    : after.Playing ? "Воспроизведение" : "Пауза", TrackChanged: changed,
                                Origin: pending is null ? MediaFeedbackOrigin.Automatic : MediaFeedbackOrigin.Manual));
                            if (changed) { pendingTrackCommand = null; pendingPrevious = null; }
                        }
                    }
                    initialized = true;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    if (work.Command is not null) FeedbackReady?.Invoke(new(work.Command, current, current,
                        "Яндекс Музыка недоступна. Откройте приложение и включите трек.", false));
                }
            }
        }
        catch (OperationCanceledException) { }
        finally { Attach(null); }
    }

    private async Task RefreshAsync()
    {
        var targets = manager!.GetSessions().Where(s => YandexMediaIdentity.Matches(s.SourceAppUserModelId)).ToArray();
        var selected = targets.FirstOrDefault(s => s.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
            ?? targets.FirstOrDefault();
        Attach(selected);
        if (selected is null) { current = null; return; }
        var properties = await selected.TryGetMediaPropertiesAsync();
        var playing = selected.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        var (position, duration) = ReadTimeline(selected, playing);
        var track = MediaMetadata.Merge(current, new MediaTrack(properties.Title ?? "",
            properties.Artist ?? "", properties.AlbumTitle ?? "", playing, Position: position, Duration: duration));
        var artwork = current?.Identity == track.Identity ? current.Artwork : await ReadArtworkAsync(properties.Thumbnail);
        current = track with { Artwork = artwork };
    }

    private static (TimeSpan Position, TimeSpan Duration) ReadTimeline(GlobalSystemMediaTransportControlsSession selected, bool playing)
    {
        try
        {
            var timeline = selected.GetTimelineProperties();
            var duration = timeline.EndTime - timeline.StartTime;
            var position = CurrentPosition(timeline, playing) - timeline.StartTime;
            return (TimeSpan.FromSeconds(Math.Clamp(position.TotalSeconds, 0, Math.Max(0, duration.TotalSeconds))), duration);
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException or ArgumentException)
        { return (TimeSpan.Zero, TimeSpan.Zero); }
    }

    private void Attach(GlobalSystemMediaTransportControlsSession? next)
    {
        if (ReferenceEquals(next, session)) return;
        if (session is not null)
        {
            session.MediaPropertiesChanged -= MediaChanged;
            session.PlaybackInfoChanged -= PlaybackChanged;
        }
        session = next;
        if (session is not null)
        {
            session.MediaPropertiesChanged += MediaChanged;
            session.PlaybackInfoChanged += PlaybackChanged;
        }
    }

    private void MediaChanged(GlobalSystemMediaTransportControlsSession sender, MediaPropertiesChangedEventArgs args) => Probe();
    private void PlaybackChanged(GlobalSystemMediaTransportControlsSession sender, PlaybackInfoChangedEventArgs args) => Probe();

    private async Task ExecuteAsync(MediaCommand command)
    {
        if (session is null)
        {
            FeedbackReady?.Invoke(new(command, null, null, "Откройте Яндекс Музыку и включите трек.", false));
            return;
        }
        var before = current;
        var accepted = command switch
        {
            MediaCommand.Next => await session.TrySkipNextAsync(),
            MediaCommand.Previous => await session.TrySkipPreviousAsync(),
            MediaCommand.TogglePlayback => await session.TryTogglePlayPauseAsync(),
            MediaCommand.Pause => await session.TryPauseAsync(),
            _ => false
        };
        if (accepted && command is MediaCommand.Next or MediaCommand.Previous)
        {
            pendingTrackCommand = command; pendingPrevious = before; pendingUntil = DateTime.UtcNow.AddSeconds(12);
        }
        for (var attempt = 0; accepted && attempt < 15; attempt++)
        {
            await Task.Delay(80, cancellation.Token);
            await RefreshAsync();
            if (current is null || before is null) break;
            if (command is MediaCommand.Next or MediaCommand.Previous
                ? current.HasTitle && !current.MetadataPending && current.Identity != before.Identity : current.Playing != before.Playing) break;
        }
        var message = !accepted ? "Яндекс Музыка не выполнила команду" : command switch
        {
            MediaCommand.Next => current?.Identity == before?.Identity || current?.MetadataPending == true ? "Переключение трека…" : "Следующий трек",
            MediaCommand.Previous => current?.Identity == before?.Identity || current?.MetadataPending == true ? "Переключение трека…" : "Предыдущий трек",
            _ => current?.Playing == true ? "Воспроизведение" : "Пауза"
        };
        var changed = before is not null && current is { HasTitle: true, MetadataPending: false } && before.Identity != current.Identity;
        FeedbackReady?.Invoke(new(command, before, current, message, accepted, changed));
        if (changed) { pendingTrackCommand = null; pendingPrevious = null; }
    }

    private static async Task<byte[]?> ReadArtworkAsync(IRandomAccessStreamReference? reference)
    {
        if (reference is null) return null;
        try
        {
            using var stream = await reference.OpenReadAsync();
            if (stream.Size is 0 or > 2_097_152) return null;
            using var reader = new DataReader(stream);
            await reader.LoadAsync((uint)stream.Size);
            var bytes = new byte[(int)stream.Size]; reader.ReadBytes(bytes); return bytes;
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { return null; }
    }

    public static async Task<IReadOnlyList<MediaSessionInfo>> InspectAsync()
    {
        var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        List<MediaSessionInfo> result = [];
        foreach (var session in manager.GetSessions())
        {
            var properties = await session.TryGetMediaPropertiesAsync();
            var playing = session.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            var (position, duration) = ReadTimeline(session, playing);
            result.Add(new(session.SourceAppUserModelId, properties.Title, properties.Artist,
                playing, YandexMediaIdentity.Matches(session.SourceAppUserModelId), properties.AlbumTitle, position.TotalSeconds, duration.TotalSeconds));
        }
        return result;
    }

    public void Dispose()
    {
        poll.Dispose(); cancellation.Cancel(); queue.Writer.TryComplete();
    }
}
