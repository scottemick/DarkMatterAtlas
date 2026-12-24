namespace DarkMatterAtlas.Core;

// SE 12-24-26 Linux exposes kernel data as files and mounts Snap images again
// as directories. Stop at mount boundaries before reading any of their entries.
internal sealed class LinuxVolumeLayout
{
    private readonly string volumeRoot;
    private readonly Dictionary<string, HashSet<string>> excluded = new(StringComparer.Ordinal);

    internal LinuxVolumeLayout(string volumeRoot, IEnumerable<string> mounts)
    {
        this.volumeRoot = volumeRoot;
        // Keep these boundaries even when the mount table is unavailable.
        foreach (var name in new[] { "proc", "sys", "dev", "run" })
            Exclude(Path.Combine(volumeRoot, name));
        foreach (var mount in mounts)
            Exclude(Path.TrimEndingDirectorySeparator(mount));
    }

    internal static LinuxVolumeLayout Read()
    {
        try { return new("/", DriveInfo.GetDrives().Select(drive => drive.Name)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return new("/", []);
        }
    }

    private void Exclude(string path)
    {
        if (Path.GetDirectoryName(path) is not { Length: > 0 } parent) return;
        if (!excluded.TryGetValue(parent, out var names))
            excluded[parent] = names = new(StringComparer.Ordinal);
        names.Add(Path.GetFileName(path));
    }

    internal HashSet<string>? ExcludedChildren(string path) => excluded.GetValueOrDefault(path);

    internal void CheckRoot(string path)
    {
        // Direct scans of real mounts, including /run/media, remain available.
        foreach (var name in new[] { "proc", "sys", "dev" })
        {
            var system = Path.Combine(volumeRoot, name);
            if (path == system || path.StartsWith(system + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                throw new IOException("This Linux system folder contains virtual files. Choose a disk or data folder.");
        }
    }
}
