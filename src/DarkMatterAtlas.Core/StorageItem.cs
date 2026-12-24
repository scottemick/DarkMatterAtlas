namespace DarkMatterAtlas.Core;

public sealed class StorageItem(string name, StorageItem? parent, bool isFolder,
    long bytes = 0, long modified = 0, string? documentId = null, bool hidden = false)
{
    public string Name { get; } = name;
    public StorageItem? Parent { get; } = parent;
    public bool IsFolder { get; } = isFolder;
    public bool IsHidden { get; } = hidden || name.StartsWith('.');
    public long Modified { get; } = modified;
    public string? DocumentId { get; } = documentId;
    public long Bytes { get; internal set; } = bytes;
    public int Files { get; internal set; } = isFolder ? 0 : 1;
    public int Folders { get; internal set; }
    public int Skipped { get; internal set; }
    public int ExtraLinks { get; internal set; }
    public bool HasOtherNames { get; internal set; }
    internal List<StorageItem>? Entries { get; set; }
    public IReadOnlyList<StorageItem> Children => Entries ?? (IReadOnlyList<StorageItem>)Array.Empty<StorageItem>();

    // SE 12-21-26 Keep one name per entry. Full paths are needed only for enumeration and visible rows.
    public string Path
    {
        get
        {
            if (Parent is null) return Name;
            var parts = new Stack<string>();
            for (StorageItem? item = this; item != null; item = item.Parent)
                parts.Push(item.Name);
            return System.IO.Path.Combine(parts.ToArray());
        }
    }

    public IEnumerable<StorageItem> Walk()
    {
        var pending = new Stack<StorageItem>();
        pending.Push(this);
        while (pending.TryPop(out var item))
        {
            yield return item;
            for (int i = item.Children.Count - 1; i >= 0; i--)
                pending.Push(item.Children[i]);
        }
    }

    internal void AddTotals(StorageItem child)
    {
        Bytes += child.Bytes;
        Files += child.Files;
        Folders += child.Folders + (child.IsFolder ? 1 : 0);
        Skipped += child.Skipped;
        ExtraLinks += child.ExtraLinks;
    }
}

public interface IStorage
{
    StorageItem Root { get; }
    IEnumerable<StorageItem?> Read(StorageItem folder, bool ignoreCloud, CancellationToken token);
    Stream OpenRead(StorageItem file);
}

public readonly record struct ScanProgress(long Bytes, int Files, int Folders, int Skipped);
