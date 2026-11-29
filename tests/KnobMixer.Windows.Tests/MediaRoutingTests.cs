using KnobMixer.Core;
using KnobMixer.Windows;
using Xunit;

namespace KnobMixer.Windows.Tests;

public sealed class MediaRoutingTests
{
    [Theory]
    [InlineData("ЯНДЕКС МУЗЫКА.EXE", "ru.yandex.desktop.music", true)]
    [InlineData("MSEDGE.EXE", "MSEdge", true)]
    [InlineData("CHROME.EXE", "MSEdge", false)]
    [InlineData("Player.exe", @"C:\Program Files\Player\player.exe", true)]
    [InlineData("Player.exe", "OtherPlayer.exe", false)]
    public void MatchesOnlyTheSelectedPlayer(string application, string source, bool expected)
        => Assert.Equal(expected, YandexMediaController.MatchesSource(application, source));
    private sealed class Recorder : IMediaController
    {
        public List<MediaCommand> Commands { get; } = [];
        public void Request(MediaCommand command) => Commands.Add(command);
    }

    [Fact]
    public void MediaCommandsDoNotDependOnSelectedVolumeApplication()
    {
        using var controller = new AudioController(new() { Enabled = false, TargetMode = VolumeTargetMode.Application, FocusedApplicationKey = "CHROME.EXE" });
        var recorder = new Recorder();
        var coordinator = new ControlCoordinator(controller, recorder);
        Assert.True(coordinator.Dispatch(new(ControlInputKind.NextTrack)));
        Assert.True(coordinator.Dispatch(new(ControlInputKind.PreviousTrack)));
        Assert.True(coordinator.Dispatch(new(ControlInputKind.TogglePlayback)));
        Assert.True(coordinator.Dispatch(new(ControlInputKind.PausePlayback)));
        Assert.Equal(new[] { MediaCommand.Next, MediaCommand.Previous, MediaCommand.TogglePlayback, MediaCommand.Pause }, recorder.Commands);
    }

    [Fact]
    public void MissingMediaProviderNeverFallsBackToSystemPlayback()
    {
        using var controller = new AudioController(new() { Enabled = false });
        Assert.False(new ControlCoordinator(controller).Dispatch(new(ControlInputKind.TogglePlayback)));
    }
}
