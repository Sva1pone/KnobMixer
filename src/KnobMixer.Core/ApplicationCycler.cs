namespace KnobMixer.Core;

public enum VolumeTargetMode { Group, Application }
public sealed record ApplicationChoice(string Key, string Name, double Volume, bool Muted, bool Playing, string? ExecutablePath = null);
public sealed record ApplicationSelection(IReadOnlyList<ApplicationChoice> Applications, string? SelectedKey, bool Committed,
    ShortcutModifiers Modifier = ShortcutModifiers.Control);

public static class ApplicationCycler
{
    public static IReadOnlyList<ApplicationChoice> Candidates(IEnumerable<ApplicationChoice> applications)
    {
        var unique = applications.DistinctBy(a => a.Key, StringComparer.OrdinalIgnoreCase).ToArray();
        var active = unique.Where(a => a.Playing).ToArray();
        return (active.Length > 0 ? active : unique).OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(a => a.Key, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static ApplicationChoice? Move(IReadOnlyList<ApplicationChoice> applications, string? current, int direction)
    {
        if (applications.Count == 0) return null;
        if (direction is not (-1 or 1)) throw new ArgumentOutOfRangeException(nameof(direction));
        var index = applications.ToList().FindIndex(a => a.Key.Equals(current, StringComparison.OrdinalIgnoreCase));
        if (index < 0) return direction > 0 ? applications[0] : applications[^1];
        return applications[(index + direction + applications.Count) % applications.Count];
    }

    public static bool Matches(Shortcut input, Shortcut knob, ShortcutModifiers modifier)
        => modifier != ShortcutModifiers.None && (knob.Modifiers & modifier) == 0
            && input.VirtualKey == knob.VirtualKey && (input.Modifiers & (knob.Modifiers | modifier)) == (knob.Modifiers | modifier);
}
