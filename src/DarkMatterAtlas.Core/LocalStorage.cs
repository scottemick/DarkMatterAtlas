using System.IO.Enumeration;

namespace DarkMatterAtlas.Core;

public sealed class LocalStorage(string rootPath) : IStorage
{
    private static readonly EnumerationOptions Options = new()
    {
        AttributesToSkip = 0, IgnoreInaccessible = false, BufferSize = 64 * 1024
    };

    private readonly string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootPath));
    public StorageItem Root => new(root, null, true);

    public IEnumerable<StorageItem?> Read(StorageItem folder, bool ignoreCloud, CancellationToken token)
    {
        string path = folder.Path;
        if (folder.Parent is null) CheckPath(path, ignoreCloud);
        var attributes = File.GetAttributes(path);
        if (Exclude(folder.Name, attributes, ignoreCloud))
            throw new IOException("This folder is linked, remote or cloud-backed. Check the cloud filter.");

        // SE 12-22-26 Check the entry before allocating a name for it, including excluded links.
        return new FileSystemEnumerable<StorageItem?>(path, (ref FileSystemEntry entry) =>
        {
            var flags = entry.Attributes;
            if (Exclude(entry.FileName, flags, ignoreCloud)) return null;
            bool directory = entry.IsDirectory;
            return new StorageItem(entry.FileName.ToString(), folder, directory, directory ? 0 : entry.Length,
                entry.LastWriteTimeUtc.UtcTicks, hidden: flags.HasFlag(FileAttributes.Hidden));
        }, Options);
    }

    public Stream OpenRead(StorageItem file) =>
        new FileStream(file.Path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920,
            FileOptions.Asynchronous | FileOptions.SequentialScan);

    public static void CheckForOpen(StorageItem item, bool ignoreCloud)
    {
        var path = item.Path;
        CheckPath(path, ignoreCloud);
        bool directory = (File.GetAttributes(path) & FileAttributes.Directory) != 0;
        if (directory != item.IsFolder)
            throw new IOException("The item type changed after scanning. Refresh and try again.");
    }

    public static void CheckPath(string path, bool ignoreCloud)
    {
        if (ignoreCloud && OperatingSystem.IsWindows() &&
            (path.StartsWith(@"\\") || new DriveInfo(Path.GetPathRoot(path)!).DriveType == DriveType.Network))
            throw new IOException("Network storage is excluded. Turn off Ignore cloud to include it.");

        for (var current = new DirectoryInfo(path); current != null; current = current.Parent)
        {
            if (Exclude(current.Name, File.GetAttributes(current.FullName), ignoreCloud))
                throw new IOException("Linked paths are skipped. For cloud storage, check the cloud filter.");
        }
    }

    public static bool CloudName(string name) => CloudName(name.AsSpan());

    private static bool CloudName(ReadOnlySpan<char> name) =>
        name.StartsWith("OneDrive - ", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("Google Drive (", StringComparison.OrdinalIgnoreCase) ||
        CloudNames.GetAlternateLookup<ReadOnlySpan<char>>().Contains(name);

    private static readonly HashSet<string> CloudNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "OneDrive", "Google Drive", "GoogleDrive", "Dropbox", "iCloud Drive", "iCloudDrive",
        "Box", "Box Sync", "CloudStorage", "Mobile Documents", "Nextcloud", "MEGA", "pCloud Drive"
    };

    private static bool Exclude(ReadOnlySpan<char> name, FileAttributes flags, bool ignoreCloud)
    {
        // SE 12-21-26 Never follow junctions or symlinks. Cloud recall flags can appear on ordinary files too.
        const FileAttributes recall = (FileAttributes)(0x40000 | 0x400000);
        if ((flags & FileAttributes.ReparsePoint) != 0) return true;
        return ignoreCloud && ((flags & (FileAttributes.Offline | recall)) != 0 || CloudName(name));
    }
}
