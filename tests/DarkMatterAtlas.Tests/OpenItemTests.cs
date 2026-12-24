using DarkMatterAtlas.Core;

namespace DarkMatterAtlas.Tests;

public sealed class OpenItemTests : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("AtlasOpen-");

    [Fact]
    public async Task CanOpenTheRootAndFoldersWithSkippedChildren()
    {
        var folder = root.CreateSubdirectory("Reports & charts");
        folder.CreateSubdirectory("OneDrive");
        var scan = await StorageScanner.ScanAsync(new LocalStorage(root.FullName), true);
        var selected = Assert.Single(scan.Children);
        Assert.Equal(1, selected.Skipped);
        LocalStorage.CheckForOpen(scan, true);
        LocalStorage.CheckForOpen(selected, true);
    }

    [Fact]
    public async Task RejectsMissingFilesAndPathsReplacedWithFolders()
    {
        var path = Path.Combine(root.FullName, "work #1 (copy).txt");
        await File.WriteAllTextAsync(path, "Test");
        var scan = await StorageScanner.ScanAsync(new LocalStorage(root.FullName), true);
        var selected = Assert.Single(scan.Children);
        LocalStorage.CheckForOpen(selected, true);
        File.Delete(path);
        Assert.ThrowsAny<IOException>(() => LocalStorage.CheckForOpen(selected, true));
        Directory.CreateDirectory(path);
        Assert.Throws<IOException>(() => LocalStorage.CheckForOpen(selected, true));
    }

    [Fact]
    public async Task RechecksCloudFilterBeforeOpening()
    {
        var folder = root.CreateSubdirectory("OneDrive");
        await File.WriteAllTextAsync(Path.Combine(folder.FullName, "cloud.txt"), "Test");
        var scan = await StorageScanner.ScanAsync(new LocalStorage(root.FullName), false);
        var selected = Assert.Single(Assert.Single(scan.Children).Children);
        Assert.Throws<IOException>(() => LocalStorage.CheckForOpen(selected, true));
        LocalStorage.CheckForOpen(selected, false);
    }

    public void Dispose() => root.Delete(true);
}
