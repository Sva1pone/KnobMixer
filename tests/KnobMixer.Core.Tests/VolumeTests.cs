using KnobMixer.Core;
using Xunit;

namespace KnobMixer.Core.Tests;

public sealed class VolumeTests
{
    private sealed class Session(string id, string app, double volume, bool muted = false) : IAudioSession
    {
        private double level = volume;
        public bool FailNextWrite { get; set; }
        public string Id => id;
        public string ApplicationKey => app;
        public string ApplicationName => app;
        public double Volume
        {
            get => level;
            set { if (FailNextWrite) { FailNextWrite = false; throw new InvalidOperationException("disconnected"); } level = value; }
        }
        public bool Muted { get; set; } = muted;
    }

    private static VolumeGroup Group(params string[] applications) => new() { Applications = applications.ToList() };

    [Theory]
    [InlineData(VolumePolicy.AlignToQuietest, 1, .22, .22)]
    [InlineData(VolumePolicy.AlignToQuietest, -1, .18, .18)]
    [InlineData(VolumePolicy.KeepDifference, 1, .22, .62)]
    [InlineData(VolumePolicy.KeepDifference, -1, .18, .58)]
    public void PlansGroupLevels(VolumePolicy policy, int direction, double first, double second)
    {
        var plan = VolumePlanner.Plan([.2, .6], direction, 2, policy)!;
        Assert.Equal(first, plan[0], 6);
        Assert.Equal(second, plan[1], 6);
    }

    [Fact]
    public void StrictModeRejectsDifferentVolumes() => Assert.Null(VolumePlanner.Plan([.2, .6], 1, 2, VolumePolicy.RequireEqual));

    [Fact]
    public void StrictModeAcceptsFloatRounding() => Assert.NotNull(VolumePlanner.Plan([.2, .20000001], 1, 2, VolumePolicy.RequireEqual));

    [Theory]
    [InlineData(0, -1, 0)]
    [InlineData(1, 1, 1)]
    [InlineData(.99, 1, 1)]
    public void ClampsAtBoundaries(double initial, int direction, double expected)
        => Assert.Equal(expected, VolumePlanner.Plan([initial], direction, 2, VolumePolicy.KeepDifference)![0], 6);

    [Fact]
    public void DoesNotTouchUnselectedApps()
    {
        var selected = new Session("one", "music", .5);
        var other = new Session("two", "game", .8, true);
        new VolumeEngine().ChangeVolume([selected, other], Group("music"), -1);
        Assert.Equal(.48, selected.Volume, 6);
        Assert.Equal(.8, other.Volume);
        Assert.True(other.Muted);
    }

    [Fact]
    public void ExclusionsProtectChosenApps()
    {
        var music = new Session("one", "music", .5);
        var voice = new Session("two", "voice", .8);
        new VolumeEngine().ChangeVolume([music, voice], Group("voice") with { ExcludeSelected = true }, -1);
        Assert.Equal(.48, music.Volume, 6);
        Assert.Equal(.8, voice.Volume);
    }

    [Fact]
    public void GroupMuteRestoresInitiallyMutedApps()
    {
        var music = new Session("one", "music", .4);
        var game = new Session("two", "game", .65);
        var browser = new Session("three", "browser", .8, true);
        IAudioSession[] sessions = [music, game, browser];
        var engine = new VolumeEngine();
        engine.SetEffects(sessions, [new("mute", Group("music", "game", "browser"), Mute: true)]);
        Assert.All(sessions, s => Assert.True(s.Muted));
        engine.SetEffects(sessions, []);
        Assert.False(music.Muted);
        Assert.False(game.Muted);
        Assert.True(browser.Muted);
        Assert.Equal(.4, music.Volume);
        Assert.Equal(.65, game.Volume);
    }

    [Fact]
    public void DuckRestoresOriginalLevels()
    {
        var session = new Session("one", "game", .65);
        var engine = new VolumeEngine();
        engine.SetEffects([session], [new("hold", Group("game"), Multiplier: .2)]);
        Assert.Equal(.13, session.Volume, 6);
        engine.SetEffects([session], []);
        Assert.Equal(.65, session.Volume);
    }

    [Fact]
    public void OverlappingMuteGroupsRemainMutedUntilBothRelease()
    {
        var session = new Session("one", "music", .5);
        var engine = new VolumeEngine();
        var first = new EffectRequest("first", Group("music"), Mute: true);
        var second = new EffectRequest("second", Group("music"), Mute: true);
        engine.SetEffects([session], [first]);
        engine.SetEffects([session], [first, second]);
        engine.SetEffects([session], [second]);
        Assert.True(session.Muted);
        engine.SetEffects([session], []);
        Assert.False(session.Muted);
    }

    [Fact]
    public void MuteAndDuckReleaseIndependently()
    {
        var session = new Session("one", "music", .5);
        var engine = new VolumeEngine();
        var duck = new EffectRequest("duck", Group("music"), Multiplier: .2);
        engine.SetEffects([session], [new("mute", Group("music"), Mute: true), duck]);
        engine.SetEffects([session], [duck]);
        Assert.False(session.Muted);
        Assert.Equal(.1, session.Volume, 6);
        engine.SetEffects([session], []);
        Assert.Equal(.5, session.Volume);
    }

    [Fact]
    public void NewSessionsJoinActiveMuteWithoutLosingPriorState()
    {
        var first = new Session("one", "music", .5);
        var second = new Session("two", "music", .3, true);
        var engine = new VolumeEngine();
        engine.SetEffects([first], [new("mute", Group("music"), Mute: true)]);
        engine.Reconcile([first, second]);
        Assert.True(first.Muted);
        Assert.True(second.Muted);
        engine.SetEffects([first, second], []);
        Assert.False(first.Muted);
        Assert.True(second.Muted);
    }

    [Fact]
    public void AdjustingDuringDuckChangesRestoredLevel()
    {
        var session = new Session("one", "music", .5);
        var engine = new VolumeEngine();
        engine.SetEffects([session], [new("duck", Group("music"), Multiplier: .2)]);
        engine.ChangeVolume([session], Group("music"), 1);
        Assert.Equal(.104, session.Volume, 6);
        engine.SetEffects([session], []);
        Assert.Equal(.52, session.Volume, 6);
    }

    [Fact]
    public void FailedGroupChangeRollsBackPriorWrites()
    {
        var first = new Session("one", "music", .5);
        var second = new Session("two", "game", .8) { FailNextWrite = true };
        Assert.Throws<InvalidOperationException>(() => new VolumeEngine().ChangeVolume([first, second], Group("music", "game"), 1));
        Assert.Equal(.5, first.Volume);
        Assert.Equal(.8, second.Volume);
    }

    [Fact]
    public void EmptyGroupDoesNotChangeOtherApps()
    {
        var session = new Session("one", "game", .6);
        var result = new VolumeEngine().ChangeVolume([session], Group("missing"), 1);
        Assert.False(result.Changed);
        Assert.Equal(.6, session.Volume);
    }

    [Theory]
    [InlineData(65, ShortcutModifiers.None, false)]
    [InlineData(65, ShortcutModifiers.Control, true)]
    [InlineData(0xAD, ShortcutModifiers.None, true)]
    public void ShortcutValidationProtectsTyping(int key, ShortcutModifiers modifiers, bool expected)
        => Assert.Equal(expected, new Shortcut(key, modifiers).IsSafe);

    [Fact]
    public void InvalidSettingsRecoverToUsableDefaults()
    {
        var normalized = new MixerSettings { Groups = [], ActiveGroupId = "missing" }.Normalize();
        Assert.Single(normalized.Groups);
        Assert.Equal(normalized.Groups[0].Id, normalized.ActiveGroupId);
    }

    [Fact]
    public void SupportsLearnedFunctionKeyKnobBindings()
    {
        var binding = new KnobBinding { Increase = new(0x7C), Decrease = new(0x7D), Mute = new(0x7E) };
        Assert.True(binding.IsValid);
        Assert.Equal(binding, new MixerSettings { Knob = binding }.Normalize().Knob);
    }

    [Fact]
    public void DuplicateKnobCommandsRecoverToStandardVolumeKeys()
    {
        var binding = new KnobBinding { Increase = new(0xAF), Decrease = new(0xAF) };
        Assert.False(binding.IsValid);
        Assert.Equal(new KnobBinding(), new MixerSettings { Knob = binding }.Normalize().Knob);
    }
}
