namespace KnobMixer.Core;

public sealed record ShortcutAssignmentResult(MixerSettings Settings, string? Error = null);

public static class ShortcutAssignments
{
    public static ShortcutAssignmentResult Assign(MixerSettings settings, Shortcut shortcut, string groupId, bool duck,
        string? applicationKey = null, string? applicationName = null)
    {
        if (!shortcut.IsSafe) return new(settings, "Добавьте Ctrl, Alt или Win, чтобы сочетание не мешало печатать.");
        var action = duck ? ShortcutAction.HoldToDuck : ShortcutAction.ToggleMute;
        var existingApp = applicationKey is null ? null : settings.ApplicationShortcuts.FirstOrDefault(s =>
            s.ApplicationKey.Equals(applicationKey, StringComparison.OrdinalIgnoreCase) && s.Action == action);
        var conflict = shortcut.IsAssigned && (settings.Groups.Any(g =>
                (applicationKey is not null || g.Id != groupId || duck) && g.MuteShortcut == shortcut
                || (applicationKey is not null || g.Id != groupId || !duck) && g.DuckShortcut == shortcut)
            || settings.ApplicationShortcuts.Any(s => s.Id != existingApp?.Id && s.Shortcut == shortcut));
        if (conflict) return new(settings, "Это сочетание уже назначено. Выберите другое или удалите прежнее назначение.");
        if (applicationKey is null)
        {
            if (!settings.Groups.Any(g => g.Id == groupId)) return new(settings, "Группа больше не существует. Выберите другую группу.");
            return new(settings with
            {
                Groups = settings.Groups.Select(g => g.Id != groupId ? g : duck ? g with { DuckShortcut = shortcut } : g with { MuteShortcut = shortcut }).ToList()
            });
        }
        var binding = new ApplicationShortcut
        {
            Id = existingApp?.Id ?? Guid.NewGuid().ToString("N"), ApplicationKey = applicationKey,
            ApplicationName = applicationName ?? applicationKey, Shortcut = shortcut, Action = action
        };
        return new(settings with
        {
            ApplicationShortcuts = settings.ApplicationShortcuts.Where(s => s.Id != binding.Id)
                .Concat(shortcut.IsAssigned ? [binding] : []).ToList()
        });
    }
}
