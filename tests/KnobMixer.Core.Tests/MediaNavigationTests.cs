using KnobMixer.Core;
using Xunit;

namespace KnobMixer.Core.Tests;

public sealed class MediaNavigationTests
{
    [Fact]
    public void ExistingSettingsGetShiftForMediaAndKeepTheExistingPressAction()
    {
        var settings = (System.Text.Json.JsonSerializer.Deserialize<MixerSettings>("{}")! with
        {
            PressAction = KnobPressAction.TogglePlayback
        }).Normalize();
        var modifier = settings.MediaSwitchingModifier;
        Assert.True(settings.MediaSwitchingEnabled);
        Assert.Equal(ShortcutModifiers.Shift, modifier);
        Assert.Equal(1, MediaNavigation.RotationDirection(new(0xAF, modifier), settings.Knob, modifier));
        Assert.Equal(-1, MediaNavigation.RotationDirection(new(0xAE, modifier), settings.Knob, modifier));
        Assert.True(MediaNavigation.Matches(new(0xAD, modifier), settings.Knob.Mute, modifier));
        Assert.False(MediaNavigation.Matches(new(0xAD), settings.Knob.Mute, modifier));
        Assert.Equal(KnobPressAction.TogglePlayback, settings.PressAction);
        Assert.Equal(KnobPressAction.ToggleMute, new MixerSettings().PressAction);
    }

    [Fact]
    public void SwitchingAvoidsExistingRotationBindings()
    {
        var settings = new MixerSettings { MediaNavigationModifier = ShortcutModifiers.Shift }.Normalize();
        Assert.Equal(ShortcutModifiers.Control, settings.CycleModifier);
        Assert.Equal(ShortcutModifiers.Shift, settings.MediaNavigationModifier);
        Assert.Equal(ShortcutModifiers.Alt, settings.MediaSwitchingModifier);
    }
    [Fact]
    public void AltRotationFollowsDirectionAndLeavesOtherBindingsAlone()
    {
        MixerSettings settings = new();
        var modifier = settings.MediaNavigationModifier;
        Assert.Equal(ShortcutModifiers.Alt, modifier);
        Assert.Equal(1, MediaNavigation.RotationDirection(new(0xAF, modifier), settings.Knob, modifier));
        Assert.Equal(-1, MediaNavigation.RotationDirection(new(0xAE, modifier), settings.Knob, modifier));
        Assert.Equal(0, MediaNavigation.RotationDirection(new(0xAD, modifier), settings.Knob, modifier));
        Assert.Equal(0, MediaNavigation.RotationDirection(new(0xAF, ShortcutModifiers.Control), settings.Knob, modifier));
        Assert.Equal(0, MediaNavigation.RotationDirection(new(0xAF, ShortcutModifiers.Control | modifier), settings.Knob, modifier));
    }

    [Fact]
    public void ExistingCyclingModifierKeepsPriorityDuringUpgrade()
    {
        var settings = new MixerSettings { CycleModifier = ShortcutModifiers.Alt }.Normalize();
        Assert.Equal(ShortcutModifiers.Alt, settings.CycleModifier);
        Assert.Equal(ShortcutModifiers.Control, settings.MediaNavigationModifier);
    }

    [Fact]
    public void NavigationUsesExplicitTargetOrTheSingleVolumeTarget()
    {
        var settings = new MixerSettings { TargetMode = VolumeTargetMode.Application, FocusedApplicationKey = "player.exe" };
        Assert.Equal("player.exe", settings.GetMediaNavigationTarget()?.Key);
        Assert.True((settings with { MediaNavigationTargetKey = MediaNavigationTarget.WindowsPhotosKey }).GetMediaNavigationTarget()?.IsWindowsPhotos);
        Assert.Null(new MixerSettings().GetMediaNavigationTarget());
    }

    [Theory]
    [InlineData(9, 1, 14)]
    [InlineData(17, 1, 20)]
    [InlineData(4, -1, 2)]
    public void SeekClampsToAvailableRange(int position, int direction, int expected)
    {
        Assert.Equal(TimeSpan.FromSeconds(expected), MediaNavigation.SeekPosition(
            TimeSpan.FromSeconds(position), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(20), direction));
    }
}
