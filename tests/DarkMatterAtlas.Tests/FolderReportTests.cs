using DarkMatterAtlas.Core;

namespace DarkMatterAtlas.Tests;

public sealed class FolderReportTests : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("AtlasFilter-");

    private string Add(string name, int length)
    {
        var path = Path.Combine(root.FullName, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[length]);
        return path;
    }

    private Task<StorageItem> Scan() => StorageScanner.ScanAsync(new LocalStorage(root.FullName), true);

    [Theory]
    [InlineData("film.Mp4", FileKind.Video)]
    [InlineData("song.flac", FileKind.Audio)]
    [InlineData("phone.HEIC", FileKind.Pictures)]
    [InlineData("tax.return.PDF", FileKind.Documents)]
    [InlineData("photos.Zip", FileKind.Archives)]
    [InlineData("dump.tar.gz", FileKind.Archives)]
    [InlineData("my folder.atlas.7z", FileKind.Archives)]
    [InlineData("setup.msi", FileKind.Installers)]
    [InlineData("disk.vhdx", FileKind.DiskImages)]
    [InlineData("backup.BAK", FileKind.Databases)]
    [InlineData("script.sql", FileKind.Code)]
    [InlineData("error.log", FileKind.Logs)]
    [InlineData("unfinished.part", FileKind.Temporary)]
    [InlineData("README", FileKind.Other)]
    [InlineData("image.jpg.unknown", FileKind.Other)]
    public void ClassifiesByFinalExtension(string name, FileKind expected) =>
        Assert.Equal(expected, FileFilter.Classify(name));

    [Fact]
    public async Task RankingAndChartTotalsUseMatchingBytesOnly()
    {
        Add("huge/video.mp4", 1000);
        Add("huge/docs/tiny.pdf", 2);
        Add("small/big.docx", 32);
        Add("a.pdf", 8);
        Add("wrong.zip/nothing.mkv", 64);
        var scan = await Scan();
        var docs = new FileFilter([FileKind.Documents]);
        var view = FolderReport.Build(scan, Listing.Contents, docs, true);
        Assert.Equal(new Usage(42, 3, 3), view.Total);
        Assert.Equal(new[] { "small", "a.pdf", "huge" }, view.Items.Select(x => x.Name));
        Assert.Equal(42, view.Items.Sum(x => view.ForItem(x).Bytes));
        Assert.Equal(1064, view.ForType(FileKind.Video).Bytes);
        Assert.False(view.IncludesWholeItem(view.Items[^1]));
        Assert.True(view.IncludesWholeItem(view.Items[0]));
        Assert.Equal(1106, scan.Bytes);
        Assert.Equal(1002, view.Items[^1].Bytes);

        var folders = FolderReport.Build(scan, Listing.Folders, docs, true);
        Assert.Equal(new[] { "small", "huge" }, folders.Items.Select(x => x.Name));
        Assert.Equal(view.Total, folders.Total);
        var files = FolderReport.Build(scan, Listing.Files, docs, true);
        Assert.Equal(new[] { "big.docx", "a.pdf", "tiny.pdf" }, files.Items.Select(x => x.Name));
        Assert.Equal(view.Total, files.Total);
    }

    [Fact]
    public async Task MultiSelectAndCustomExtensionsFormAUnionWithoutDoubleCounting()
    {
        Add("track.ogg", 9);
        Add("movie.mov", 11);
        Add("archive.tar.GZ", 12);
        Add("other.gz", 5);
        Add("misc.RAWDATA", 0);
        var scan = await Scan();
        var filter = new FileFilter([FileKind.Video, FileKind.Audio], "*.MOV, tar.gz; .rawdata RAWDATA");
        var view = FolderReport.Build(scan, Listing.Files, filter, true);
        Assert.Equal(3, filter.Extensions.Count);
        Assert.Equal(new Usage(32, 4), view.Total);
        Assert.Equal(4, view.Items.Count);
        Assert.DoesNotContain(view.Items, item => item.Name == "other.gz");
        Assert.Throws<ArgumentException>(() => new FileFilter([], "*.zip, ../path"));
    }

    [Fact]
    public async Task HiddenEntriesAreIncludedUnlessExplicitlyHiddenAndCloudIsStillSkipped()
    {
        Add(".hidden/picture.jpg", 4);
        Add("data/.hidden.zip", 17);
        Add("data/visible.zip", 6);
        Add("OneDrive/picture.jpg", 900);
        var scan = await Scan();
        var all = FolderReport.Build(scan, Listing.Contents, FileFilter.All, true);
        Assert.Equal(new Usage(27, 3, 2), all.Total);
        Assert.Equal(1, scan.Skipped);
        Assert.Contains(all.Items, child => child.Name == ".hidden" && child.IsHidden);
        var visible = FolderReport.Build(scan, Listing.Contents, FileFilter.All, false);
        Assert.Equal(new Usage(6, 1, 1), visible.Total);
        Assert.False(visible.IncludesWholeItem(Assert.Single(visible.Items)));
        var archives = FolderReport.Build(scan, Listing.Files, new FileFilter([FileKind.Archives]), false);
        Assert.Equal("visible.zip", Assert.Single(archives.Items).Name);
        Assert.Equal(0, archives.ForType(FileKind.Pictures).Files);
        Assert.Equal(27, scan.Bytes);
    }

    [Fact]
    public async Task WindowsHiddenAndSystemAttributesDoNotPreventScanning()
    {
        if (!OperatingSystem.IsWindows()) return;
        var file = Add("system.txt", 7);
        var nested = Add("private/movie.mp4", 14);
        File.SetAttributes(file, FileAttributes.Hidden | FileAttributes.System);
        File.SetAttributes(Path.GetDirectoryName(nested)!, FileAttributes.Hidden);
        var scan = await Scan();
        Assert.Equal(21, scan.Bytes);
        Assert.All(scan.Children, child => Assert.True(child.IsHidden));
        Assert.Empty(FolderReport.Build(scan, Listing.Files, FileFilter.All, false).Items);
    }

    [Fact]
    public async Task UnfilteredViewsCanCountTypesLaterWithoutRereadingStorage()
    {
        Add("clip.mp4", 20);
        Add("folder/subfolder/notes.txt", 8);
        var hidden = Add(".private/clip.mp4", 15);
        Add("OneDrive/cloud.mp4", 999);
        var scan = await Scan();
        File.Delete(hidden);
        foreach (var view in new[] { Listing.Contents, Listing.Folders })
        {
            var report = FolderReport.Build(scan, view, FileFilter.All, true);
            Assert.Equal(new Usage(43, 3, 3), report.Total);
            Assert.Equal(view == Listing.Contents ? 3 : 2, report.Items.Count);
            await Task.WhenAll(report.PrepareTypesAsync(), report.PrepareTypesAsync());
            Assert.Equal(new Usage(35, 2), report.ForType(FileKind.Video));
            Assert.Equal(new Usage(8, 1), report.ForType(FileKind.Documents));
            Assert.True(report.PrepareTypesAsync().IsCompletedSuccessfully);
        }
        var nested = scan.Children.Single(item => item.Name == "folder");
        var subview = FolderReport.Build(nested, Listing.Contents, FileFilter.All, true);
        Assert.Equal(0, subview.ForType(FileKind.Video).Files);
        Assert.Equal(8, subview.ForType(FileKind.Documents).Bytes);
    }

    [Fact]
    public async Task ZeroByteMatchesAreVisibleAndChangesNeedNoDiskAccess()
    {
        var path = Add("nested/empty.zip", 0);
        var scan = await Scan();
        File.Delete(path);
        var result = FolderReport.Build(scan, Listing.Contents, new FileFilter([], "zip"), true);
        Assert.Equal("nested", Assert.Single(result.Items).Name);
        Assert.Equal(1, result.Total.Files);
        var empty = FolderReport.Build(scan, Listing.Contents, new FileFilter([FileKind.Video]), true);
        Assert.Empty(empty.Items);
        Assert.Equal(0, empty.Total.Files);
        Assert.Throws<OperationCanceledException>(() =>
            FolderReport.Build(scan, Listing.Files, FileFilter.All, true, new CancellationToken(true)));
    }

    [Fact]
    public async Task Top100RanksTheWholeScanAndKeepsTheFullTotals()
    {
        for (int i = 1; i <= 125; i++) Add($"group{i % 5}/level/file{i}.pdf", i);
        var biggest = Add("first.pdf", 500);
        var scan = await Scan();
        File.Delete(biggest);
        var top = FolderReport.Build(scan, Listing.Top100, FileFilter.All, true);
        Assert.Equal(100, top.Items.Count);
        Assert.Equal(biggest, top.Items[0].Path);
        Assert.Equal(Enumerable.Range(27, 99).Reverse().Select(i => (long)i), top.Items.Skip(1).Select(i => i.Bytes));
        Assert.All(top.Items, item => Assert.False(item.IsFolder));
        Assert.Equal(new Usage(8375, 126, 10), top.Total);
        Assert.Equal(new Usage(8375, 126), top.ForType(FileKind.Documents));
        var all = FolderReport.Build(scan, Listing.Files, FileFilter.All, true);
        Assert.Equal(126, all.Items.Count);
        Assert.Equal(all.Items.Take(100), top.Items);
    }

    [Fact]
    public async Task Top100BreaksCutoffTiesByNameThenPath()
    {
        for (int i = 0; i < 98; i++) Add($"large{i}.zip", 2);
        Add("z/same.zip", 1);
        var winner = Add(Path.Combine("a", "same.zip"), 1);
        Add("first.zip", 1);
        Add("excluded.pdf", 500);
        var top = FolderReport.Build(await Scan(), Listing.Top100, new FileFilter([], ".zip"), true);
        Assert.Equal(100, top.Items.Count);
        Assert.Equal("first.zip", top.Items[^2].Name);
        Assert.Equal(winner, top.Items[^1].Path);
        Assert.Equal(new Usage(199, 101, 2), top.Total);
        Assert.Equal(500, top.ForType(FileKind.Documents).Bytes);
    }

    [Fact]
    public async Task Top100RespectsTheCurrentSubtreeHiddenSettingsAndCancellation()
    {
        Add("outside.mp4", 500);
        Add("chosen/.private/hidden.mp4", 200);
        Add("chosen/data.zip", 100);
        Add("chosen/deep/clip.mp4", 30);
        Add("chosen/empty.mp4", 0);
        var folder = (await Scan()).Children.Single(x => x.IsFolder);
        var video = new FileFilter([FileKind.Video]);
        var shown = FolderReport.Build(folder, Listing.Top100, video, true);
        Assert.Equal(new long[] { 200, 30, 0 }, shown.Items.Select(x => x.Bytes));
        var visible = FolderReport.Build(folder, Listing.Top100, video, false);
        Assert.Equal(new[] { "clip.mp4", "empty.mp4" }, visible.Items.Select(x => x.Name));
        Assert.Equal(new Usage(30, 2, 1), visible.Total);
        Assert.Empty(FolderReport.Build(folder, Listing.Top100, new FileFilter([FileKind.Audio]), true).Items);
        Assert.Throws<OperationCanceledException>(() =>
            FolderReport.Build(folder, Listing.Top100, video, true, new CancellationToken(true)));
    }

    public void Dispose() => root.Delete(true);
}
