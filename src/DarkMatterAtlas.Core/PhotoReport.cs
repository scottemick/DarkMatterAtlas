namespace DarkMatterAtlas.Core;

// SE 12-24-26 A Photos asset can have multiple original resources. Never turn a
// missing component into a zero-byte file or count a Live Photo's video twice.
public enum PhotoKind { All, Photos, Videos }

public sealed record PhotoItem(string Id, string Name, bool Video, bool Live, long? Bytes,
    DateTime? Taken, int Width, int Height, double Seconds)
{
    public static long? OriginalBytes(long? primary, bool live, long? motion, long? alternate = 0)
    {
        if (primary is null or < 0 || alternate is null or < 0 || (live && motion is null or < 0))
            return null;
        return checked(primary.Value + alternate.Value + (live ? motion!.Value : 0));
    }
}

public sealed class PhotoReport
{
    public PhotoItem[] Items { get; }
    public long Bytes { get; }
    public int Unavailable { get; }
    public int Measured => Items.Length - Unavailable;
    public int TopCount => Math.Min(FolderReport.TopFileLimit, Measured);
    public long TopBytes { get; }

    private PhotoReport(PhotoItem[] ranked)
    {
        Items = ranked;
        foreach (var item in ranked)
        {
            if (item.Bytes is long size) Bytes = checked(Bytes + size);
            else Unavailable++;
        }
        TopBytes = ranked.Take(TopCount).Sum(item => item.Bytes!.Value);
    }

    public static PhotoReport[] Build(IEnumerable<PhotoItem> assets, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var ranked = assets.OrderByDescending(x => x.Bytes)
            .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Id, StringComparer.Ordinal).ToArray();
        token.ThrowIfCancellationRequested();
        return [new(ranked), new(ranked.Where(x => !x.Video).ToArray()), new(ranked.Where(x => x.Video).ToArray())];
    }
}
