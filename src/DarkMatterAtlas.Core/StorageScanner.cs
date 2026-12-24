using System.Diagnostics;
using System.Threading.Channels;

namespace DarkMatterAtlas.Core;

public static class StorageScanner
{
    public static Task<StorageItem> ScanAsync(IStorage storage, bool ignoreCloud,
        IProgress<ScanProgress>? progress = null, CancellationToken token = default) =>
        Task.Run(() => ScanTreeAsync(storage, ignoreCloud, progress, token), token);

    private static async Task<StorageItem> ScanTreeAsync(IStorage storage, bool ignoreCloud,
        IProgress<ScanProgress>? progress, CancellationToken token)
    {
        if (storage is LocalStorage local) storage = local.ForScan();
        var root = storage.Root;
        var links = (storage as LocalStorage)?.StartNtfsScan();
        var directories = new List<StorageItem> { root };
        var work = Channel.CreateUnbounded<StorageItem>();
        int pending = 1, files = 0, skipped = 0;
        long bytes = 0, lastReport = Stopwatch.GetTimestamp();
        work.Writer.TryWrite(root);

        // SE 12-21-26 Only directories enter the queue. Each worker owns its current child list.
        async Task Worker()
        {
            // SE 12-22-26 Share progress in batches. The completed tree supplies exact final counts.
            int visited = 0, localFiles = 0, localSkipped = 0;
            long localBytes = 0;
            try
            {
                await foreach (var folder in work.Reader.ReadAllAsync(token))
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        var entries = links == null
                            ? storage.Read(folder, ignoreCloud, token).Select(item => (item, 0L))
                            : links.Read(folder, ignoreCloud, token);
                        foreach (var (item, id) in entries)
                        {
                            token.ThrowIfCancellationRequested();
                            if (progress != null && ++visited == 128)
                            {
                                lock (directories)
                                {
                                    files += localFiles;
                                    bytes += localBytes;
                                    skipped += localSkipped;
                                    if (Stopwatch.GetElapsedTime(lastReport).TotalMilliseconds >= 200)
                                    {
                                        lastReport = Stopwatch.GetTimestamp();
                                        progress.Report(new(bytes, files, directories.Count - 1, skipped));
                                    }
                                }
                                visited = localFiles = localSkipped = 0;
                                localBytes = 0;
                            }
                            if (item is null)
                            {
                                folder.Skipped++;
                                localSkipped++;
                                continue;
                            }
                            (folder.Entries ??= []).Add(item);
                            if (item.IsFolder)
                            {
                                lock (directories) directories.Add(item);
                                Interlocked.Increment(ref pending);
                                work.Writer.TryWrite(item);
                            }
                            else
                            {
                                folder.AddTotals(item);
                                if (id != 0 && links!.AlreadyCounted(id, item)) continue;
                                localFiles++;
                                localBytes += item.Bytes;
                            }
                        }
                    }
                    catch (Exception ex) when (folder != root && ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                    {
                        folder.Skipped++;
                        localSkipped++;
                    }
                    if (Interlocked.Decrement(ref pending) == 0) work.Writer.TryComplete();
                }
            }
            catch (Exception error)
            {
                work.Writer.TryComplete(error);
                throw;
            }
        }

        int workers = Math.Clamp(Environment.ProcessorCount, 2, 6);
        await Task.WhenAll(Enumerable.Range(0, workers).Select(_ => Task.Run(Worker, token)));
        links?.RemoveExtraNames(token);
        // SE 12-21-26 Parents were queued first. Sum descendants in reverse without recursion or locks.
        for (int i = directories.Count - 1; i > 0; i--)
        {
            token.ThrowIfCancellationRequested();
            var item = directories[i];
            item.Parent!.AddTotals(item);
        }
        progress?.Report(new(root.Bytes, root.Files, root.Folders, root.Skipped));
        return root;
    }
}
