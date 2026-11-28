using System.Threading.Channels;
using KnobMixer.Core;
using global::Windows.Media.Control;
using global::Windows.Storage.Streams;

namespace KnobMixer.Windows;

public sealed record MediaSessionInfo(string SourceId, string Title, string Artist, bool Playing, bool YandexMusic);

public sealed class YandexMediaController : IMediaController, IDisposable
{
    private sealed record Work(MediaCommand? Command);
    private readonly Channel<Work> queue = Channel.CreateUnbounded<Work>(new() { SingleReader = true });
    private readonly CancellationTokenSource cancellation = new();
    private readonly Timer poll;
    private readonly Task worker;
    private GlobalSystemMediaTransportControlsSessionManager? manager;
    private GlobalSystemMediaTransportControlsSession? session;
    private volatile MediaTrack? current;
    private int probePending;
    private bool initialized;
    public MediaTrack? Current => current;
    public Task Completion => worker;
    public event Action<MediaFeedback>? FeedbackReady;

    public YandexMediaController()
    {
        worker = Task.Run(RunAsync);
        poll = new(_ => Probe(), null, TimeSpan.Zero, TimeSpan.FromSeconds(1));
    }

    public void Request(MediaCommand command) => queue.Writer.TryWrite(new(command));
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
                if (work.Command is null) Interlocked.Exchange(ref probePending, 0);
                try
                {
                    manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                    var before = current;
                    await RefreshAsync();
                    if (work.Command is { } command) await ExecuteAsync(command);
                    else if (initialized && before is not null && current is { } after)
                    {
                        var changed = before.Identity != after.Identity;
                        if (changed || before.Playing != after.Playing)
                            FeedbackReady?.Invoke(new(null, before, after, changed ? "Сейчас играет" : after.Playing ? "Воспроизведение" : "Пауза", TrackChanged: changed));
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
        var track = new MediaTrack(string.IsNullOrWhiteSpace(properties.Title) ? "Трек без названия" : properties.Title,
            properties.Artist ?? "", properties.AlbumTitle ?? "", playing);
        var artwork = current?.Identity == track.Identity ? current.Artwork : await ReadArtworkAsync(properties.Thumbnail);
        current = track with { Artwork = artwork };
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
        for (var attempt = 0; accepted && attempt < 15; attempt++)
        {
            await Task.Delay(80, cancellation.Token);
            await RefreshAsync();
            if (current is null || before is null) break;
            if (command is MediaCommand.Next or MediaCommand.Previous ? current.Identity != before.Identity : current.Playing != before.Playing) break;
        }
        var message = !accepted ? "Яндекс Музыка не выполнила команду" : command switch
        {
            MediaCommand.Next => "Следующий трек",
            MediaCommand.Previous => "Предыдущий трек",
            _ => current?.Playing == true ? "Воспроизведение" : "Пауза"
        };
        FeedbackReady?.Invoke(new(command, before, current, message, accepted,
            before is not null && current is not null && before.Identity != current.Identity));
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
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { return null; }
    }

    public static async Task<IReadOnlyList<MediaSessionInfo>> InspectAsync()
    {
        var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        List<MediaSessionInfo> result = [];
        foreach (var session in manager.GetSessions())
        {
            var properties = await session.TryGetMediaPropertiesAsync();
            result.Add(new(session.SourceAppUserModelId, properties.Title, properties.Artist,
                session.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                YandexMediaIdentity.Matches(session.SourceAppUserModelId)));
        }
        return result;
    }

    public void Dispose()
    {
        poll.Dispose(); cancellation.Cancel(); queue.Writer.TryComplete();
    }
}
