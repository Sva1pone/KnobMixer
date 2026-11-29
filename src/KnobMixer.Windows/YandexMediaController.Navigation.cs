using KnobMixer.Core;
using global::Windows.Media.Control;
using MediaSession = global::Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace KnobMixer.Windows;

public sealed partial class YandexMediaController
{
    private sealed record SeekAnchor(MediaSession Session, DateTimeOffset TimelineUpdated, DateTimeOffset Requested,
        TimeSpan Position, bool Playing);

    private SeekAnchor? lastSeek;

    private async Task NavigateAsync(Work work)
    {
        var target = work.Target;
        var command = work.Command!.Value;
        var direction = command is MediaCommand.NavigateBackward or MediaCommand.SwitchPrevious ? -1 : 1;
        var name = target?.Name;

        void Report(string message, bool success = false, MediaTrack? before = null, MediaTrack? after = null)
            => FeedbackReady?.Invoke(new(command, before, after, message, success, ApplicationName: name));

        try
        {
            if (target is null)
            {
                Report("Выберите приложение в настройках крутилки");
                return;
            }
            if (target.IsWindowsPhotos)
            {
                if (command == MediaCommand.ToggleSelectedPlayback)
                {
                    Report("Выберите плеер для управления паузой");
                    return;
                }
                var moved = WindowsPhotosNavigation.TryMove(direction);
                Report(moved ? direction > 0 ? "Листание вперёд" : "Листание назад"
                    : "Откройте снимок в приложении «Фотографии»", moved);
                return;
            }

            manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            var selected = FindNavigationSession(target);
            if (selected is null)
            {
                Report("Запустите медиа в выбранном приложении");
                return;
            }
            var playback = selected.GetPlaybackInfo();
            if (command is MediaCommand.SwitchNext or MediaCommand.SwitchPrevious or MediaCommand.ToggleSelectedPlayback)
            {
                var feedback = await ControlSelectedPlaybackAsync(selected, command, target.Name);
                FeedbackReady?.Invoke(feedback);
                return;
            }
            var timeline = selected.GetTimelineProperties();
            var duration = timeline.EndTime - timeline.StartTime;
            if (playback?.Controls.IsPlaybackPositionEnabled != true || duration <= TimeSpan.Zero)
            {
                Report("Плеер не поддерживает перемотку через Windows");
                return;
            }

            var playing = playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            var now = DateTimeOffset.UtcNow;
            var position = CurrentPosition(timeline, playing);
            var anchor = lastSeek;
            if (anchor is not null && ReferenceEquals(anchor.Session, selected) && anchor.TimelineUpdated == timeline.LastUpdatedTime
                && anchor.Playing == playing && now - anchor.Requested < TimeSpan.FromSeconds(1))
                position = anchor.Position + (playing ? now - anchor.Requested : TimeSpan.Zero);

            var start = timeline.StartTime;
            var end = timeline.EndTime;
            if (timeline.MaxSeekTime > timeline.MinSeekTime)
            {
                if (timeline.MinSeekTime > start) start = timeline.MinSeekTime;
                if (timeline.MaxSeekTime < end) end = timeline.MaxSeekTime;
            }
            if (end <= start)
            {
                Report("Перемотка пока недоступна");
                return;
            }
            var destination = MediaNavigation.SeekPosition(position, start, end, direction);
            if (!await selected.TryChangePlaybackPositionAsync(destination.Ticks))
            {
                Report("Плеер отклонил перемотку");
                return;
            }
            lastSeek = new(selected, timeline.LastUpdatedTime, now, destination, playing);
            var track = ReferenceEquals(selected, session) ? current : null;
            track ??= new(target.Name, "", "", playing);
            var before = track with { Position = position - timeline.StartTime, Duration = duration };
            var after = before with { Position = destination - timeline.StartTime };
            Report(direction > 0 ? "Перемотка вперёд" : "Перемотка назад", true, before, after);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Report("Не удалось управлять медиа в этом приложении");
        }
    }

    private async Task<MediaFeedback> ControlSelectedPlaybackAsync(MediaSession selected, MediaCommand command, string name)
    {
        var wasPlaying = selected.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        var accepted = command switch
        {
            MediaCommand.SwitchNext => await selected.TrySkipNextAsync(),
            MediaCommand.SwitchPrevious => await selected.TrySkipPreviousAsync(),
            _ => await selected.TryTogglePlayPauseAsync() || (wasPlaying ? await selected.TryPauseAsync() : await selected.TryPlayAsync())
        };
        if (!accepted) return new(command, null, null, "Плеер не поддерживает эту команду", false, ApplicationName: name);

        lastSeek = null;
        var before = ReferenceEquals(selected, session) ? current : null;
        var message = command switch
        {
            MediaCommand.SwitchNext => "Следующий трек или видео",
            MediaCommand.SwitchPrevious => "Предыдущий трек или видео",
            _ => wasPlaying ? "Пауза" : "Продолжение"
        };
        var properties = await selected.TryGetMediaPropertiesAsync();
        var playing = selected.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        var (position, duration) = ReadTimeline(selected, playing);
        var after = new MediaTrack(properties.Title ?? "", properties.Artist ?? "", properties.AlbumTitle ?? "",
            playing, before?.Title == properties.Title ? before?.Artwork : null, position, duration);
        var changed = command != MediaCommand.ToggleSelectedPlayback && before is not null && after.HasTitle && before.Identity != after.Identity;
        return new(command, before, after, message, TrackChanged: changed, ApplicationName: name);
    }

    private MediaSession? FindNavigationSession(MediaNavigationTarget target)
    {
        var active = manager!.GetCurrentSession();
        if (active is not null && MatchesSource(target.Key, active.SourceAppUserModelId)) return active;
        var matches = manager.GetSessions().Where(s => MatchesSource(target.Key, s.SourceAppUserModelId)).ToArray();
        if (matches.Length == 1) return matches[0];
        var playing = matches.Where(s => s.GetPlaybackInfo()?.PlaybackStatus
            == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing).ToArray();
        return playing.Length == 1 ? playing[0] : null;
    }

    public static bool MatchesSource(string applicationKey, string sourceId)
    {
        if (YandexMediaIdentity.Matches(applicationKey)) return YandexMediaIdentity.Matches(sourceId);
        var executable = Path.GetFileName(sourceId);
        var name = Path.GetFileNameWithoutExtension(applicationKey);
        return executable.Equals(applicationKey, StringComparison.OrdinalIgnoreCase)
            || executable.Equals(name, StringComparison.OrdinalIgnoreCase)
            || (name.Equals("msedge", StringComparison.OrdinalIgnoreCase)
                && (executable.Equals("Microsoft.MicrosoftEdge_8wekyb3d8bbwe!MicrosoftEdge", StringComparison.OrdinalIgnoreCase)
                    || executable.Equals("MSEdge", StringComparison.OrdinalIgnoreCase)));
    }

    private static TimeSpan CurrentPosition(GlobalSystemMediaTransportControlsSessionTimelineProperties timeline, bool playing)
    {
        var elapsed = DateTimeOffset.UtcNow - timeline.LastUpdatedTime;
        return playing && timeline.EndTime > timeline.StartTime && elapsed >= TimeSpan.Zero && elapsed < TimeSpan.FromMinutes(5)
            ? timeline.Position + elapsed : timeline.Position;
    }
}
