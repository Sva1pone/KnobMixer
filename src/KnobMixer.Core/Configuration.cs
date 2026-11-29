namespace KnobMixer.Core;

public enum VolumePolicy { AlignToQuietest, KeepDifference, RequireEqual }
public enum ShortcutAction { ToggleMute, HoldToDuck }
public enum KnobPressAction { ToggleMute, TogglePlayback }
public enum AppTheme { System, Light, Dark }

[Flags]
public enum ShortcutModifiers { None = 0, Alt = 1, Control = 2, Shift = 4, Windows = 8 }

public sealed record Shortcut(int VirtualKey = 0, ShortcutModifiers Modifiers = ShortcutModifiers.None)
{
    public bool IsAssigned => VirtualKey > 0;
    public bool IsSafe => !IsAssigned || VirtualKey is >= 0xAD and <= 0xB3
        || (VirtualKey is >= 0x70 and <= 0x87)
        || (Modifiers & (ShortcutModifiers.Control | ShortcutModifiers.Alt | ShortcutModifiers.Windows)) != 0;
}

public sealed record KnownApplication(string Key, string Name, string? ExecutablePath = null);

public sealed record KnobBinding
{
    public Shortcut Increase { get; init; } = new(0xAF);
    public Shortcut Decrease { get; init; } = new(0xAE);
    public Shortcut Mute { get; init; } = new(0xAD);
    public bool IsValid => Increase is { IsAssigned: true, IsSafe: true } && Decrease is { IsAssigned: true, IsSafe: true }
        && Mute is { IsAssigned: true, IsSafe: true } && Increase != Decrease && Increase != Mute && Decrease != Mute;
}

public sealed record VolumeGroup
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Name { get; init; } = "Музыка";
    public List<string> Applications { get; init; } = [];
    public bool ExcludeSelected { get; init; }
    public int StepPercent { get; init; } = 2;
    public VolumePolicy Policy { get; init; } = VolumePolicy.AlignToQuietest;
    public int DuckPercent { get; init; } = 20;
    public Shortcut MuteShortcut { get; init; } = new();
    public Shortcut DuckShortcut { get; init; } = new();

    public bool Includes(string key) => Applications.Contains(key, StringComparer.OrdinalIgnoreCase) != ExcludeSelected;
}

public sealed record ApplicationShortcut
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string ApplicationKey { get; init; } = "";
    public string ApplicationName { get; init; } = "";
    public Shortcut Shortcut { get; init; } = new();
    public ShortcutAction Action { get; init; }
    public int DuckPercent { get; init; } = 20;
}

public sealed record MixerSettings
{
    public int SchemaVersion { get; init; } = 1;
    public bool Enabled { get; init; } = true;
    public bool SetupCompleted { get; init; }
    public bool ShowOverlay { get; init; } = true;
    public bool AnimateOverlay { get; init; } = true;
    public OverlaySettings Overlay { get; init; } = new();
    public bool YandexMediaKeys { get; init; } = true;
    public KnobPressAction PressAction { get; init; }
    public bool ApplicationCycling { get; init; } = true;
    public ShortcutModifiers CycleModifier { get; init; } = ShortcutModifiers.Control;
    public bool MediaNavigationEnabled { get; init; } = true;
    public ShortcutModifiers MediaNavigationModifier { get; init; } = ShortcutModifiers.Alt;
    public bool MediaSwitchingEnabled { get; init; } = true;
    public ShortcutModifiers MediaSwitchingModifier { get; init; } = ShortcutModifiers.Shift;
    public string MediaNavigationTargetKey { get; init; } = "";
    public VolumeTargetMode TargetMode { get; init; }
    public string? FocusedApplicationKey { get; init; }
    public string? FocusedApplicationName { get; init; }
    public bool StartWithWindows { get; init; } = true;
    public bool CheckForUpdatesAutomatically { get; init; } = true;
    public AppTheme Theme { get; init; } = AppTheme.System;
    public KnobBinding Knob { get; init; } = new();
    public string ActiveGroupId { get; init; } = "music";
    public List<VolumeGroup> Groups { get; init; } = [new() { Id = "music" }];
    public List<KnownApplication> KnownApplications { get; init; } = [];
    public List<ApplicationShortcut> ApplicationShortcuts { get; init; } = [];

    public VolumeGroup ActiveGroup => Groups.FirstOrDefault(g => g.Id == ActiveGroupId) ?? Groups[0];
    public VolumeGroup ActiveVolumeTarget => TargetMode == VolumeTargetMode.Application && !string.IsNullOrEmpty(FocusedApplicationKey)
        ? ActiveGroup with { Id = "focus:" + FocusedApplicationKey, Name = FocusedApplicationName ?? FocusedApplicationKey,
            Applications = [FocusedApplicationKey], ExcludeSelected = false } : ActiveGroup;

    public MediaNavigationTarget? GetMediaNavigationTarget()
    {
        var volumeTarget = ActiveVolumeTarget;
        var key = !string.IsNullOrEmpty(MediaNavigationTargetKey) ? MediaNavigationTargetKey
            : !volumeTarget.ExcludeSelected && volumeTarget.Applications.Count == 1 ? volumeTarget.Applications[0] : null;
        if (key is null) return null;
        if (key == MediaNavigationTarget.WindowsPhotosKey) return new(key, "Фотографии Windows");
        var known = KnownApplications.FirstOrDefault(app => app.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        return new(key, known?.Name ?? (key == FocusedApplicationKey ? FocusedApplicationName : null) ?? key);
    }

    public MixerSettings Normalize()
    {
        var groups = (Groups ?? []).Where(g => g is not null && !string.IsNullOrWhiteSpace(g.Id))
            .DistinctBy(g => g.Id).Select(g => g with
            {
                Name = string.IsNullOrWhiteSpace(g.Name) ? "Группа" : g.Name.Trim()[..Math.Min(g.Name.Trim().Length, 60)],
                Applications = (g.Applications ?? []).Where(k => !string.IsNullOrWhiteSpace(k)).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                StepPercent = Math.Clamp(g.StepPercent, 1, 100),
                DuckPercent = Math.Clamp(g.DuckPercent, 0, 100),
                Policy = Enum.IsDefined(g.Policy) ? g.Policy : VolumePolicy.AlignToQuietest,
                MuteShortcut = g.MuteShortcut is { IsSafe: true } ? g.MuteShortcut : new(),
                DuckShortcut = g.DuckShortcut is { IsSafe: true } ? g.DuckShortcut : new()
            }).ToList();
        if (groups.Count == 0) groups.Add(new() { Id = "music" });
        var cycle = CycleModifier is ShortcutModifiers.Control or ShortcutModifiers.Alt or ShortcutModifiers.Shift
            ? CycleModifier : ShortcutModifiers.Control;
        var navigation = MediaNavigationModifier is ShortcutModifiers.Control or ShortcutModifiers.Alt or ShortcutModifiers.Shift
            ? MediaNavigationModifier : ShortcutModifiers.Alt;
        if (MediaNavigationEnabled && ApplicationCycling && navigation == cycle)
            navigation = cycle == ShortcutModifiers.Alt ? ShortcutModifiers.Control : ShortcutModifiers.Alt;
        var switching = MediaSwitchingModifier is ShortcutModifiers.Control or ShortcutModifiers.Alt or ShortcutModifiers.Shift
            ? MediaSwitchingModifier : ShortcutModifiers.Shift;
        if (MediaSwitchingEnabled)
            switching = new[] { switching, ShortcutModifiers.Shift, ShortcutModifiers.Control, ShortcutModifiers.Alt }
                .First(modifier => (!ApplicationCycling || modifier != cycle) && (!MediaNavigationEnabled || modifier != navigation));
        return this with
        {
            Groups = groups,
            ActiveGroupId = groups.Any(g => g.Id == ActiveGroupId) ? ActiveGroupId : groups[0].Id,
            Theme = Enum.IsDefined(Theme) ? Theme : AppTheme.System,
            PressAction = Enum.IsDefined(PressAction) ? PressAction : KnobPressAction.ToggleMute,
            Overlay = (Overlay ?? new()).Normalize(),
            Knob = Knob is { IsValid: true } ? Knob : new(),
            CycleModifier = cycle,
            MediaNavigationModifier = navigation,
            MediaSwitchingModifier = switching,
            MediaNavigationTargetKey = MediaNavigationTargetKey ?? "",
            TargetMode = Enum.IsDefined(TargetMode) ? TargetMode : VolumeTargetMode.Group,
            KnownApplications = (KnownApplications ?? []).Where(a => a is not null && !string.IsNullOrWhiteSpace(a.Key))
                .DistinctBy(a => a.Key, StringComparer.OrdinalIgnoreCase).ToList(),
            ApplicationShortcuts = (ApplicationShortcuts ?? []).Where(s => s is not null && s.Shortcut is { IsSafe: true }
                && !string.IsNullOrWhiteSpace(s.ApplicationKey)).ToList()
        };
    }
}
