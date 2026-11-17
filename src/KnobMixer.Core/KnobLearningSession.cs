namespace KnobMixer.Core;

public enum KnobAction { Increase, Decrease, Mute }

public sealed class KnobLearningSession
{
    private readonly Dictionary<KnobAction, Shortcut> recorded = [];
    public IReadOnlyDictionary<KnobAction, Shortcut> Recorded => recorded;
    public bool IsComplete => recorded.Count == 3;
    public KnobAction? ExpectedAction => IsComplete ? null : (KnobAction)recorded.Count;
    public KnobBinding? Binding => IsComplete ? new()
    {
        Increase = recorded[KnobAction.Increase], Decrease = recorded[KnobAction.Decrease], Mute = recorded[KnobAction.Mute]
    } : null;

    public bool TryRecord(Shortcut shortcut)
    {
        if (IsComplete || !shortcut.IsAssigned || !shortcut.IsSafe || recorded.Values.Contains(shortcut)) return false;
        recorded.Add((KnobAction)recorded.Count, shortcut);
        return true;
    }
}
