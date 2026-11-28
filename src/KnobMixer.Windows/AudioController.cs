using System.Collections.Concurrent;
using KnobMixer.Core;

namespace KnobMixer.Windows;

public sealed record ControllerState(IReadOnlyList<SessionInfo> Sessions, string Status, IReadOnlyList<string> MutedTargets,
    IReadOnlyList<string> DuckTargets, int SelectedSessionCount, VolumeTargetMode TargetMode = VolumeTargetMode.Group,
    string? FocusedApplicationKey = null, string? FocusedApplicationName = null);
public enum AudioFeedbackKind { Volume, Muted, Restored, Ducked }
public sealed record Feedback(string GroupId, string Label, OperationResult Result, AudioFeedbackKind Kind = AudioFeedbackKind.Volume);

public sealed class AudioController : IDisposable
{
    private readonly BlockingCollection<Action> commands = new(1024);
    private readonly Thread thread;
    private readonly CoreAudioBackend backend = new();
    private readonly VolumeEngine engine = new();
    private readonly Dictionary<string, EffectRequest> effects = [];
    private MixerSettings settings;
    private string status = "Готово к настройке";
    private volatile bool disposed;
    private IReadOnlyList<ApplicationChoice> lastChoices = [];

    public event Action<ControllerState>? StateChanged;
    public event Action<Feedback>? FeedbackReady;
    public event Action<ApplicationSelection>? SelectionReady;

    public AudioController(MixerSettings settings)
    {
        this.settings = settings.Normalize();
        thread = new(Run) { IsBackground = true, Name = "KnobMixer.Audio" };
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
    }

    public void UpdateSettings(MixerSettings value) => Post(() =>
    {
        settings = value.Normalize();
        if (!settings.Enabled) effects.Clear();
        foreach (var entry in effects.ToArray())
        {
            if (settings.Groups.FirstOrDefault(g => g.Id == entry.Value.Group.Id) is { } updated)
                effects[entry.Key] = entry.Value with { Group = updated };
        }
        Refresh();
    });

    public void ChangeVolume(int direction) => Post(() => WithSessions(sessions =>
    {
        if (!settings.Enabled) return;
        var group = settings.ActiveVolumeTarget;
        var result = engine.ChangeVolume(sessions, group, direction);
        status = result.Message;
        FeedbackReady?.Invoke(new(group.Id, group.Name, result));
    }));

    public void ToggleMute(string? groupId = null) => Post(() =>
    {
        var group = FindGroup(groupId);
        ToggleEffect("mute:" + group.Id, group);
    });

    public void ToggleApplicationMute(string key, string name) => Post(() =>
        ToggleEffect("app-mute:" + key, new() { Id = "app:" + key, Name = name, Applications = [key] }));

    private void ToggleEffect(string token, VolumeGroup group)
    {
        if (!settings.Enabled) return;
        if (!effects.Remove(token)) effects[token] = new(token, group, Mute: true);
        WithSessions(sessions =>
        {
            engine.SetEffects(sessions, effects.Values.ToArray());
            var result = VolumeEngine.Describe(sessions.Where(s => group.Includes(s.ApplicationKey)).ToArray(), group.Name);
            status = result.Message;
            FeedbackReady?.Invoke(new(group.Id, group.Name, result, result.Muted ? AudioFeedbackKind.Muted : AudioFeedbackKind.Restored));
        });
    }

    public void BeginDuck(string token, string? groupId = null, string? applicationKey = null, string? applicationName = null,
        int percent = 20) => Post(() =>
    {
        if (!settings.Enabled) return;
        var group = applicationKey is null ? FindGroup(groupId)
            : new() { Id = "app:" + applicationKey, Name = applicationName ?? applicationKey, Applications = [applicationKey], DuckPercent = percent };
        effects["duck:" + token] = new("duck:" + token, group, Multiplier: group.DuckPercent / 100.0);
        WithSessions(sessions =>
        {
            engine.SetEffects(sessions, effects.Values.ToArray());
            var result = VolumeEngine.Describe(sessions.Where(s => group.Includes(s.ApplicationKey)).ToArray(), group.Name);
            status = "Приглушение: " + group.Name;
            FeedbackReady?.Invoke(new(group.Id, group.Name, result with { Message = status }, AudioFeedbackKind.Ducked));
        });
    });

    public void EndDuck(string token) => Post(() =>
    {
        if (!effects.Remove("duck:" + token, out var previous)) return;
        WithSessions(sessions =>
        {
            var group = previous.Group;
            var result = VolumeEngine.Describe(sessions.Where(s => group.Includes(s.ApplicationKey)).ToArray(), group.Name);
            status = result.Message;
            FeedbackReady?.Invoke(new(group.Id, group.Name, result, AudioFeedbackKind.Restored));
        });
    });
    public void ClearApplicationMute(string key) => Post(() => { effects.Remove("app-mute:" + key); Refresh(); });
    public void RestoreAll() => Post(() => { effects.Clear(); status = "Прежние уровни громкости и состояния mute восстановлены"; Refresh(); });
    public void RequestRefresh() => Post(Refresh);

    public void CycleApplication(int direction) => Post(() => WithSessions(sessions =>
    {
        lastChoices = ApplicationCycler.Candidates(sessions.OfType<AudioSession>().GroupBy(s => s.ApplicationKey)
            .Select(g => new ApplicationChoice(g.Key, g.First().ApplicationName, g.Min(s => s.Volume), g.All(s => s.Muted),
                g.Any(s => s.Playing), g.First().ExecutablePath)));
        var current = settings.TargetMode == VolumeTargetMode.Application ? settings.FocusedApplicationKey
            : settings.ActiveGroup.Applications.Count == 1 && !settings.ActiveGroup.ExcludeSelected ? settings.ActiveGroup.Applications[0] : null;
        var choice = ApplicationCycler.Move(lastChoices, current, direction);
        if (choice is not null)
        {
            settings = settings with { TargetMode = VolumeTargetMode.Application, FocusedApplicationKey = choice.Key, FocusedApplicationName = choice.Name };
            status = "Выбрано приложение: " + choice.Name;
        }
        else status = "Приложений со звуком пока нет. Включите воспроизведение.";
        SelectionReady?.Invoke(new(lastChoices, choice?.Key, false, settings.CycleModifier));
    }));

    public void CommitApplication() => Post(() => WithSessions(sessions =>
    {
        lastChoices = lastChoices.Select(choice =>
        {
            var live = sessions.Where(s => s.ApplicationKey == choice.Key).ToArray();
            return live.Length == 0 ? choice : choice with { Volume = live.Min(s => s.Volume), Muted = live.All(s => s.Muted) };
        }).ToArray();
        SelectionReady?.Invoke(new(lastChoices, settings.FocusedApplicationKey, true, settings.CycleModifier));
    }));

    public void UseGroup() => Post(() =>
    {
        settings = settings with { TargetMode = VolumeTargetMode.Group };
        status = "Крутилка управляет группой: " + settings.ActiveGroup.Name;
        Refresh();
    });

    private VolumeGroup FindGroup(string? id) => id is null ? settings.ActiveVolumeTarget
        : settings.Groups.FirstOrDefault(g => g.Id == id) ?? settings.ActiveVolumeTarget;

    private void Post(Action command)
    {
        if (!disposed) commands.TryAdd(command);
    }

    private void Run()
    {
        while (!commands.IsCompleted)
        {
            try
            {
                if (commands.TryTake(out var action, 650)) action();
                else if (!commands.IsCompleted) Refresh();
            }
            catch (Exception ex)
            {
                status = "Аудиоустройство изменилось или недоступно. Повторите действие.";
                StateChanged?.Invoke(new([], status + " " + ex.GetType().Name, [], [], 0));
            }
        }
        try { effects.Clear(); Refresh(); }
        catch (Exception) { }
    }

    private void WithSessions(Action<IReadOnlyList<IAudioSession>> action)
    {
        using var batch = backend.OpenSessions();
        IReadOnlyList<IAudioSession> sessions = batch.Sessions;
        engine.SetEffects(sessions, effects.Values.ToArray());
        action(sessions);
        Publish(batch);
    }

    private void Refresh() => WithSessions(_ => { });

    private void Publish(SessionBatch batch)
    {
        StateChanged?.Invoke(new(batch.Sessions.Select(s => s.Snapshot()).ToArray(), status,
            effects.Where(e => e.Value.Mute).Select(e => e.Key).ToArray(),
            effects.Where(e => e.Value.Multiplier < 1).Select(e => e.Key).ToArray(),
            batch.Sessions.Count(s => settings.ActiveVolumeTarget.Includes(s.ApplicationKey)), settings.TargetMode,
            settings.FocusedApplicationKey, settings.FocusedApplicationName));
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        commands.CompleteAdding();
        thread.Join(TimeSpan.FromSeconds(4));
    }
}
