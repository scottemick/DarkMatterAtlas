using DarkMatterAtlas.Core;
using Foundation;
using Photos;

namespace DarkMatterAtlas;

// SE 12-24-26 Keep identifiers in memory and separate from filesystem paths and file actions.
internal static class PhotoScanner
{
    internal readonly record struct Progress(int Done, int Total);

    public static Task<PhotoReport[]> ScanAsync(bool localOnly, IProgress<Progress> progress,
        CancellationToken token) => Task.Run(async () =>
    {
        using var options = new PHFetchOptions { IncludeAllBurstAssets = true };
        using var assets = PHAsset.FetchAssets(options);
        int count = checked((int)assets.Count);
        progress.Report(new(0, count));
        var pending = new PhotoItem?[count];
        int done = 0;
        await Parallel.ForEachAsync(Enumerable.Range(0, count),
            new ParallelOptions { MaxDegreeOfParallelism = 3, CancellationToken = token },
            async (index, ct) =>
            {
                using var asset = (PHAsset)assets[index];
                if (asset.MediaType is PHAssetMediaType.Image or PHAssetMediaType.Video)
                    pending[index] = await MeasureAsync(asset, localOnly, ct);
                int finished = Interlocked.Increment(ref done);
                if (finished == count || finished % 50 == 0 || (finished < 50 && localOnly))
                    progress.Report(new(finished, count));
            });
        return PhotoReport.Build(pending.OfType<PhotoItem>(), token);
    }, token);

    private static async Task<PhotoItem> MeasureAsync(PHAsset asset, bool localOnly, CancellationToken token)
    {
        bool video = asset.MediaType == PHAssetMediaType.Video;
        bool live = !video && asset.MediaSubtypes.HasFlag(PHAssetMediaSubtype.PhotoLive);
        var parts = PHAssetResource.GetAssetResources(asset);
        try
        {
            PHAssetResource? Find(PHAssetResourceType kind) => parts.FirstOrDefault(p => p.ResourceType == kind);
            var primary = Find(video ? PHAssetResourceType.Video : PHAssetResourceType.Photo);
            var motion = live ? Find(PHAssetResourceType.PairedVideo) : null;
            var alternate = video ? null : Find(PHAssetResourceType.AlternatePhoto);
            var original = await MeasurePartAsync(primary, localOnly, token);
            var clip = live && original != null ? await MeasurePartAsync(motion, localOnly, token) : null;
            var second = alternate != null && original != null ? await MeasurePartAsync(alternate, localOnly, token) : 0L;
            long? bytes = PhotoItem.OriginalBytes(original, live, clip, second);
            using var date = asset.CreationDate;
            var name = OperatingSystem.IsIOSVersionAtLeast(27) ? primary?.Filename : primary?.OriginalFilename;
            return new(asset.LocalIdentifier, name ?? (video ? "Video" : "Photo"),
                video, live, bytes, date == null ? null : ((DateTime)date).ToLocalTime(),
                (int)asset.PixelWidth, (int)asset.PixelHeight, asset.Duration);
        }
        finally
        {
            foreach (var part in parts) part.Dispose();
        }
    }

    private static async Task<long?> MeasurePartAsync(PHAssetResource? part, bool localOnly, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (part == null) return null;
        if (!localOnly && OperatingSystem.IsIOSVersionAtLeast(27) && part.DataSize is { } known)
            return (long)known;

        // Older systems and local-only checks count chunks without holding an entire video in memory.
        var manager = PHAssetResourceManager.DefaultManager;
        using var options = new PHAssetResourceRequestOptions { NetworkAccessAllowed = false };
        var result = new TaskCompletionSource<long?>(TaskCreationOptions.RunContinuationsAsynchronously);
        long bytes = 0;
        var request = manager.RequestData(part, options, chunk =>
        {
            using (chunk) Interlocked.Add(ref bytes, (long)chunk.Length);
        }, error => result.TrySetResult(error == null ? Interlocked.Read(ref bytes) : null));
        using var cancel = token.Register(() =>
        {
            manager.CancelDataRequest(request);
            result.TrySetCanceled(token);
        });
        return await result.Task;
    }
}
