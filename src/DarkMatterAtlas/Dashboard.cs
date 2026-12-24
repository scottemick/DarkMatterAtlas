using DarkMatterAtlas.Core;

namespace DarkMatterAtlas;

public enum OpenTarget { DefaultApp, ChooseApp, FileManager }
public enum ItemAction { Move, Trash, Delete, Compress, CompressToTrash, Restore }

public sealed record UsageRow(string Name, string Location, bool IsFolder, long Bytes, int Skipped, bool InTrash,
    bool Hidden = false, bool Partial = false, bool HasOtherNames = false, int ExtraLinks = 0);

public sealed record DriveRow(string Title, string Path, VolumeSpace? Space, bool Shortcut = false);

public sealed record Dashboard(
    string? Path, bool CanGoUp, Listing Listing, bool IgnoreCloud,
    long Bytes, int Files, int Folders, int Skipped,
    IReadOnlyList<UsageRow> Rows, int Offset, int Count,
    bool Busy, bool CanCancel, string Status, bool CanTrash, bool CanCompressToTrash = false,
    string[]? RecentPaths = null, bool CanShowFolder = true, FileFilter? Filter = null,
    bool ShowHidden = true, FolderReport? Report = null, long FullBytes = 0, VolumeSpace? Space = null,
    IReadOnlyList<DriveRow>? Drives = null);

public interface IDashboardActions
{
    Task PickAsync();
#if ANDROID
    Task ScanPhoneAsync();
#endif
    Task ScanLocationAsync(string path);
    Task DrivesAsync();
    Task CloseDrivesAsync();
    Task ScanDriveAsync(DriveRow drive);
    Task RefreshAsync();
    Task UpAsync();
    Task OpenAsync(UsageRow row);
    Task OpenExternalAsync(UsageRow? row, OpenTarget target);
    Task ListAsync(Listing listing);
    Task FilterAsync(FileFilter filter, bool showHidden);
    Task PageAsync(int direction);
    Task IgnoreCloudAsync(bool enabled);
    Task ApplyAsync(UsageRow row, ItemAction action);
    void Cancel();
}
