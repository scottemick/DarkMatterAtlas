namespace DarkMatterAtlas.Core;

public enum Listing { Contents, Files, Folders, Top100 }

public readonly record struct Usage(long Bytes, int Files, int Folders = 0)
{
    public Usage AddFile(long size) => new(Bytes + size, Files + 1, Folders);
    public Usage AddFolder(Usage child) => new(Bytes + child.Bytes, Files + child.Files, Folders + child.Folders + 1);
}

public sealed class FolderReport
{
    public const int TopFileLimit = 100;
    private readonly List<StorageItem> ranked = [];
    private readonly Dictionary<StorageItem, Usage> folders = [];
    private readonly Usage[] byKind = new Usage[Enum.GetValues<FileKind>().Length];
    private Lazy<Usage[]>? deferredTypes;
    public IReadOnlyList<StorageItem> Items => ranked;
    public Usage Total { get; private set; }
    public Usage ForType(FileKind kind) => (deferredTypes?.Value ?? byKind)[(int)kind];

    public Task PrepareTypesAsync() => deferredTypes is { IsValueCreated: false } pending
        ? Task.Run(() => pending.Value) : Task.CompletedTask;

    private static Usage[] CountTypes(StorageItem root)
    {
        var totals = new Usage[Enum.GetValues<FileKind>().Length];
        var folders = new Stack<StorageItem>();
        folders.Push(root);
        while (folders.TryPop(out var folder))
        {
            if (folder.Entries == null) continue;
            foreach (var child in folder.Entries)
            {
                if (child.IsFolder) folders.Push(child);
                else
                {
                    ref var category = ref totals[(int)FileFilter.Classify(child.Name)];
                    category = category.AddFile(child.Bytes);
                }
            }
        }
        return totals;
    }

    public Usage ForItem(StorageItem item) => folders.TryGetValue(item, out var usage)
        ? usage : new(item.Bytes, item.Files, item.Folders);

    public bool IncludesWholeItem(StorageItem item)
    {
        var shown = ForItem(item);
        return shown.Files == item.Files && shown.Folders == item.Folders;
    }

    public static FolderReport Build(StorageItem root, Listing view, FileFilter filter, bool showHidden,
        CancellationToken token = default)
    {
        var report = new FolderReport();
        bool needsTotals = filter.Active || !showHidden;
        // SE 12-22-26 Unfiltered folder views already have recursive sizes. Defer file-type
        // counts until the user opens the filter panel, including when navigating up a level.
        token.ThrowIfCancellationRequested();
        bool showFolders = view is Listing.Contents or Listing.Folders;
        if (!needsTotals) report.deferredTypes = new(() => CountTypes(root));
        if (!needsTotals && showFolders)
        {
            foreach (var child in root.Children)
            {
                token.ThrowIfCancellationRequested();
                if (view == Listing.Contents || child.IsFolder) report.ranked.Add(child);
            }
            return report.Finish(root, token);
        }

        // SE 12-24-26 Keep the lowest-ranked candidate at the head so a large volume
        // needs only 100 file references and a final sort of the winners.
        PriorityQueue<StorageItem, StorageItem>? top = view == Listing.Top100
            ? new(TopFileLimit, Comparer<StorageItem>.Create((a, b) => report.CompareRank(b, a)))
            : null;
        var directories = new List<StorageItem> { root };
        // SE 12-22-26 Keep the original scan intact. One pass provides totals for every type, even
        // when a different type is selected. Only directories need separate filtered totals.
        for (int i = 0; i < directories.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var folder = directories[i];
            var direct = new Usage();
            foreach (var child in folder.Children)
            {
                token.ThrowIfCancellationRequested();
                if (!showHidden && child.IsHidden) continue;
                if (child.IsFolder)
                {
                    directories.Add(child);
                    continue;
                }
                if (needsTotals)
                {
                    var kind = FileFilter.Classify(child.Name);
                    ref var category = ref report.byKind[(int)kind];
                    category = category.AddFile(child.Bytes);
                    if (!filter.Matches(child.Name, kind)) continue;
                    direct = direct.AddFile(child.Bytes);
                }
                if (top != null)
                {
                    if (top.Count < TopFileLimit) top.Enqueue(child, child);
                    else top.EnqueueDequeue(child, child);
                }
                else if (view == Listing.Files || (view == Listing.Contents && folder == root))
                    report.ranked.Add(child);
            }
            if (needsTotals) report.folders.Add(folder, direct);
        }

        // SE 12-22-26 Visit nested folders before parents. A matching zero-byte file still counts.
        for (int i = directories.Count - 1; i > 0; i--)
        {
            token.ThrowIfCancellationRequested();
            var child = directories[i];
            var parent = child.Parent!;
            if (needsTotals)
            {
                var total = report.folders[child];
                if (filter.Active && total.Files == 0) continue;
                report.folders[parent] = report.folders[parent].AddFolder(total);
            }
            if (showFolders && parent == root) report.ranked.Add(child);
        }

        if (top != null)
            foreach (var entry in top.UnorderedItems) report.ranked.Add(entry.Element);
        return report.Finish(root, token);
    }

    private FolderReport Finish(StorageItem root, CancellationToken token)
    {
        Total = ForItem(root);
        ranked.Sort(CompareRank);
        token.ThrowIfCancellationRequested();
        return this;
    }

    private int CompareRank(StorageItem a, StorageItem b)
    {
        int size = BytesOf(b).CompareTo(BytesOf(a));
        if (size != 0) return size;
        int name = StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
        return name != 0 ? name : StringComparer.Ordinal.Compare(a.Path, b.Path);
    }

    private long BytesOf(StorageItem item) => item.IsFolder ? ForItem(item).Bytes : item.Bytes;
}
