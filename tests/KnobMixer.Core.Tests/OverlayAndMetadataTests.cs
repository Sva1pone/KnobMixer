using KnobMixer.Core;
using Xunit;

namespace KnobMixer.Core.Tests;

public sealed class OverlayAndMetadataTests
{
    [Theory]
    [InlineData(OverlayAnchor.TopLeft, 20, 20)]
    [InlineData(OverlayAnchor.TopCenter, 800, 20)]
    [InlineData(OverlayAnchor.TopRight, 1580, 20)]
    [InlineData(OverlayAnchor.CenterLeft, 20, 440)]
    [InlineData(OverlayAnchor.Center, 800, 440)]
    [InlineData(OverlayAnchor.CenterRight, 1580, 440)]
    [InlineData(OverlayAnchor.BottomLeft, 20, 860)]
    [InlineData(OverlayAnchor.BottomCenter, 800, 860)]
    [InlineData(OverlayAnchor.BottomRight, 1580, 860)]
    public void PlacesOverlayAtTheSelectedAnchor(OverlayAnchor anchor, double x, double y)
        => Assert.Equal((x, y), OverlayPlacement.Calculate(0, 0, 1920, 1080, 320, 200, new() { Anchor = anchor }));

    [Fact]
    public void PlacementAccountsForMonitorOriginAndDpi()
        => Assert.Equal((-1875d, 145d), OverlayPlacement.Calculate(-1920, 100, 1920, 1080, 320, 200,
            new() { Anchor = OverlayAnchor.TopLeft, OffsetX = 10, OffsetY = 10 }, 1.5));

    [Fact]
    public void OffsetsCannotMoveOverlayOutsideWorkArea()
        => Assert.Equal((0d, 880d), OverlayPlacement.Calculate(0, 0, 1920, 1080, 320, 200,
            new() { OffsetX = -3000, OffsetY = 3000 }));

    [Fact]
    public void OversizedOverlayHasAStableOrigin()
        => Assert.Equal((100d, 200d), OverlayPlacement.Calculate(100, 200, 200, 100, 320, 200, new()));

    [Fact]
    public void InvalidAppearanceSettingsAreNormalized()
    {
        var settings = new OverlaySettings { Width = 0, ScalePercent = 900, OpacityPercent = 0,
            VolumeSeconds = double.NaN, TrackSeconds = double.PositiveInfinity, Anchor = (OverlayAnchor)99 }.Normalize();
        Assert.Equal(220, settings.Width); Assert.Equal(160, settings.ScalePercent); Assert.Equal(50, settings.OpacityPercent);
        Assert.Equal(1.4, settings.VolumeSeconds); Assert.Equal(4, settings.TrackSeconds); Assert.Equal(OverlayAnchor.BottomCenter, settings.Anchor);
    }

    [Fact]
    public void MissingTitleKeepsLastKnownTrackDuringMetadataTransition()
    {
        var previous = new MediaTrack("Track", "Artist", "Album", true, [1, 2, 3]);
        var pending = MediaMetadata.Merge(previous, new("", "", "", false));
        Assert.Equal(previous.Identity, pending.Identity); Assert.Equal(previous.Artwork, pending.Artwork);
        Assert.True(pending.MetadataPending); Assert.False(pending.Playing);
        var next = MediaMetadata.Merge(pending, new("Next", "Other artist", "Other album", true));
        Assert.Equal("Next", next.Title); Assert.False(next.MetadataPending); Assert.Null(next.Artwork);
    }

    [Fact]
    public void IncompleteRefreshDoesNotEraseArtistOrAlbum()
    {
        var previous = new MediaTrack("Track", "Artist", "Album", true);
        var refresh = MediaMetadata.Merge(previous, new("Track", "", "", true));
        Assert.Equal("Artist", refresh.Artist); Assert.Equal("Album", refresh.Album);
    }

    [Fact]
    public void FirstEmptyMetadataRemainsPendingUntilTitleArrives()
    {
        var empty = MediaMetadata.Merge(null, new("", "", "", true));
        Assert.False(empty.HasTitle); Assert.True(empty.MetadataPending);
        Assert.True(MediaMetadata.Merge(empty, new("Track", "Artist", "", true)).HasTitle);
    }

    [Fact]
    public void SwitchConfirmationWaitsThroughStaleAndMissingMetadata()
    {
        var before = new MediaTrack("Old track", "Artist", "Album", true);
        Assert.False(MediaMetadata.ConfirmsChange(before, before with { Position = TimeSpan.FromSeconds(1) }));
        Assert.False(MediaMetadata.ConfirmsChange(before, before with { Artist = "", Album = "" }));
        Assert.False(MediaMetadata.ConfirmsChange(before, MediaMetadata.Merge(before, new("", "", "", true))));
        Assert.True(MediaMetadata.ConfirmsChange(before, new("New track", "", "", true)));
    }

    [Fact]
    public void SameTitleWithDifferentArtistDoesNotReuseArtwork()
    {
        var before = new MediaTrack("Track", "Artist", "Album", true, [1]);
        var after = new MediaTrack("Track", "Different artist", "", true);
        Assert.True(MediaMetadata.ConfirmsChange(before, after));
        Assert.Equal(after, MediaMetadata.Merge(before, after));
    }

    [Fact]
    public void LateDetailsMatchOnlyTheSameTrackAndSource()
    {
        var shown = new MediaTrack("Track", "Artist", "", true, SourceId: "Player.One");
        Assert.True(MediaMetadata.MatchesDetails(shown, shown with { Album = "Album", Artwork = [1] }));
        Assert.False(MediaMetadata.MatchesDetails(shown, shown with { SourceId = "Player.Two" }));
        Assert.False(MediaMetadata.MatchesDetails(shown, shown with { Title = "Next track" }));
        Assert.False(MediaMetadata.MatchesDetails(shown, shown with { Artist = "Other artist" }));
    }
}
