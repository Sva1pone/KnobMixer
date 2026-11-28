using KnobMixer.Core;
using KnobMixer.Windows;
using Xunit;

namespace KnobMixer.Windows.Tests;

public sealed class SettingsTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "KnobMixer.Tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void RoundTripPreservesGroupPoliciesAndShortcuts()
    {
        var store = new SettingsStore(directory);
        var settings = new MixerSettings
        {
            ActiveGroupId = "game", Theme = AppTheme.Dark, PressAction = KnobPressAction.TogglePlayback,
            Overlay = new() { Width = 270, ScalePercent = 85, Anchor = OverlayAnchor.TopRight, OffsetX = -35,
                Monitor = 1, TrackSeconds = 6, ShowArtwork = false, ShowAutomaticTrackChanges = false, MotionIntensityPercent = 40 },
            Groups = [new() { Id = "game", Name = "Игра", StepPercent = 7, Policy = VolumePolicy.KeepDifference,
                DuckPercent = 15, Applications = ["MUSIC.EXE"], MuteShortcut = new(0x4D, ShortcutModifiers.Control) }],
            ApplicationShortcuts = [new() { ApplicationKey = "VOICE.EXE", ApplicationName = "Звонки", Shortcut = new(0x4B, ShortcutModifiers.Alt) }]
        };
        store.Save(settings);
        var restored = store.Load();
        Assert.Equal("Игра", restored.ActiveGroup.Name);
        Assert.Equal(7, restored.ActiveGroup.StepPercent);
        Assert.Equal(VolumePolicy.KeepDifference, restored.ActiveGroup.Policy);
        Assert.Equal(15, restored.ActiveGroup.DuckPercent);
        Assert.Equal(settings.ActiveGroup.MuteShortcut, restored.ActiveGroup.MuteShortcut);
        Assert.Single(restored.ApplicationShortcuts);
        Assert.Equal(AppTheme.Dark, restored.Theme);
        Assert.Equal(KnobPressAction.TogglePlayback, restored.PressAction);
        Assert.Equal(settings.Overlay, restored.Overlay);
    }

    [Fact]
    public void CorruptFileIsBackedUpBeforeRecovery()
    {
        var store = new SettingsStore(directory);
        Directory.CreateDirectory(directory);
        File.WriteAllText(store.FilePath, "invalid json");
        var restored = store.Load();
        Assert.Single(restored.Groups);
        Assert.NotNull(store.LoadWarning);
        Assert.Single(Directory.GetFiles(directory, "settings.json.invalid-*"));
        Assert.Equal("invalid json", File.ReadAllText(store.FilePath));
    }

    [Fact]
    public void SavingUsesAtomicReplacement()
    {
        var store = new SettingsStore(directory);
        store.Save(new()); store.Save(new() { Enabled = false });
        Assert.False(store.Load().Enabled);
        Assert.False(File.Exists(store.FilePath + ".tmp"));
    }

    [Fact]
    public void FutureSchemaDoesNotOverwriteUnknownSettings()
    {
        var store = new SettingsStore(directory);
        Directory.CreateDirectory(directory);
        File.WriteAllText(store.FilePath, "{\"SchemaVersion\":999}");
        store.Load();
        Assert.NotNull(store.LoadWarning);
        Assert.Contains("999", File.ReadAllText(store.FilePath));
    }

    public void Dispose()
    {
        var parent = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "KnobMixer.Tests")) + Path.DirectorySeparatorChar;
        if (Path.GetFullPath(directory).StartsWith(parent, StringComparison.OrdinalIgnoreCase) && Directory.Exists(directory)) Directory.Delete(directory, true);
    }
}
