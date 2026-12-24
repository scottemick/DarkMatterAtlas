using System.Runtime.InteropServices;

namespace DarkMatterAtlas.Core;

// SE 12-24-26 Ask the filesystem about the selected directory, independently of scan totals or filters.
public sealed record VolumeSpace(long Available, long Capacity)
{
    public double FractionFree => Capacity > 0 ? Math.Clamp((double)Available / Capacity, 0, 1) : 0;
    public long Used => Math.Max(0, Capacity - Available);

    public static VolumeSpace Combine(IEnumerable<VolumeSpace> volumes)
    {
        long available = 0, capacity = 0;
        foreach (var volume in volumes)
        {
            available = checked(available + volume.Available);
            capacity = checked(capacity + volume.Capacity);
        }
        return new(available, capacity);
    }

    public static VolumeSpace? Read(StorageItem folder)
    {
        if (!folder.IsFolder || folder.DocumentId != null) return null;
        try
        {
            string path = folder.Path;
            if (!Path.IsPathFullyQualified(path)) return null;
            if (OperatingSystem.IsWindows())
            {
                // SE 12-24-26 Resolve UNC shares, mounted folders and the caller's quota with one query.
                string directory = Path.EndsInDirectorySeparator(path) ? path : path + Path.DirectorySeparatorChar;
                return GetDiskFreeSpaceEx(directory, out long free, out long size, out _) && size > 0 && free >= 0
                    ? new(free, size) : null;
            }

            var drive = new DriveInfo(path);
            long total = drive.TotalSize, available = drive.AvailableFreeSpace;
            return total > 0 && available >= 0 ? new(available, total) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    [DllImport("kernel32.dll", EntryPoint = "GetDiskFreeSpaceExW", ExactSpelling = true, CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool GetDiskFreeSpaceEx(string directory, out long available, out long capacity, out long free);
}
