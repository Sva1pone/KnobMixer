namespace KnobMixer.Core;

public sealed class VolumeEngine
{
    private sealed record Baseline(double Volume, bool Muted);
    private readonly Dictionary<string, Baseline> baselines = [];
    private IReadOnlyList<EffectRequest> effects = [];

    public void SetEffects(IReadOnlyList<IAudioSession> sessions, IReadOnlyList<EffectRequest> requested)
    {
        effects = requested;
        Reconcile(sessions);
    }

    public void Reconcile(IReadOnlyList<IAudioSession> sessions)
    {
        var liveIds = sessions.Select(s => s.Id).ToHashSet();
        foreach (var stale in baselines.Keys.Where(id => !liveIds.Contains(id)).ToArray()) baselines.Remove(stale);
        foreach (var session in sessions)
        {
            var applicable = effects.Where(e => e.Group.Includes(session.ApplicationKey)).ToArray();
            if (applicable.Length == 0)
            {
                if (baselines.TryGetValue(session.Id, out var saved))
                {
                    session.Volume = saved.Volume;
                    session.Muted = saved.Muted;
                    baselines.Remove(session.Id);
                }
                continue;
            }
            if (!baselines.TryGetValue(session.Id, out var baseline))
            {
                baseline = new(session.Volume, session.Muted);
                baselines.Add(session.Id, baseline);
            }
            var expectedVolume = baseline.Volume * applicable.Min(e => Math.Clamp(e.Multiplier, 0, 1));
            var expectedMute = baseline.Muted || applicable.Any(e => e.Mute);
            if (Math.Abs(session.Volume - expectedVolume) > 0.0001) session.Volume = expectedVolume;
            if (session.Muted != expectedMute) session.Muted = expectedMute;
        }
    }

    public OperationResult ChangeVolume(IReadOnlyList<IAudioSession> sessions, VolumeGroup group, int direction)
    {
        var targets = sessions.Where(s => group.Includes(s.ApplicationKey)).ToArray();
        if (targets.Length == 0) return new(false, "Нет доступных приложений. Выберите приложения или включите в них звук.");
        var original = targets.Select(s => new Baseline(s.Volume, s.Muted)).ToArray();
        var logical = targets.Select(s => baselines.GetValueOrDefault(s.Id)?.Volume ?? s.Volume).ToArray();
        var planned = VolumePlanner.Plan(logical, direction, group.StepPercent, group.Policy);
        if (planned is null) return new(false, "Громкость различается. Выберите выравнивание по тихому или настройте уровни вручную.");
        var previousBaselines = targets.ToDictionary(s => s.Id, s => baselines.GetValueOrDefault(s.Id));
        try
        {
            for (var i = 0; i < targets.Length; i++)
            {
                if (baselines.TryGetValue(targets[i].Id, out var baseline))
                    baselines[targets[i].Id] = baseline with { Volume = planned[i] };
                else targets[i].Volume = planned[i];
            }
            Reconcile(sessions);
        }
        catch
        {
            for (var i = 0; i < targets.Length; i++)
            {
                if (previousBaselines[targets[i].Id] is { } saved) baselines[targets[i].Id] = saved;
                try { targets[i].Volume = original[i].Volume; targets[i].Muted = original[i].Muted; }
                catch (Exception) { }
            }
            throw;
        }
        return Describe(targets, group.Name);
    }

    public static OperationResult Describe(IReadOnlyList<IAudioSession> sessions, string label)
    {
        if (sessions.Count == 0) return new(false, "Нет доступных приложений. Выберите приложения или включите в них звук.");
        var level = sessions.Min(s => s.Volume);
        var muted = sessions.All(s => s.Muted);
        var names = sessions.Select(s => s.ApplicationName).Distinct().ToArray();
        return new(true, muted ? $"{label} · звук выключен" : $"{label} · {Math.Round(level * 100)}%", level, muted, names);
    }
}
