using KnobMixer.Core;
using Xunit;

namespace KnobMixer.Core.Tests;

public sealed class MediaAndCyclingTests
{
    [Theory]
    [InlineData("ru.yandex.desktop.music", true)]
    [InlineData("YandexMusic", true)]
    [InlineData("C:\\Programs\\YandexMusic\\Яндекс Музыка.exe", true)]
    [InlineData("YandexMusic_abc!App", true)]
    [InlineData("Yandex.Music", true)]
    [InlineData("chrome.exe", false)]
    [InlineData("msedge.exe", false)]
    [InlineData("browser.exe", false)]
    [InlineData("C:\\Programs\\YandexMusic\\chrome.exe", false)]
    [InlineData("", false)]
    public void OnlyYandexMusicSessionsCanReceiveMediaCommands(string source, bool expected)
        => Assert.Equal(expected, YandexMediaIdentity.Matches(source));

    [Theory]
    [InlineData("A", 1, "B")]
    [InlineData("B", 1, "A")]
    [InlineData("A", -1, "B")]
    [InlineData("missing", 1, "A")]
    [InlineData("missing", -1, "B")]
    public void CyclesInBothDirectionsAndWraps(string current, int direction, string expected)
    {
        ApplicationChoice[] choices = [new("A", "A", .2, false, true), new("B", "B", .6, false, true)];
        Assert.Equal(expected, ApplicationCycler.Move(choices, current, direction)!.Key);
    }

    [Fact]
    public void CyclingPrefersActiveSessionsAndKeepsMutedTargetsAvailable()
    {
        var choices = ApplicationCycler.Candidates([new("paused", "Paused", .4, false, false),
            new("active", "Active", .2, true, true), new("active", "Active duplicate", .6, true, true)]);
        Assert.Single(choices); Assert.Equal("active", choices[0].Key);
    }

    [Fact]
    public void PausedAppsRemainAvailableWhenNothingIsPlaying()
        => Assert.Single(ApplicationCycler.Candidates([new("paused", "Paused", .4, false, false)]));

    [Fact]
    public void EmptyMixerHasNoCycleTarget() => Assert.Null(ApplicationCycler.Move([], null, 1));

    [Fact]
    public void CycleModifierDoesNotMatchPlainVolumeKeys()
    {
        var volume = new Shortcut(0xAF);
        Assert.True(ApplicationCycler.Matches(new(0xAF, ShortcutModifiers.Control), volume, ShortcutModifiers.Control));
        Assert.False(ApplicationCycler.Matches(volume, volume, ShortcutModifiers.Control));
        Assert.False(ApplicationCycler.Matches(new(0xAF, ShortcutModifiers.Alt), volume, ShortcutModifiers.Control));
    }

    [Fact]
    public void AppTargetUsesOnlyTheFocusedAppAndPreservesTheGroupStep()
    {
        var settings = new MixerSettings { TargetMode = VolumeTargetMode.Application, FocusedApplicationKey = "B.EXE",
            FocusedApplicationName = "Browser", Groups = [new() { Id = "music", Applications = ["A.EXE"], StepPercent = 5 }] };
        Assert.True(settings.ActiveVolumeTarget.Includes("B.EXE"));
        Assert.False(settings.ActiveVolumeTarget.Includes("A.EXE"));
        Assert.Equal(5, settings.ActiveVolumeTarget.StepPercent);
        Assert.NotEqual(settings.ActiveGroup.Id, settings.ActiveVolumeTarget.Id);
    }
}
