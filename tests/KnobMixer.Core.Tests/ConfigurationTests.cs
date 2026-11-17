using KnobMixer.Core;
using Xunit;

namespace KnobMixer.Core.Tests;

public sealed class ConfigurationTests
{
    private static readonly Shortcut Chord = new(0x4D, ShortcutModifiers.Control | ShortcutModifiers.Alt);

    [Fact]
    public void LearnsThreeDistinctActionsWithoutAnyUi()
    {
        var learning = new KnobLearningSession();
        Assert.Equal(KnobAction.Increase, learning.ExpectedAction);
        Assert.True(learning.TryRecord(new(0x7C)));
        Assert.False(learning.TryRecord(new(0x7C)));
        Assert.Equal(KnobAction.Decrease, learning.ExpectedAction);
        Assert.True(learning.TryRecord(new(0x7D)));
        Assert.True(learning.TryRecord(new(0x7E)));
        Assert.True(learning.IsComplete);
        Assert.Equal(new Shortcut(0x7C), learning.Binding!.Increase);
        Assert.Null(learning.ExpectedAction);
    }

    [Fact]
    public void LearningRejectsTypingKeysWithoutModifiers()
    {
        var learning = new KnobLearningSession();
        Assert.False(learning.TryRecord(new(0x41)));
        Assert.Empty(learning.Recorded);
    }

    [Fact]
    public void AssignsGroupShortcutWithoutAnyUi()
    {
        var result = ShortcutAssignments.Assign(new(), Chord, "music", false);
        Assert.Null(result.Error);
        Assert.Equal(Chord, result.Settings.ActiveGroup.MuteShortcut);
    }

    [Fact]
    public void GroupMuteAndDuckCannotShareAChord()
    {
        var first = ShortcutAssignments.Assign(new(), Chord, "music", false);
        var duplicate = ShortcutAssignments.Assign(first.Settings, Chord, "music", true);
        Assert.NotNull(duplicate.Error);
        Assert.False(duplicate.Settings.ActiveGroup.DuckShortcut.IsAssigned);
    }

    [Fact]
    public void ApplicationCannotStealGroupShortcut()
    {
        var first = ShortcutAssignments.Assign(new(), Chord, "music", false);
        var duplicate = ShortcutAssignments.Assign(first.Settings, Chord, "music", false, "MUSIC.EXE", "Музыка");
        Assert.NotNull(duplicate.Error);
        Assert.Empty(duplicate.Settings.ApplicationShortcuts);
    }

    [Fact]
    public void ApplicationShortcutCanBeUpdatedAndRemoved()
    {
        var first = ShortcutAssignments.Assign(new(), Chord, "music", false, "MUSIC.EXE", "Музыка");
        var updated = ShortcutAssignments.Assign(first.Settings, Chord, "music", false, "MUSIC.EXE", "Музыка");
        Assert.Null(updated.Error);
        Assert.Single(updated.Settings.ApplicationShortcuts);
        var removed = ShortcutAssignments.Assign(updated.Settings, new(), "music", false, "MUSIC.EXE", "Музыка");
        Assert.Empty(removed.Settings.ApplicationShortcuts);
    }
}
