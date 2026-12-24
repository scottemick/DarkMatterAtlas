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
