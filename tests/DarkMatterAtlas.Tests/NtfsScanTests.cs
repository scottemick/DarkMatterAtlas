using DarkMatterAtlas.Core;
using System.Runtime.InteropServices;

namespace DarkMatterAtlas.Tests;

public sealed class NtfsScanTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("AtlasLinks-").FullName;
    private bool Supported => OperatingSystem.IsWindows() && new DriveInfo(Path.GetPathRoot(root)!).DriveFormat == "NTFS";

    [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLinkW(string name, string existing, nint security);

    private string Add(string relative, int bytes)
    {
        string path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[bytes]);
        return path;
    }

    private void Link(string relative, string source)
    {
        string target = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        Assert.True(CreateHardLinkW(@"\\?\" + Path.GetFullPath(target), @"\\?\" + Path.GetFullPath(source), 0),
            $"Hard link failed: {Marshal.GetLastPInvokeError()}");
    }

    [Fact]
    public async Task LinkedNamesCountOnceAcrossViewsAndOnRefresh()
    {
        if (!Supported) return;
        string source = Add("z/video.mp4", 1048576);
        Link("a/video.mp4", source);
        Link("a/extra-name.mp4", source);
        Link(".h/v.mp4", source);
        Add("b/video.mp4", 1048576);
        var storage = new LocalStorage(root);
        for (int i = 0; i < 4; i++)
        {
            var tree = await StorageScanner.ScanAsync(storage, i % 2 == 0);
            Assert.Equal(2, tree.Files);
            Assert.Equal(2097152, tree.Bytes);
            Assert.Equal(3, tree.ExtraLinks);
            Assert.Equal(0, tree.Skipped);
            var winner = Assert.Single(tree.Walk(), item => item.HasOtherNames);
            Assert.Equal(Path.Combine(root, "a", "video.mp4"), winner.Path);
            foreach (var mode in Enum.GetValues<Listing>())
            {
                var report = FolderReport.Build(tree, mode, FileFilter.All, true);
                Assert.Equal(tree.Bytes, report.Total.Bytes);
                Assert.Equal(tree.Files, report.Total.Files);
                Assert.Equal(tree.Bytes, report.ForType(FileKind.Video).Bytes);
                Assert.Equal(tree.Bytes, report.Items.Sum(item => item.Bytes));
            }
            var top = FolderReport.Build(tree, Listing.Top100, new FileFilter([], ".mp4"), false);
            Assert.Equal(2, top.Items.Count);
            Assert.Equal(tree.Bytes, top.Total.Bytes);
            var omitted = tree.Children.Single(x => x.Name == "z");
            Assert.Throws<IOException>(() => FileActions.Delete(omitted, true));
            Assert.True(File.Exists(source));
            FileActions.Validate(winner, true);
        }
        var direct = await StorageScanner.ScanAsync(new LocalStorage(Path.GetDirectoryName(source)!), true);
        Assert.Equal(1048576, direct.Bytes);
        Assert.Equal(0, direct.Skipped);
        Assert.Equal(1, direct.Files);
    }

    [Fact]
    public async Task FiltersPrecedeIdentityAndParallelScansDoNotShareState()
    {
        if (!Supported) return;
        string path = Add("OneDrive/a.bin", 30);
        Link("local/deeper/name.bin", path);
        Link("local/empty-alias", Add("empty", 0));
        var storage = new LocalStorage(root);
        var results = await Task.WhenAll(StorageScanner.ScanAsync(storage, true), StorageScanner.ScanAsync(storage, false));
        Assert.All(results, tree => { Assert.Equal(30, tree.Bytes); Assert.Equal(2, tree.Files); });
        Assert.Equal(1, results[0].ExtraLinks);
        Assert.Equal(2, results[1].ExtraLinks);
        Assert.Contains(results[0].Walk(), file => file.Name == "name.bin");
        Assert.Contains(results[1].Walk(), file => file.Name == "a.bin");
    }

    [Fact]
    public async Task LargeDirectoryHandlesMultipleBatchesAndLongUnicodePaths()
    {
        if (!Supported) return;
        string folder = string.Join("/", Enumerable.Repeat(new string('x', 72), 4));
        for (int i = 0; i < 600; i++) Add($"{folder}/photo-{i}-☀.png", i);
        Link("short.png", Path.Combine(root, folder, "photo-599-☀.png"));
        var progress = new Counts();
        var result = await StorageScanner.ScanAsync(new LocalStorage(root), false, progress);
        Assert.Equal(600, result.Files);
        Assert.Equal(179700, result.Bytes);
        Assert.Equal(1, result.ExtraLinks);
        Assert.Equal("short.png", Assert.Single(result.Children, x => x.HasOtherNames).Name);
        Assert.Equal(new ScanProgress(result.Bytes, result.Files, result.Folders, result.Skipped), progress.Last);
    }

    private sealed class Counts : IProgress<ScanProgress>
    {
        public ScanProgress Last { get; private set; }
        public void Report(ScanProgress value) => Last = value;
    }

    public void Dispose() => Directory.Delete(root, recursive: true);
}
