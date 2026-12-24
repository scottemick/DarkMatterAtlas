using SharpCompress.Archives.SevenZip;

namespace DarkMatterAtlas.Core;

public static class CompressedTrash
{
    public const string Suffix = ".atlas.7z";

    public static async Task<string> StoreAsync(StorageItem item, bool ignoreCloud, CancellationToken token)
    {
        FileActions.Validate(item, ignoreCloud);
        var storage = new LocalStorage(item.Parent!.Path);
        var trash = Path.Combine(item.Parent.Path, FileActions.TrashName);
        Directory.CreateDirectory(trash);
        LocalStorage.CheckPath(trash, ignoreCloud);
        string target = Path.Combine(trash, item.Name + Suffix);
        if (File.Exists(target)) throw new IOException("A compressed copy is already in Atlas Trash.");
        string temporary = Path.Combine(trash, $"{Guid.NewGuid():N}.partial");

        var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        try
        {
            await using (output)
            {
                await FileActions.WriteArchiveAsync(storage, item, output, token);
                output.Flush(flushToDisk: true);
                if (output.Length >= item.Bytes)
                    throw new IOException("Compression would not save space. The original was kept.");
            }
            await VerifyAsync(temporary, storage, item, token);
            FileActions.Validate(item, ignoreCloud);
            token.ThrowIfCancellationRequested();
            File.Move(temporary, target);
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }

        // SE 12-21-26 Only start removal once the independently readable archive has its final name.
        // Keep it even if a locked file interrupts removal of the originals.
        FileActions.Delete(item, ignoreCloud);
        return target;
    }

    public static async Task VerifyAsync(string path, IStorage storage, StorageItem item, CancellationToken token)
    {
        var expected = item.Walk().ToDictionary(
            x => Path.GetRelativePath(item.Parent!.Path, x.Path).Replace(Path.DirectorySeparatorChar, '/'));
        using var archive = SevenZipArchive.OpenArchive(path);
        using var reader = archive.ExtractAllEntries();
        var left = new byte[81920];
        var right = new byte[left.Length];
        while (reader.MoveToNextEntry())
        {
            token.ThrowIfCancellationRequested();
            var key = reader.Entry.Key?.Replace('\\', '/').TrimEnd('/') ?? "";
            if (!expected.Remove(key, out var original) || original.IsFolder != reader.Entry.IsDirectory)
                throw new InvalidDataException("The archive contents differ from the selection.");
            if (original.IsFolder) continue;
            using var decoded = reader.OpenEntryStream();
            await using var source = storage.OpenRead(original);
            long length = 0;
            int count;
            while ((count = await decoded.ReadAsync(left, token)) > 0)
            {
                await source.ReadExactlyAsync(right.AsMemory(0, count), token);
                if (!left.AsSpan(0, count).SequenceEqual(right.AsSpan(0, count)))
                    throw new InvalidDataException("Archive verification failed.");
                length += count;
            }
            if (length != original.Bytes || source.ReadByte() != -1)
                throw new InvalidDataException("A file changed during compression.");
        }
        if (expected.Count != 0) throw new InvalidDataException("Items are missing from the archive.");
    }

    public static async Task RestoreAsync(StorageItem item, bool ignoreCloud, CancellationToken token)
    {
        if (item.Parent?.Name != FileActions.TrashName)
            throw new IOException("Choose an item in Atlas Trash.");
        string parent = Directory.GetParent(item.Parent.Path)!.FullName;
        if (item.IsFolder || !item.Name.EndsWith(Suffix, StringComparison.Ordinal))
        {
            FileActions.Move(item, parent, ignoreCloud);
            return;
        }

        FileActions.Validate(item, ignoreCloud);
        string original = item.Name[..^Suffix.Length];
        if (original is "" or "." or "..") throw new InvalidDataException("Invalid archive name.");
        string destination = Path.Combine(parent, original);
        if (File.Exists(destination) || Directory.Exists(destination))
            throw new IOException("The original path is occupied. Nothing was overwritten.");

        var staging = Directory.CreateDirectory(Path.Combine(item.Parent.Path, Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            using (var archive = SevenZipArchive.OpenArchive(item.Path))
            using (var reader = archive.ExtractAllEntries())
            {
                while (reader.MoveToNextEntry())
                {
                    token.ThrowIfCancellationRequested();
                    string[] parts = (reader.Entry.Key ?? "").TrimEnd('/').Split('/');
                    if (parts[0] != original || parts.Any(p => p is "" or "." or ".." || p.Contains('\\') ||
                        p.Contains(':') || p.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
                        throw new InvalidDataException("Archive paths do not match the original item.");
                    var path = Path.Combine(staging, Path.Combine(parts));
                    if (reader.Entry.IsDirectory) Directory.CreateDirectory(path);
                    else
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                        using var source = reader.OpenEntryStream();
                        await using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
                        await source.CopyToAsync(output, token);
                        if (output.Length != reader.Entry.Size) throw new InvalidDataException("Incomplete archive.");
                    }
                }
            }
            token.ThrowIfCancellationRequested();
            string extracted = Path.Combine(staging, original);
            if (Directory.Exists(extracted)) Directory.Move(extracted, destination);
            else File.Move(extracted, destination);
            FileActions.Delete(item, ignoreCloud);
        }
        finally { Directory.Delete(staging, recursive: true); }
    }
}
