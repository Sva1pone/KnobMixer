using KnobMixer.Core;
using Xunit;

namespace KnobMixer.Core.Tests;

public sealed class OverlayEventAndDragTests
{
    [Theory]
    [InlineData(MediaFeedbackOrigin.Automatic, true, false)]
    [InlineData(MediaFeedbackOrigin.Manual, true, true)]
    [InlineData(MediaFeedbackOrigin.Automatic, false, true)]
    [InlineData(MediaFeedbackOrigin.Manual, false, true)]
    public void AutomaticTrackPreferenceKeepsManualCommandsVisible(MediaFeedbackOrigin origin, bool trackChanged, bool expected)
    {
        var feedback = new MediaFeedback(null, null, new("Track", "Artist", "", true), "", TrackChanged: trackChanged, Origin: origin);
        Assert.Equal(expected, OverlayEventPolicy.ShouldDisplayMedia(true, new() { ShowAutomaticTrackChanges = false }, feedback));
    }

    [Fact]
    public void DisabledOverlaySuppressesEveryMediaEvent()
        => Assert.False(OverlayEventPolicy.ShouldDisplayMedia(false, new(), new(MediaCommand.Next, null, null, "")));

    [Fact]
    public void EnabledAutomaticPreferenceShowsNaturalTrackChanges()
        => Assert.True(OverlayEventPolicy.ShouldDisplayMedia(true, new(), new(null, null, null, "", TrackChanged: true, Origin: MediaFeedbackOrigin.Automatic)));

    [Theory]
    [InlineData(OverlayAnchor.TopLeft, 1)]
    [InlineData(OverlayAnchor.Center, 1.5)]
    [InlineData(OverlayAnchor.BottomRight, 2)]
    [InlineData(OverlayAnchor.TopCenter, 1.25)]
    public void DragOffsetsRoundTripAcrossDpiAndMonitorOrigins(OverlayAnchor anchor, double dpi)
    {
        var settings = new OverlaySettings { Anchor = anchor, OffsetX = 0, OffsetY = 0 };
        var origin = OverlayPlacement.Calculate(-1920, 100, 1920, 1080, 320, 150, settings, dpi);
        var desiredX = Math.Clamp(origin.X + 15 * dpi, -1920, -320);
        var desiredY = Math.Clamp(origin.Y - 25 * dpi, 100, 1030);
        var offset = OverlayPlacement.OffsetsForPosition(desiredX, desiredY, -1920, 100, 1920, 1080, 320, 150, settings, dpi);
        var position = OverlayPlacement.Calculate(-1920, 100, 1920, 1080, 320, 150, settings with { OffsetX = offset.X, OffsetY = offset.Y }, dpi);
        Assert.InRange(Math.Abs(position.X - desiredX), 0, dpi / 2 + .01);
        Assert.InRange(Math.Abs(position.Y - desiredY), 0, dpi / 2 + .01);
    }
}
