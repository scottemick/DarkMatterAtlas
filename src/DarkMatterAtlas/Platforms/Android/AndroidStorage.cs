using Android.Provider;
using DarkMatterAtlas.Core;
using Uri = Android.Net.Uri;
using Docs = Android.Provider.DocumentsContract;

namespace DarkMatterAtlas;

internal sealed class AndroidStorage(Uri tree) : IStorage
{
    public Uri Tree => tree;
    private readonly Android.Content.ContentResolver resolver = Android.App.Application.Context.ContentResolver!;
    private const string DirectoryMime = "vnd.android.document/directory";
    private readonly string id = Docs.GetTreeDocumentId(tree)!;
    private static readonly string[] Fields = ["document_id", "_display_name", "mime_type", "_size", "last_modified"];
    public StorageItem Root => new("/" + id, null, true, documentId: id);
    internal Uri Document(StorageItem item) => Docs.BuildDocumentUriUsingTree(tree, item.DocumentId)!;

    public IEnumerable<StorageItem?> Read(StorageItem folder, bool ignoreCloud, CancellationToken token)
    {
        if (ignoreCloud && tree.Authority != "com.android.externalstorage.documents")
            throw new IOException("This provider may use cloud storage. Choose local storage or turn off Ignore cloud.");
        var uri = Docs.BuildChildDocumentsUriUsingTree(tree, folder.DocumentId)!;
        using var cursor = resolver.Query(uri, Fields, null, null, null) ?? throw new IOException("Folder unavailable.");
        while (cursor.MoveToNext())
        {
            token.ThrowIfCancellationRequested();
            var key = cursor.GetString(0);
            var name = cursor.GetString(1);
            bool directory = cursor.GetString(2) == DirectoryMime;
            bool cycle = false;
            for (var parent = folder; parent != null; parent = parent.Parent)
                if (key == parent.DocumentId) { cycle = true; break; }
            if (cycle || string.IsNullOrEmpty(name) || name is "." or ".." || name.Contains('/') ||
                key == null || (!directory && cursor.IsNull(3)) || (ignoreCloud && LocalStorage.CloudName(name)))
                yield return null;
            else yield return new StorageItem(name, folder, directory, directory ? 0 : cursor.GetLong(3), cursor.GetLong(4), key);
        }
    }

    public Stream OpenRead(StorageItem file) =>
        resolver.OpenInputStream(Document(file)) ?? throw new IOException("This file cannot be opened.");

    public async Task ApplyAsync(StorageItem item, ItemAction action, IStorage? destination, bool filter, CancellationToken token)
    {
        var parent = item.Parent!;
        var entries = Read(parent, filter, token).OfType<StorageItem>().ToList();
        var live = entries.SingleOrDefault(x => x.DocumentId == item.DocumentId);
        if (live?.Name != item.Name || live.Modified != item.Modified || (!item.IsFolder && live.Bytes != item.Bytes))
            throw new IOException("This item has changed. Refresh first.");
        foreach (var folder in item.Walk().Where(x => x.IsFolder))
        {
            var expected = folder.Children.ToDictionary(x => x.DocumentId!);
            foreach (var child in Read(folder, filter, token))
                if (child == null || !expected.Remove(child.DocumentId!, out var known) ||
                    known.Name != child.Name || known.Modified != child.Modified || (!child.IsFolder && known.Bytes != child.Bytes))
                    throw new IOException("Folder contents changed. Refresh first.");
            if (expected.Count > 0) throw new IOException("Folder contents changed. Refresh first.");
        }
        var source = Document(item);
        var from = Document(parent);
        if (action == ItemAction.Delete)
        {
            if (!Docs.DeleteDocument(resolver, source)) throw new IOException("Provider refused deletion.");
            return;
        }
        if (action == ItemAction.Compress)
        {
            var name = item.Name + ".7z";
            if (entries.Any(x => x.Name == name)) throw new IOException("That archive already exists.");
            var temp = Path.Combine(FileSystem.CacheDirectory, Guid.NewGuid().ToString("N"));
            try
            {
                await using var file = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite);
                await FileActions.WriteArchiveAsync(this, item, file, token);
                file.Position = 0;
                var output = Docs.CreateDocument(resolver, from, "application/x-7z-compressed", name)
                    ?? throw new IOException("Cannot create an archive here.");
                try
                {
                    await using var stream = resolver.OpenOutputStream(output) ?? throw new IOException("Cannot write the archive.");
                    await file.CopyToAsync(stream, token);
                }
                catch { Docs.DeleteDocument(resolver, output); throw; }
            }
            finally { File.Delete(temp); }
            return;
        }
        Uri? target;
        if (action == ItemAction.Trash)
        {
            var trash = entries.FirstOrDefault(x => x.Name == FileActions.TrashName && x.IsFolder);
            if (trash != null && Read(trash, false, token).Any(x => x?.Name == item.Name))
                throw new IOException("An item with that name is already in trash.");
            target = trash == null ? Docs.CreateDocument(resolver, from, DirectoryMime, FileActions.TrashName) : Document(trash);
        }
        else if (action == ItemAction.Restore && parent.Parent != null)
        {
            target = Document(parent.Parent);
            if (Read(parent.Parent, false, token).Any(x => x?.Name == item.Name)) throw new IOException("The original path is occupied.");
        }
        else if (action == ItemAction.Move && destination is AndroidStorage other)
        {
            if (other.Read(other.Root, false, token).Any(x => x?.Name == item.Name)) throw new IOException("The destination already contains that name.");
            target = other.Document(other.Root);
        }
        else throw new IOException("This operation needs a local filesystem folder.");
        if (target == null || target.Authority != source.Authority || Docs.MoveDocument(resolver, source, from, target) == null)
            throw new IOException("This provider does not support the move.");
    }
}
