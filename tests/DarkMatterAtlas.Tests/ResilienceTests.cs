using DarkMatterAtlas.Core;
using System.Diagnostics;
using Xunit.Abstractions;

namespace DarkMatterAtlas.Tests;

public sealed class ResilienceTests(ITestOutputHelper log)
{
    [Fact]
    public async Task InaccessibleChildDoesNotHideItsSiblings()
    {
        var tree = await StorageScanner.ScanAsync(new SyntheticStorage(1000, 100), true);
        Assert.Equal(1000, tree.Folders);
        Assert.Equal(1, tree.Skipped);
        Assert.Equal(99900, tree.Files);
        Assert.Equal(99900L * 64, tree.Bytes);
        Assert.Single(tree.Children, child => child.Skipped == 1);
    }

    [Fact]
    public async Task ParallelProgressFinishesWithExactTotalsAcrossPartialBatches()
    {
        var progress = new ProgressHistory();
        var result = await StorageScanner.ScanAsync(new SyntheticStorage(131, 259), true, progress);
        Assert.Equal(130 * 259, result.Files);
        Assert.Equal(1, result.Skipped);
        Assert.NotEmpty(progress.Samples);
        Assert.Equal(new ScanProgress(result.Bytes, result.Files, result.Folders, result.Skipped), progress.Samples[^1]);
        var previous = new ScanProgress();
        foreach (var sample in progress.Samples)
        {
            Assert.True(sample.Files >= previous.Files && sample.Folders >= previous.Folders);
            Assert.True(sample.Skipped >= previous.Skipped && sample.Bytes >= previous.Bytes);
            Assert.Equal(64L * sample.Files, sample.Bytes);
            previous = sample;
        }
    }

    private sealed class ProgressHistory : IProgress<ScanProgress>
    {
        public List<ScanProgress> Samples { get; } = [];
        public void Report(ScanProgress value) => Samples.Add(value);
    }

    [Fact]
    public async Task CancellationInterruptsActiveEnumeration()
    {
        using var stop = new CancellationTokenSource();
        var source = new SyntheticStorage(1, 100, stop);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            StorageScanner.ScanAsync(source, true, token: stop.Token));
        Assert.True(stop.IsCancellationRequested);
    }

    [Fact]
    public async Task LargeTreeMaintainsExactCounts()
    {
        var watch = Stopwatch.StartNew();
        var result = await StorageScanner.ScanAsync(new SyntheticStorage(1001, 1000), true);
        var elapsed = watch.Elapsed.TotalMilliseconds;
        Assert.Equal(1_000_000, result.Files);
        Assert.Equal(64_000_000, result.Bytes);
        log.WriteLine($"1,000,000 simulated file entries in {elapsed:N0} ms. No disk I/O.");
    }

    [Fact]
    public async Task DamagedArchiveDoesNotReplaceTheOriginalOrDisappear()
    {
        var root = Directory.CreateTempSubdirectory("AtlasArchive-");
        try
        {
            var path = Path.Combine(root.FullName, "notes");
            await File.WriteAllTextAsync(path, new string('a', 50000));
            var storage = new LocalStorage(root.FullName);
            var item = (await StorageScanner.ScanAsync(storage, true)).Children.Single();
            var archive = await CompressedTrash.StoreAsync(item, true, default);
            using (var file = File.OpenWrite(archive)) file.SetLength(12);
            var damaged = (await StorageScanner.ScanAsync(storage, true)).Children.Single().Children.Single();
            var error = await Record.ExceptionAsync(() => CompressedTrash.RestoreAsync(damaged, true, default));
            Assert.NotNull(error);
            Assert.False(File.Exists(path));
            Assert.True(File.Exists(archive));
            Assert.Single(Directory.EnumerateFileSystemEntries(damaged.Parent!.Path));
        }
        finally { root.Delete(true); }
    }

    private sealed class SyntheticStorage(int folders, int files, CancellationTokenSource? stop = null) : IStorage
    {
        public StorageItem Root => new("root", null, true);

        public IEnumerable<StorageItem?> Read(StorageItem folder, bool ignoreCloud, CancellationToken token)
        {
            if (folder.Parent == null)
            {
                for (int i = 0; i < folders; i++)
                {
                    yield return new StorageItem(i.ToString(), folder, true);
                    stop?.Cancel();
                }
            }
            else if (folder.Name == "0") throw new UnauthorizedAccessException();
            else
            {
                for (int i = 0; i < files; i++)
                    yield return new StorageItem(i.ToString(), folder, false, 64);
            }
        }

        public Stream OpenRead(StorageItem file) => throw new InvalidOperationException("Scans should never open files.");
    }
}
