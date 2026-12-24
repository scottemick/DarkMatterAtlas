using DarkMatterAtlas.Core;

namespace DarkMatterAtlas.Tests;

public sealed class PhotoReportTests
{
    private static PhotoItem Item(string id, long? bytes, bool video = false, bool live = false) =>
        new(id, video ? "movie.mov" : "IMG_001.HEIC", video, live, bytes, null, 0, 0, 0);

    [Fact]
    public void LiveAndPairedOriginalsAreCountedOnce()
    {
        var live = Item("live", PhotoItem.OriginalBytes(3, true, 7), live: true);
        var raw = Item("raw", PhotoItem.OriginalBytes(15, false, null, 5));
        var clip = Item("clip", PhotoItem.OriginalBytes(50, false, null), video: true);
        var reports = PhotoReport.Build([raw, clip, live]);
        Assert.Equal(80, reports[(int)PhotoKind.All].Bytes);
        Assert.Equal(new[] { clip, raw, live }, reports[(int)PhotoKind.All].Items);
        Assert.Equal(30, reports[(int)PhotoKind.Photos].Bytes);
        Assert.Equal(clip, Assert.Single(reports[(int)PhotoKind.Videos].Items));
    }

    [Fact]
    public void UnavailableResourcesAreNeverZeroByteOrPartialMeasurements()
    {
        Assert.Null(PhotoItem.OriginalBytes(null, false, null));
        Assert.Null(PhotoItem.OriginalBytes(1, false, null, null));
        Assert.Null(PhotoItem.OriginalBytes(2, true, null));
        Assert.Null(PhotoItem.OriginalBytes(2, true, -1));
        var result = PhotoReport.Build([Item("unknown", null), Item("zero", 0), Item("large", 90)])[0];
        Assert.Equal(new[] { "large", "zero", "unknown" }, result.Items.Select(i => i.Id));
        Assert.Equal(90, result.Bytes);
        Assert.Equal(1, result.Unavailable);
        Assert.Equal(2, result.TopCount);
    }

    [Fact]
    public void Top100UsesTheActiveCategoryAndStableTies()
    {
        var clips = Enumerable.Range(1, 120).Select(i => Item($"v{i:000}", i * 1_000_000_000L, true));
        var photos = Enumerable.Range(1, 105).Reverse().Select(i => Item($"p{i:000}", 100));
        var reports = PhotoReport.Build(clips.Concat(photos));
        var images = reports[(int)PhotoKind.Photos];
        Assert.Equal(100, images.TopCount);
        Assert.Equal("p100", images.Items[99].Id);
        Assert.Equal(10_000, images.TopBytes);
        Assert.Equal(10_500, images.Bytes);
        Assert.Equal(7_050_000_000_000L, reports[(int)PhotoKind.Videos].TopBytes);
        Assert.Equal(reports[(int)PhotoKind.Videos].TopBytes, reports[(int)PhotoKind.All].TopBytes);
    }

    [Fact]
    public void EmptyAndCancelledScansAreHandled()
    {
        Assert.All(PhotoReport.Build([]), x => { Assert.Empty(x.Items); Assert.Equal(0, x.TopCount); });
        Assert.Throws<OperationCanceledException>(() => PhotoReport.Build([], new CancellationToken(true)));
    }
}
