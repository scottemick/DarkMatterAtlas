using System.Diagnostics;
using DarkMatterAtlas.Core;
using SharpCompress.Archives.SevenZip;

namespace DarkMatterAtlas.Tests;

public sealed class StorageTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("AtlasTests-").FullName;

    private string Add(string name, int length = 32)
    {
        string path = Path.Combine(root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[length]);
        return path;
    }

    private Task<StorageItem> Scan(bool ignoreCloud = true) =>
        StorageScanner.ScanAsync(new LocalStorage(root), ignoreCloud);

    // SE 12-24-26 Reproduce the Ubuntu root scan on every test host without touching system files.
    private Task<StorageItem> ScanLinux(string folder, bool ignoreCloud, params string[] mounts) =>
        StorageScanner.ScanAsync(new LocalStorage(Path.Combine(root, folder), null,
            linuxLayout: new LinuxVolumeLayout(root, mounts.Select(m => Path.Combine(root, m)))), ignoreCloud);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LinuxRootOmitsVirtualFilesFromTotalsAndTop100WithoutAMountTable(bool ignoreCloud)
    {
        Add("proc/kcore", 900);
        Add("sys/devices/item", 800);
        Add("dev/shm/item", 700);
        Add("run/user/item", 600);
        Add("home/me/proc/data", 42);
        Add("process.log", 9);
        var result = await ScanLinux("", ignoreCloud);
        Assert.Equal(51, result.Bytes);
        Assert.Equal(2, result.Files);
        Assert.Equal(4, result.Skipped);
        Assert.Throws<IOException>(() => FileActions.RequireComplete(result));
        var top = FolderReport.Build(result, Listing.Top100, FileFilter.All, true);
        Assert.Equal(["data", "process.log"], top.Items.Select(i => i.Name).ToArray());
    }

    [Fact]
    public async Task LinuxMountsSkipExpandedSnapsAndFileBindsButAllowDirectVolumeScans()
    {
        Add("snap/app/42/bin/app", 700);
        Add("var/lib/snapd/snaps/app.snap", 250);
        Add("media/My Disk/file", 300);
        Add("media/My Disk/second/file", 400);
        Add("etc/bind", 500);
        Add("etc/bind-other", 10);
        string[] mounts = ["", "snap/app/42", "media/My Disk/", "media/My Disk/second", "etc/bind"];
        var result = await ScanLinux("", false, mounts);
        Assert.Equal(260, result.Bytes);
        Assert.Equal(3, result.Skipped);
        Assert.Equal(300, (await ScanLinux("media/My Disk", false, mounts)).Bytes);
        Assert.Equal(700, (await ScanLinux("snap/app/42", true, mounts)).Bytes);
        Assert.Equal(700, (await ScanLinux("media", true)).Bytes);
    }

    [Theory]
    [InlineData("proc")]
    [InlineData("proc/1")]
    [InlineData("dev/shm")]
    [InlineData("sys/kernel")]
    public async Task LinuxDirectVirtualScansAreRejected(string folder)
    {
        Add(folder + "/entry");
        var error = await Assert.ThrowsAsync<IOException>(() => ScanLinux(folder, false));
        Assert.Contains("virtual files", error.Message);
    }

    [Fact]
    public async Task LinuxNativeScanRejectsProc()
    {
        if (!OperatingSystem.IsLinux() || OperatingSystem.IsAndroid()) return;
        var error = await Assert.ThrowsAsync<IOException>(() =>
            StorageScanner.ScanAsync(new LocalStorage("/proc/self"), false));
        Assert.Contains("virtual files", error.Message);
    }

    // SE 12-24-26 Model both paths on a temporary volume so the Mac regressions also run on Windows.
    private const string Data = "System/Volumes/Data";
    private static readonly string[] Firmlinks = ["/Users\tUsers", "/Applications\tApplications",
        "/System/Library/Caches\tSystem/Library/Caches", "/Volumes\tVolumes", "/usr/local\tusr/local"];

    private Task<StorageItem> ScanMac(string folder = "", bool ignoreCloud = true) =>
        StorageScanner.ScanAsync(new LocalStorage(Path.Combine(root, folder), root, Firmlinks), ignoreCloud);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MacRootRanksCanonicalFilesOnceAndKeepsUniqueData(bool ignoreCloud)
    {
        foreach (var prefix in new[] { "", Data + "/" })
        {
            Add(prefix + "Users/Shared/large.mov", 900);
            Add(prefix + "Applications/tool", 70);
            Add(prefix + "System/Library/Caches/entry", 20);
            Add(prefix + "usr/local/bin/item", 10);
        }
        Add(Data + "/.unique/store", 8);
        Add(Data + "/Users-old/large.mov", 900);
        var result = await ScanMac(ignoreCloud: ignoreCloud);
        Assert.Equal(1908, result.Bytes);
        Assert.Equal(6, result.Files);
        Assert.Equal(4, result.Skipped);
        var users = result.Children.Single(x => x.Name == "Users");
        Assert.Equal(900, users.Bytes);
        var system = result.Children.Single(x => x.Name == "System");
        Assert.Throws<IOException>(() => FileActions.RequireComplete(system));
        foreach (var view in Enum.GetValues<Listing>())
        {
            var report = FolderReport.Build(result, view, FileFilter.All, true);
            Assert.Equal(1908, report.Total.Bytes);
            Assert.Equal(6, report.Total.Files);
            Assert.Equal(1800, report.ForType(FileKind.Video).Bytes);
        }
        var top = FolderReport.Build(result, Listing.Top100, new FileFilter([], ".mov"), false);
        Assert.Equal(2, top.Items.Count);
        Assert.Contains(top.Items, f => f.Path == Path.Combine(users.Path, "Shared", "large.mov"));
        Assert.Equal(1800, top.Total.Bytes);
    }

    [Fact]
    public async Task MacDirectScansOnlyPruneWhenBothRoutesAreInScope()
    {
        Add("Users/file", 12);
        Add(Data + "/Users/file", 12);
        Add("System/Library/Caches/item", 5);
        Add(Data + "/System/Library/Caches/item", 5);
        Add(Data + "/Applications/only-on-data", 7);
        Assert.Equal(24, (await ScanMac()).Bytes);
        Assert.Equal(24, (await ScanMac("System")).Bytes);
        Assert.Equal(24, (await ScanMac(Data)).Bytes);
        Assert.Equal(12, (await ScanMac(Data + "/Users")).Bytes);
        Assert.Equal(12, (await ScanMac("Users")).Bytes);
        Assert.Equal(41, (await Scan()).Bytes);
    }

    [Fact]
    public async Task MacMountedDrivesAreSeparateFromTheStartupDisk()
    {
        Add("Volumes/External/movie", 1100);
        Add(Data + "/Volumes/External/movie", 1100);
        Add("Projects/Volumes/movie", 12);
        Assert.Equal(12, (await ScanMac()).Bytes);
        Assert.Equal(1100, (await ScanMac("Volumes/External")).Bytes);
        Assert.Equal(1100, (await ScanMac(Data + "/Volumes")).Bytes);
    }

    [Fact]
    public async Task TotalsMatchAcrossConcurrentDirectories()
    {
        for (int i = 0; i < 1000; i++) Add($"group{i % 20}/sub{i % 50}/{i}.bin", i);
        Add("empty", 0);
        var result = await Scan();
        Assert.Equal(499500, result.Bytes);
        Assert.Equal(1001, result.Files);
        Assert.Equal(120, result.Folders);
        Assert.Equal(0, result.Skipped);
        Assert.Equal(result.Bytes, result.Children.Sum(x => x.Bytes));
        Assert.Equal(1122, result.Walk().Count());
    }

    [Fact]
    public async Task CloudFoldersAreOptionalAndIncompleteParentsAreProtected()
    {
        Add("work/OneDrive - Team/sub/file", 100);
        Add("work/notes", 10);
        var result = await Scan();
        Assert.Equal(10, result.Bytes);
        Assert.Equal(1, result.Skipped);
        Assert.Throws<IOException>(() => FileActions.Delete(result.Children.Single(), true));
        Assert.Equal(110, (await Scan(false)).Bytes);
    }

    [Fact]
    public async Task RootInsideCloudFolderReportsTheFilterAndHonorsOptOut()
    {
        var folder = Path.GetDirectoryName(Add("OneDrive/local/report.txt", 42))!;
        var storage = new LocalStorage(folder);
        var error = await Assert.ThrowsAsync<IOException>(() => StorageScanner.ScanAsync(storage, true));
        Assert.Contains("Ignore cloud storage", error.Message);
        Assert.DoesNotContain("linked", error.Message);
        Assert.Equal(42, (await StorageScanner.ScanAsync(storage, false)).Bytes);
    }

    [Fact]
    public void AppleSystemLinkIsOutsideTheValidatedMobilePath()
    {
        var chain = new[] { "/var/mobile/Containers/Data/Application/ABC/Library",
            "/var/mobile/Containers/Data/Application/ABC", "/var/mobile/Containers/Data/Application",
            "/var/mobile/Containers/Data", "/var/mobile/Containers", "/var/mobile", "/var", "/" };
        Assert.Equal("/var/mobile", chain.First(path => LocalStorage.IsIosStorageBoundary(path, true)));
        Assert.DoesNotContain(chain, path => LocalStorage.IsIosStorageBoundary(path, false));
        Assert.True(LocalStorage.IsIosStorageBoundary("/private/var/mobile", true));
        Assert.False(LocalStorage.IsIosStorageBoundary("/var/mobile-backup", true));
        Assert.False(LocalStorage.IsIosStorageBoundary("/var/mobile/Documents/var/mobile", true));
        Assert.False(LocalStorage.IsIosStorageBoundary("/var", true));
    }

    [Fact]
    public async Task LinkedFoldersAreSkippedEvenWhenCloudFilteringIsOff()
    {
        var folder = Path.GetDirectoryName(Add("ordinary/report.txt", 42))!;
        var link = Path.Combine(root, "alias");
        try { Directory.CreateSymbolicLink(link, folder); }
        catch (UnauthorizedAccessException) when (OperatingSystem.IsWindows()) { return; }
        try
        {
            var result = await Scan(false);
            Assert.Equal(42, result.Bytes);
            Assert.Equal(1, result.Skipped);
            var error = await Assert.ThrowsAsync<IOException>(() =>
                StorageScanner.ScanAsync(new LocalStorage(link), false));
            Assert.Contains("linked", error.Message);
            Assert.DoesNotContain("cloud", error.Message);
        }
        finally { Directory.Delete(link); }
    }

    [Fact]
    public async Task CancelStopsScan()
    {
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            StorageScanner.ScanAsync(new LocalStorage(root), true, token: stop.Token));
    }

    [Fact]
    public async Task TrashAndRestoreDoNotOverwrite()
    {
        var path = Add("test.txt");
        var item = (await Scan()).Children.Single();
        string trash = FileActions.Trash(item, true);
        Assert.False(File.Exists(path));
        Assert.True(File.Exists(trash));
        var trashed = (await Scan()).Children.Single().Children.Single();
        Add("test.txt", 45);
        Assert.Throws<IOException>(() => FileActions.Move(trashed, root, true));
        Assert.Equal(45, new FileInfo(path).Length);
        File.Delete(path);
        FileActions.Move(trashed, root, true);
        Assert.Equal(32, new FileInfo(path).Length);
    }

    [Fact]
    public async Task ChangedSelectionAndScanRootCannotBeDeleted()
    {
        var path = Add("folder/file");
        var result = await Scan();
        File.AppendAllText(path, "new content");
        Assert.Throws<IOException>(() => FileActions.Delete(result, true));
        Assert.Throws<IOException>(() => FileActions.Delete(result.Children.Single(), true));
        Assert.True(File.Exists(path));
        FileActions.Delete((await Scan()).Children.Single(), true);
        Assert.Empty(Directory.EnumerateFileSystemEntries(root));
    }

    [Fact]
    public async Task ArchiveRoundTripsInIndependentReader()
    {
        var path = Add("photos/space data.bin", 100000);
        Add("photos/α/blank", 0);
        Directory.CreateDirectory(Path.Combine(root, "photos/empty"));
        var item = (await Scan()).Children.Single();
        var output = await FileActions.CompressAsync(item, true, default);
        Assert.True(File.Exists(path));
        Assert.True(new FileInfo(output).Length < 100000);
        using (var archive = SevenZipArchive.OpenArchive(output))
            Assert.Equal(2, archive.Entries.Count(e => !e.IsDirectory));
        await Assert.ThrowsAsync<IOException>(() => FileActions.CompressAsync(item, true, default));
        if (!OperatingSystem.IsWindows()) return;
        string extracted = Directory.CreateDirectory(Path.Combine(root, "extract")).FullName;
        using var process = Process.Start(new ProcessStartInfo("tar.exe")
        {
            ArgumentList = { "-xf", output, "-C", extracted }, UseShellExecute = false, CreateNoWindow = true
        })!;
        await process.WaitForExitAsync();
        Assert.Equal(0, process.ExitCode);
        Assert.Equal(File.ReadAllBytes(path), File.ReadAllBytes(Path.Combine(extracted, "photos/space data.bin")));
        Assert.True(Directory.Exists(Path.Combine(extracted, "photos/empty")));
    }

    [Fact]
    public async Task CompressedTrashRestoresOnlyAfterVerificationAndRefusesCollisions()
    {
        var path = Add("a/notes/file", 200000);
        Add("a/zero", 0);
        Directory.CreateDirectory(Path.Combine(root, "a", "empty"));
        var item = (await Scan()).Children.Single();
        var archive = await CompressedTrash.StoreAsync(item, true, default);
        Assert.False(File.Exists(path));
        Assert.True(new FileInfo(archive).Length < 200000);
        var stored = (await Scan()).Children.Single().Children.Single();
        var conflict = Add("a", 5);
        await Assert.ThrowsAsync<IOException>(() => CompressedTrash.RestoreAsync(stored, true, default));
        File.Delete(conflict);
        await CompressedTrash.RestoreAsync(stored, true, default);
        Assert.True(Directory.Exists(Path.Combine(root, "a", "empty")));
        Assert.Equal(200000, new FileInfo(path).Length);
        Assert.False(File.Exists(archive));
    }

    [Fact]
    public async Task IncompressibleFilesStayWhereTheyAre()
    {
        var path = Add("tiny", 1);
        var item = (await Scan()).Children.Single();
        await Assert.ThrowsAsync<IOException>(() =>
            CompressedTrash.StoreAsync(item, true, default));
        Assert.True(File.Exists(path));
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(root, FileActions.TrashName)));
    }

    public void Dispose() => Directory.Delete(root, recursive: true);
}
