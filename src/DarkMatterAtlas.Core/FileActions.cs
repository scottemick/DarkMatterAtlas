using SharpCompress.Writers.SevenZip;

namespace DarkMatterAtlas.Core;

public static class FileActions
{
    public const string TrashName = ".Atlas Trash";

    public static void RequireComplete(StorageItem item)
    {
        if (item.Parent is null) throw new IOException("The scan root cannot be changed.");
        if (item.ExtraLinks > 0)
            throw new IOException("This folder contains hard links counted elsewhere. Choose an individual file or scan the folder directly.");
        if (item.Skipped > 0) throw new IOException("This folder contains skipped items. Choose a fully scanned item.");
    }

    public static void Validate(StorageItem item, bool ignoreCloud)
    {
        RequireComplete(item);
        LocalStorage.CheckPath(item.Path, ignoreCloud);
        foreach (var entry in item.Walk())
        {
            Verify(entry);
            if (!entry.IsFolder) continue;
            if (Directory.EnumerateFileSystemEntries(entry.Path).Count() != entry.Children.Count)
                throw Changed();
        }
    }

    private static void Verify(StorageItem entry)
    {
        FileSystemInfo info = entry.IsFolder ? new DirectoryInfo(entry.Path) : new FileInfo(entry.Path);
        if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0 ||
            info is FileInfo file && (file.LastWriteTimeUtc.Ticks != entry.Modified || file.Length != entry.Bytes))
            throw Changed();
    }

    private static IOException Changed() => new("The selection changed after scanning. Refresh and try again.");

    public static string Move(StorageItem item, string destination, bool ignoreCloud)
    {
        Validate(item, ignoreCloud);
        LocalStorage.CheckPath(destination, ignoreCloud);
        var target = Path.Combine(destination, item.Name);
        if (item.IsFolder)
        {
            var relative = Path.GetRelativePath(item.Path, destination);
            if (!Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar))
                throw new IOException("Choose a destination outside this folder.");
            Directory.Move(item.Path, target);
        }
        else File.Move(item.Path, target, overwrite: false);
        return target;
    }

    public static string Trash(StorageItem item, bool ignoreCloud)
    {
        RequireComplete(item);
        if (item.Name == TrashName || item.Parent!.Name == TrashName)
            throw new IOException("This item is already in Atlas Trash.");
        string trash = Path.Combine(item.Parent.Path, TrashName);
        LocalStorage.CheckPath(item.Parent.Path, ignoreCloud);
        Directory.CreateDirectory(trash);
        return Move(item, trash, ignoreCloud);
    }

    public static void Delete(StorageItem item, bool ignoreCloud)
    {
        Validate(item, ignoreCloud);
        // SE 12-21-26 Delete only scanned names. A newly arrived child keeps the directory from being removed.
        var folders = new Stack<string>();
        foreach (var entry in item.Walk())
        {
            Verify(entry);
            if (entry.IsFolder) folders.Push(entry.Path);
            else File.Delete(entry.Path);
        }
        while (folders.TryPop(out string? path)) Directory.Delete(path, recursive: false);
    }

    public static async Task<string> CompressAsync(StorageItem item, bool ignoreCloud, CancellationToken token)
    {
        Validate(item, ignoreCloud);
        string output = item.Path + ".7z";
        if (File.Exists(output)) throw new IOException("An archive with that name already exists.");
        string temporary = Path.Combine(item.Parent!.Path, $".{Guid.NewGuid():N}.partial");
        await using var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite,
            FileShare.None, 81920, FileOptions.Asynchronous);
        try
        {
            await WriteArchiveAsync(new LocalStorage(item.Parent.Path), item, file, token);
            await file.DisposeAsync();
            token.ThrowIfCancellationRequested();
            File.Move(temporary, output);
            return output;
        }
        catch
        {
            await file.DisposeAsync();
            File.Delete(temporary);
            throw;
        }
    }

    public static async Task WriteArchiveAsync(IStorage storage, StorageItem item, Stream output, CancellationToken token)
    {
        RequireComplete(item);
        var options = new SevenZipWriterOptions { LeaveStreamOpen = true };
        await using var writer = await SevenZipWriter.OpenAsyncWriter(output, options, token);
        foreach (var entry in item.Walk())
        {
            token.ThrowIfCancellationRequested();
            if (storage is LocalStorage) Verify(entry);
            string key = Path.GetRelativePath(item.Parent!.Path, entry.Path).Replace(Path.DirectorySeparatorChar, '/');
            if (key.Contains('\\') || key.Contains(':') || key.StartsWith('/') || key.Split('/').Any(s => s is ".." or "."))
                throw new IOException("This name is unsafe in a portable archive.");
            if (entry.IsFolder)
            {
                await writer.WriteDirectoryAsync(key, null, token);
                continue;
            }
            await using var source = storage.OpenRead(entry);
            await writer.WriteAsync(key, source, null, token);
        }
    }
}
