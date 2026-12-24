using Microsoft.Win32.SafeHandles;
using System.Buffers;
using System.Runtime.InteropServices;

namespace DarkMatterAtlas.Core;

// SE 12-24-26 Read NTFS file IDs with the directory records. Opening every file
// separately would add millions of handle requests to a large Windows scan.
internal sealed class NtfsScan
{
    private readonly LocalStorage storage;
    private readonly Dictionary<long, StorageItem>[] ids =
        Enumerable.Range(0, 32).Select(_ => new Dictionary<long, StorageItem>()).ToArray();
    private readonly Dictionary<StorageItem, HashSet<StorageItem>> extras = [];

    private NtfsScan(LocalStorage storage) => this.storage = storage;

    public static NtfsScan? ForVolume(LocalStorage storage, string path)
    {
        // One index per scan on one local volume. Reparse points are never traversed.
        if (!OperatingSystem.IsWindows() ||
            !Path.IsPathFullyQualified(path) || path.StartsWith(@"\\")) return null;
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(path)!);
            return drive.DriveType is DriveType.Fixed or DriveType.Removable && drive.DriveFormat == "NTFS"
                ? new(storage) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException
            or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    public bool AlreadyCounted(long id, StorageItem item)
    {
        var bucket = ids[(int)(id & (ids.Length - 1))];
        lock (bucket)
        {
            if (bucket.TryAdd(id, item)) return false;
            var prior = bucket[id];
            // Worker order must not decide which folder gets the bytes on refresh.
            var keep = Prefer(item, prior) ? item : prior;
            var omit = keep == item ? prior : item;
            bucket[id] = keep;
            keep.HasOtherNames = true;
            lock (extras)
            {
                if (!extras.TryGetValue(omit.Parent!, out var names)) extras[omit.Parent!] = names = [];
                names.Add(omit);
            }
            return true;
        }
    }

    private static bool Prefer(StorageItem a, StorageItem b)
    {
        static bool Hidden(StorageItem item)
        {
            for (var node = item; node != null; node = node.Parent)
                if (node.IsHidden) return true;
            return false;
        }
        bool hidden = Hidden(a);
        if (hidden != Hidden(b)) return !hidden;
        string first = a.Path, second = b.Path;
        return first.Length != second.Length ? first.Length < second.Length : string.CompareOrdinal(first, second) < 0;
    }

    // Workers have stopped. Prune only affected folders before totals propagate
    // to their parents. Keep excluded names separate from scan errors.
    public void RemoveExtraNames(CancellationToken token)
    {
        foreach (var (folder, names) in extras)
        {
            token.ThrowIfCancellationRequested();
            folder.Entries!.RemoveAll(names.Contains);
            folder.Files -= names.Count;
            folder.Bytes -= names.Sum(item => item.Bytes);
            folder.ExtraLinks += names.Count;
        }
    }

    public IEnumerable<(StorageItem?, long)> Read(StorageItem folder, bool ignoreCloud, CancellationToken token)
    {
        string path = LocalStorage.CheckDirectory(folder, ignoreCloud);
        const int listDirectory = 1, openExisting = 3, backupSemantics = 0x02000000, openReparsePoint = 0x00200000;
        using var handle = CreateFileW(@"\\?\" + path, listDirectory, FileShare.ReadWrite | FileShare.Delete,
            0, openExisting, backupSemantics | openReparsePoint, 0);
        const int fileIdBothDirectoryInfo = 10, noMoreFiles = 18;
        byte[] buffer = ArrayPool<byte>.Shared.Rent(65536);
        try
        {
            bool started = false;
            while (!handle.IsInvalid)
            {
                token.ThrowIfCancellationRequested();
                if (!GetFileInformationByHandleEx(handle, fileIdBothDirectoryInfo, buffer, buffer.Length))
                {
                    int error = Marshal.GetLastPInvokeError();
                    if (error == noMoreFiles) yield break;
                    if (!started) break;
                    throw new IOException($"Directory enumeration failed (Windows error {error}).");
                }
                started = true;
                int offset = 0;
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    var record = MemoryMarshal.Read<DirectoryRecord>(buffer.AsSpan(offset));
                    int remaining = buffer.Length - offset;
                    if (record.Next != 0 && (record.Next < Header || record.Next > remaining - Header) ||
                        record.Length <= 0 || (record.Length & 1) != 0 ||
                        record.Length > (record.Next == 0 ? remaining : record.Next) - Header)
                        throw new IOException("Invalid NTFS directory record.");
                    var name = MemoryMarshal.Cast<byte, char>(buffer.AsSpan(offset + Header, record.Length));
                    if (name is not "." and not "..")
                    {
                        if (LocalStorage.Exclude(name, record.Attributes, ignoreCloud) ||
                            record.Modified < 0 || record.Modified > DateTime.MaxValue.Ticks - FileTimeEpoch)
                            yield return (null, 0);
                        else
                        {
                            bool directory = (record.Attributes & FileAttributes.Directory) != 0;
                            var entry = new StorageItem(name.ToString(), folder, directory, directory ? 0 : record.Size,
                                record.Modified + FileTimeEpoch,
                                hidden: (record.Attributes & FileAttributes.Hidden) != 0);
                            yield return (entry, directory || record.Id == -1 ? 0 : record.Id);
                        }
                    }
                    if (record.Next == 0) break;
                    offset += record.Next;
                }
            }
            // If the driver cannot supply IDs, preserve the normal enumeration
            // and never guess identity from matching file sizes or names.
            foreach (var item in storage.Read(folder, ignoreCloud, token)) yield return (item, 0);
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
    }

    // Windows FILE_ID_BOTH_DIR_INFO. The UTF-16 name begins after FileId.
    private static readonly long FileTimeEpoch = DateTime.FromFileTimeUtc(0).Ticks;
    private const int Header = 104;
    [StructLayout(LayoutKind.Explicit, Size = Header)]
    private struct DirectoryRecord
    {
        [FieldOffset(0)] public int Next;
        [FieldOffset(24)] public long Modified;
        [FieldOffset(40)] public long Size;
        [FieldOffset(56)] public FileAttributes Attributes;
        [FieldOffset(60)] public int Length;
        [FieldOffset(96)] public long Id;
    }

    [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, int access, FileShare share, nint security,
        int disposition, int flags, nint template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int infoClass,
        [Out] byte[] buffer, int size);
}
