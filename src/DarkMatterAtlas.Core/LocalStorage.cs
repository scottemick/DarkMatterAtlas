using System.IO.Enumeration;

namespace DarkMatterAtlas.Core;

public sealed class LocalStorage : IStorage
{
    private static readonly EnumerationOptions Options = new()
    {
        AttributesToSkip = 0, IgnoreInaccessible = false, BufferSize = 64 * 1024
    };

    private readonly string root;
    private readonly Lazy<MacVolumeLayout>? macLayout;
    private readonly LinuxVolumeLayout? linuxLayout;

    public LocalStorage(string rootPath) : this(rootPath,
        OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst() ? "/" : null) { }

    internal LocalStorage(string rootPath, string? macRoot, string[]? firmlinks = null,
        LinuxVolumeLayout? linuxLayout = null)
    {
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootPath));
        this.linuxLayout = linuxLayout;
        // SE 12-24-26 Read the system map on the first scan worker, never on the UI thread.
        if (macRoot != null && (root == macRoot || root == Path.Combine(macRoot, "System")))
            macLayout = new(() => new MacVolumeLayout(macRoot, root, firmlinks));
    }

    public StorageItem Root => new(root, null, true);

    // SE 12-24-26 Snapshot mounted paths once per scan, including refresh, off the UI thread.
    internal LocalStorage ForScan()
    {
        if (linuxLayout == null && macLayout == null && OperatingSystem.IsLinux() && !OperatingSystem.IsAndroid())
            return new LocalStorage(root, null, linuxLayout: LinuxVolumeLayout.Read());
        return this;
    }

    internal NtfsScan? StartNtfsScan() =>
        macLayout == null && linuxLayout == null ? NtfsScan.ForVolume(this, root) : null;

    internal static string CheckDirectory(StorageItem folder, bool ignoreCloud)
    {
        string path = folder.Path;
        if (folder.Parent is null) CheckPath(path, ignoreCloud);
        var attributes = File.GetAttributes(path);
        if (Exclude(folder.Name, attributes, ignoreCloud))
            throw new IOException("This folder is linked, remote or cloud-backed. Check the cloud filter.");
        return path;
    }

    public IEnumerable<StorageItem?> Read(StorageItem folder, bool ignoreCloud, CancellationToken token)
    {
        if (folder.Parent == null) linuxLayout?.CheckRoot(root);
        string path = CheckDirectory(folder, ignoreCloud);
        var excludedFolders = macLayout?.Value.ExcludedChildren(path);
        var mounts = linuxLayout?.ExcludedChildren(path);
        // SE 12-22-26 Check the entry before allocating a name for it, including excluded links.
        return new FileSystemEnumerable<StorageItem?>(path, (ref FileSystemEntry entry) =>
        {
            if (mounts != null && mounts.GetAlternateLookup<ReadOnlySpan<char>>().Contains(entry.FileName)) return null;
            var flags = entry.Attributes;
            if (Exclude(entry.FileName, flags, ignoreCloud)) return null;
            bool directory = entry.IsDirectory;
            if (directory && excludedFolders != null &&
                excludedFolders.GetAlternateLookup<ReadOnlySpan<char>>().Contains(entry.FileName)) return null;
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

        // SE 12-24-26 iOS reaches mobile containers through its own /var link. Stop only
        // after validating /var/mobile itself, including for paths from the Files picker.
        var sandbox = OperatingSystem.IsAndroid()
            ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
            : null;
        bool ios = OperatingSystem.IsIOS() && !OperatingSystem.IsMacCatalyst();
        for (var current = new DirectoryInfo(path); current != null; current = current.Parent)
        {
            var flags = File.GetAttributes(current.FullName);
            if ((flags & FileAttributes.ReparsePoint) != 0)
                throw new IOException($"Atlas skips linked paths. Choose the original folder instead of {current.FullName}.");
            if (Exclude(current.Name, flags, ignoreCloud))
                throw new IOException("This path is excluded by Ignore cloud storage. Choose a local folder or change the filter.");
            if (current.FullName == sandbox || IsIosStorageBoundary(current.FullName, ios)) break;
        }
    }

    internal static bool IsIosStorageBoundary(string directory, bool ios) =>
        ios && directory is "/var/mobile" or "/private/var/mobile";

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

    internal static bool Exclude(ReadOnlySpan<char> name, FileAttributes flags, bool ignoreCloud)
    {
        // SE 12-21-26 Never follow junctions or symlinks. Cloud recall flags can appear on ordinary files too.
        const FileAttributes recall = (FileAttributes)(0x40000 | 0x400000);
        if ((flags & FileAttributes.ReparsePoint) != 0) return true;
        return ignoreCloud && ((flags & (FileAttributes.Offline | recall)) != 0 || CloudName(name));
    }
}
