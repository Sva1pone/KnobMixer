using System.Threading.Channels;
using KnobMixer.Core;
using global::Windows.Media.Control;

namespace KnobMixer.Windows;

public sealed record MediaSessionInfo(string SourceId, string Title, string Artist, bool Playing, bool YandexMusic,
    string Album = "", double PositionSeconds = 0, double DurationSeconds = 0);

public sealed partial class YandexMediaController : IMediaController, IDisposable
{
    private sealed record Work(MediaCommand? Command, MediaNavigationTarget? Target = null, long QueuedAt = 0,
        ArtworkResult? Artwork = null);
    private sealed record PendingSwitch(GlobalSystemMediaTransportControlsSession Session, MediaCommand Command,
        MediaTrack Before, string? ApplicationName, DateTimeOffset Expires);
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan SwitchPollInterval = TimeSpan.FromMilliseconds(125);
    private static readonly TimeSpan SwitchTimeout = TimeSpan.FromSeconds(6);
    private readonly Channel<Work> queue = Channel.CreateUnbounded<Work>(new() { SingleReader = true });
    private readonly CancellationTokenSource cancellation = new();
    private readonly Timer poll;
    private readonly Task worker;
    private GlobalSystemMediaTransportControlsSessionManager? manager;
    private GlobalSystemMediaTransportControlsSession? session;
    private volatile MediaTrack? current;
    private int probePending;
    private bool initialized;
    private PendingSwitch? pendingSwitch;
    public MediaTrack? Current => current;
    public Task Completion => worker;
    public event Action<MediaFeedback>? FeedbackReady;

    public YandexMediaController()
    {
        poll = new(_ => Probe(), null, TimeSpan.Zero, PollInterval);
        worker = Task.Run(RunAsync);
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
                if (work.Command is null && work.Artwork is null) Interlocked.Exchange(ref probePending, 0);
                try
                {
                    if (work.Artwork is { } artwork)
                    {
                        ApplyArtworkResult(artwork);
                        continue;
                    }
                    manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                    var before = current;
                    await RefreshAsync();
                    if (work.Command is { } command) await ExecuteAsync(command);
                    else
                    {
                        var switchHandled = await ResolvePendingSwitchAsync();
                        await RefreshVisibleDetailsAsync();
                        if (!switchHandled && initialized && before is not null && current is { } after)
                        {
                            var changed = MediaMetadata.ConfirmsChange(before, after);
                            if (changed || before.Playing != after.Playing)
                            {
                                WatchTrackDetails(session!, after);
                                FeedbackReady?.Invoke(new(null, before, after, changed ? "Сейчас играет"
                                    : after.Playing ? "Воспроизведение" : "Пауза", TrackChanged: changed, Origin: MediaFeedbackOrigin.Automatic));
                            }
                        }
                    }
                    initialized = true;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    if (work.Command is not null) FeedbackReady?.Invoke(new(work.Command, null, null,
                        "Яндекс Музыка недоступна. Откройте приложение и включите трек.", false));
                    else if (pendingSwitch is { } pending && DateTimeOffset.UtcNow >= pending.Expires)
                        CompleteSwitch(pending, null);
                    else if (visibleDetails is { } visible && DateTimeOffset.UtcNow >= visible.Until)
                    {
                        visibleDetails = null;
                        UpdatePoll();
                    }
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
        current = await ReadTrackAsync(selected, current, readArtwork: true);
    }

    private async Task<MediaTrack> ReadTrackAsync(GlobalSystemMediaTransportControlsSession selected,
        MediaTrack? previous = null, bool readArtwork = false)
    {
        var properties = await selected.TryGetMediaPropertiesAsync();
        var playing = selected.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        var (position, duration) = ReadTimeline(selected, playing);
        var track = MediaMetadata.Merge(previous, new MediaTrack(properties.Title ?? "",
            properties.Artist ?? "", properties.AlbumTitle ?? "", playing, Position: position, Duration: duration, SourceId: selected.SourceAppUserModelId));
        return readArtwork && track is { HasTitle: true, MetadataPending: false } && track.Artwork is null
            ? RequestArtwork(selected.SourceAppUserModelId, track, properties.Thumbnail) : track;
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
        current = null;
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
        if (command is MediaCommand.Next or MediaCommand.Previous)
        {
            await SwitchTrackAsync(session, command, before ?? await ReadTrackAsync(session), null);
            return;
        }
        var accepted = command switch
        {
            MediaCommand.TogglePlayback => await session.TryTogglePlayPauseAsync(),
            MediaCommand.Pause => await session.TryPauseAsync(),
            _ => false
        };
        for (var attempt = 0; accepted && attempt < 15; attempt++)
        {
            await Task.Delay(80, cancellation.Token);
            await RefreshAsync();
            if (current is null || before is null || current.Playing != before.Playing) break;
        }
        var message = !accepted ? "Яндекс Музыка не выполнила команду" : current?.Playing == true ? "Воспроизведение" : "Пауза";
        if (accepted && current is { } track && session is { } selected) WatchTrackDetails(selected, track);
        FeedbackReady?.Invoke(new(command, before, current, message, accepted));
    }

    private async Task SwitchTrackAsync(GlobalSystemMediaTransportControlsSession selected, MediaCommand command,
        MediaTrack before, string? applicationName)
    {
        var backwards = command is MediaCommand.Previous or MediaCommand.SwitchPrevious;
        var accepted = backwards ? await selected.TrySkipPreviousAsync() : await selected.TrySkipNextAsync();
        if (!accepted)
        {
            if (pendingSwitch is null)
                FeedbackReady?.Invoke(new(command, null, null, "Плеер не поддерживает переключение", false, ApplicationName: applicationName));
            return;
        }
        pendingSwitch = new(selected, command, before, applicationName, DateTimeOffset.UtcNow + SwitchTimeout);
        visibleDetails = null;
        UpdatePoll();
        Probe();
    }

    private async Task<bool> ResolvePendingSwitchAsync()
    {
        if (pendingSwitch is not { } pending) return false;
        var sameSession = ReferenceEquals(pending.Session, session);
        MediaTrack? track;
        try { track = sameSession ? current : await ReadTrackAsync(pending.Session, pending.Before, readArtwork: true); }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException) { track = null; }
        var changed = MediaMetadata.ConfirmsChange(pending.Before, track);
        if (!changed && DateTimeOffset.UtcNow < pending.Expires) return sameSession;
        CompleteSwitch(pending, changed ? track : null);
        return true;
    }

    private void CompleteSwitch(PendingSwitch pending, MediaTrack? track)
    {
        pendingSwitch = null;
        if (track is not null) WatchTrackDetails(pending.Session, track);
        else UpdatePoll();
        var message = track is null ? "Плеер не передал название нового трека"
            : pending.Command is MediaCommand.Previous or MediaCommand.SwitchPrevious ? "Предыдущий трек" : "Следующий трек";
        FeedbackReady?.Invoke(new(pending.Command, pending.Before, track, message,
            Success: track is not null, TrackChanged: track is not null, ApplicationName: pending.ApplicationName));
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
        cancellation.Cancel(); poll.Dispose(); queue.Writer.TryComplete();
    }
}
