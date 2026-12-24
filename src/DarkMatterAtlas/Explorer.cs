using DarkMatterAtlas.Core;
using System.Diagnostics;

namespace DarkMatterAtlas;

internal sealed class Explorer : IDashboardActions, IDisposable
{
    private int PageSize => listing == Listing.Top100 ? FolderReport.TopFileLimit : 50;
    private readonly RecentLocations recent;
    private readonly Task historyLoaded;
    private FolderAccess? access;
    private StorageItem? current;
    private FolderReport report = new();
    private VolumeSpace? space;
    private IReadOnlyList<DriveRow>? drives;
    private bool driveIgnoreCloud;
    private FileFilter fileFilter = FileFilter.All;
    private bool showHidden = true;
    private readonly Dictionary<UsageRow, StorageItem> visible = new(ReferenceEqualityComparer.Instance);
    private Listing listing;
    private int offset;
    private bool ignoreCloud = true;
    private CancellationTokenSource? operation;
    private bool disposed;
    private string status = "";

    public MainPage Page { get; }

    public Explorer(RecentLocations? history = null)
    {
        recent = history ?? new RecentLocations(Path.Combine(FolderAccess.AppDirectory, "recent-scans.json"));
        historyLoaded = recent.LoadAsync();
        Page = new MainPage(this);
        Page.Loaded += OnLoaded;
        Render();
    }

    private async void OnLoaded(object? sender, EventArgs args)
    {
        Page.Loaded -= OnLoaded;
        await historyLoaded;
        if (operation == null && recent.Places.Count > 0) Render();
    }

    private void Render()
    {
        if (disposed) return;
        visible.Clear();
        foreach (var item in report.Items.Skip(offset).Take(PageSize))
            visible.Add(new(item.Name, item.Path, item.IsFolder, report.ForItem(item).Bytes, item.Skipped,
                item.Parent?.Name == FileActions.TrashName, item.IsHidden, !report.IncludesWholeItem(item),
                item.HasOtherNames, item.ExtraLinks), item);
        var summary = current is { ExtraLinks: > 0 }
            ? $"{status}   ·   {current.ExtraLinks:N0} extra hard link{(current.ExtraLinks == 1 ? "" : "s")} excluded"
            : status;
        Page.Render(new(current?.Path, current?.Parent != null, listing, drives == null ? ignoreCloud : driveIgnoreCloud,
            report.Total.Bytes, report.Total.Files, report.Total.Folders, current?.Skipped ?? 0,
            visible.Keys.ToArray(), offset, report.Items.Count, false, false, summary, true, access?.Storage is LocalStorage,
            recent.Places.Select(x => x.Path).ToArray(), SystemOpener.CanShowFolder(access?.Storage),
            fileFilter, showHidden, report, current?.Bytes ?? 0, space, drives));
    }

    private void Busy(string path, string message, bool canCancel = true)
    {
        if (!disposed)
            Page.Render(new(path, false, listing, ignoreCloud, 0, 0, 0, 0, [], 0, 0, true, canCancel, message, false));
    }

    private async Task RunAsync(Func<CancellationToken, Task> work, bool refreshView = true)
    {
        if (operation != null || disposed) return;
        using var active = new CancellationTokenSource();
        operation = active;
        try { await work(active.Token); }
        catch (OperationCanceledException) { status = "Cancelled"; }
        catch (Exception ex)
        {
            if (refreshView) status = "Couldn’t finish. Refresh to check the latest contents.";
            if (!disposed) await Page.DisplayAlertAsync("DarkMatter Atlas", ex.Message, "OK");
        }
        finally
        {
            operation = null;
            if (refreshView) Render();
        }
    }

    public void Cancel() => operation?.Cancel();

#if ANDROID
    public Task ScanPhoneAsync() => RunAsync(async token =>
    {
        var storage = new LocalStorage(FolderAccess.PhoneRoot());
        await ScanAsync(new FolderAccess(storage), drives == null ? ignoreCloud : driveIgnoreCloud, token);
        drives = null;
    });

    // SE 12-24-26 Recheck permission for refresh and recent locations as well as the first scan.
    private async Task CheckPhoneAccessAsync(string path, CancellationToken token)
    {
        if (path == FolderAccess.AppDirectory) return;
        if (!OperatingSystem.IsAndroidVersionAtLeast(30) || path != FolderAccess.PhoneRoot())
            throw new IOException("Choose this folder again using the Android folder picker.");
        if (Android.OS.Environment.IsExternalStorageManager) return;
        if (!await Page.DisplayAlertAsync("Scan phone storage?",
            "Android’s All files access lets Atlas read and change shared files. Scanning only reads file names, sizes and other metadata on this phone. File changes require confirmation.\n\n" +
            "Turn on access for DarkMatter Atlas, then go back to start scanning. For access to just one folder, cancel and use Choose folder.",
            "Open settings", "Cancel")) throw new OperationCanceledException();
        token.ThrowIfCancellationRequested();
        if (Platform.CurrentActivity is not MainActivity activity)
            throw new IOException("Return to Atlas and try again.");
        if (!await activity.RequestPhoneStorageAsync()) throw new OperationCanceledException();
    }
#endif

    public Task PickAsync() => RunAsync(async token =>
    {
        // SE 12-24-26 Keep the storage overview and its filter when the picker is cancelled.
        bool ignore = drives == null ? ignoreCloud : driveIgnoreCloud;
        if (await FolderAccess.PickAsync(ignore) is not { } folder) return;
        await ScanAsync(folder, ignore, token);
        drives = null;
    });

    public Task ScanLocationAsync(string path) => RunAsync(async token =>
    {
        await historyLoaded;
        var place = recent.Find(path) ?? new ScanLocation(RecentLocations.ParsePath(path));
        var folder = FolderAccess.Reopen(place);
        await ScanAsync(folder, ignoreCloud, token);
    });

    public Task DrivesAsync() => LoadDrivesAsync(drives == null ? ignoreCloud : driveIgnoreCloud);

    private Task LoadDrivesAsync(bool ignore) => RunAsync(async token =>
    {
        Busy(MainPage.MobileStorage ? "Storage" : "All drives", "Reading available space…");
        var result = await Task.Run(() => FolderAccess.Drives(ignore, token), token).WaitAsync(token);
        token.ThrowIfCancellationRequested();
        driveIgnoreCloud = ignore;
        drives = result;
    });

    public Task CloseDrivesAsync() => RunAsync(_ =>
    {
        drives = null;
        return Task.CompletedTask;
    });

    public Task ScanDriveAsync(DriveRow drive) => RunAsync(async token =>
    {
        if (drives?.Contains(drive) != true) return;
        await ScanAsync(new FolderAccess(new LocalStorage(drive.Path)), driveIgnoreCloud, token);
        drives = null;
    });

    public Task RefreshAsync() => RunAsync(token => access == null ? Task.CompletedTask : ScanAsync(access, ignoreCloud, token));

    public Task IgnoreCloudAsync(bool enabled) => drives != null ? LoadDrivesAsync(enabled) : RunAsync(async token =>
    {
        if (access == null) ignoreCloud = enabled;
        else if (enabled != ignoreCloud) await ScanAsync(access, enabled, token);
    });

    private async Task ScanAsync(FolderAccess next, bool filter, CancellationToken token, string? outcome = null)
    {
        bool accepted = false, scanning = true;
        var path = next.Storage.Root.Path;
        var clock = Stopwatch.StartNew();
        try
        {
#if ANDROID
            if (next.Storage is LocalStorage) await CheckPhoneAccessAsync(path, token);
            token.ThrowIfCancellationRequested();
            clock.Restart();
#endif
            Busy(path, "Reading folder sizes…");
            var progress = new Progress<ScanProgress>(p =>
            {
                if (scanning && operation?.Token == token)
                    Busy(path, $"{p.Files:N0} files   ·   {p.Folders:N0} folders   ·   {p.Skipped:N0} skipped");
            });
            var root = await StorageScanner.ScanAsync(next.Storage, filter, progress, token);
            scanning = false;
            var target = root;
            if (access == next && current != null)
            {
                var names = new Stack<string>();
                for (var item = current; item.Parent != null; item = item.Parent) names.Push(item.Name);
                foreach (var name in names)
                {
                    var child = target.Children.FirstOrDefault(x => x.IsFolder && x.Name == name);
                    if (child == null) break;
                    target = child;
                }
            }
            await ShowAsync(target, access == next ? listing : Listing.Contents, token);
            if (next != access) access?.Dispose();
            access = next;
            accepted = true;
            ignoreCloud = filter;
            status = outcome ?? $"Scanned in {clock.Elapsed.TotalSeconds:N2} s";
            await RememberAsync(next);
        }
        finally
        {
            scanning = false;
            if (!accepted && access != next) next.Dispose();
        }
    }

    private async Task RememberAsync(FolderAccess folder)
    {
        try
        {
            await historyLoaded;
            var place = folder.Location();
            var removed = await recent.RememberAsync(place);
            if (removed?.AccessData != null && removed.AccessData != place.AccessData)
                FolderAccess.Forget(removed);
        }
        catch (Exception ex)
        {
            // SE 12-22-26 The scan succeeded even if the OS denied persistence.
            Debug.WriteLine(ex);
            status += " · Couldn’t save recent locations";
        }
    }

    public Task FilterAsync(FileFilter filter, bool includeHidden) => RunAsync(async token =>
    {
        if (current == null) return;
        var folder = current;
        if (!includeHidden)
        {
            for (var part = current; part.Parent != null; part = part.Parent)
                if (part.IsHidden) folder = part.Parent;
        }
        await ShowAsync(folder, listing, token, filter, includeHidden);
    });

    private async Task ShowAsync(StorageItem folder, Listing view, CancellationToken token,
        FileFilter? filter = null, bool? includeHidden = null)
    {
        var types = filter ?? fileFilter;
        bool hidden = includeHidden ?? showHidden;
        Busy(folder.Path, "Ranking by size…");
        // SE 12-24-26 Keep volume queries off the UI thread and publish them with the matching report.
        var (next, volume) = await Task.Run(() =>
            (FolderReport.Build(folder, view, types, hidden, token), VolumeSpace.Read(folder)), token);
        token.ThrowIfCancellationRequested();
        current = folder;
        report = next;
        space = volume;
        fileFilter = types;
        showHidden = hidden;
        listing = view;
        offset = 0;
        status = view is Listing.Files or Listing.Top100 ? "Including subfolders" : "Largest first";
    }

    public Task OpenAsync(UsageRow row) => RunAsync(token =>
        visible.TryGetValue(row, out var item) && item.IsFolder ? ShowAsync(item, Listing.Contents, token) : Task.CompletedTask);

    public Task OpenExternalAsync(UsageRow? row, OpenTarget target) => RunAsync(async token =>
    {
        var item = row == null ? current : visible.GetValueOrDefault(row);
        if (item == null || access == null) return;
        await SystemOpener.OpenAsync(access.Storage, item, target, ignoreCloud, token);
    }, refreshView: false);

    public Task UpAsync() => RunAsync(token =>
        current?.Parent is { } parent ? ShowAsync(parent, Listing.Contents, token) : Task.CompletedTask);

    public Task ListAsync(Listing mode) => RunAsync(token =>
        current == null ? Task.CompletedTask : ShowAsync(current, mode, token));

    public Task PageAsync(int direction)
    {
        if (operation == null && offset + direction * PageSize is >= 0 and var position && position < report.Items.Count)
        {
            offset = position;
            Render();
        }
        return Task.CompletedTask;
    }

    public Task ApplyAsync(UsageRow row, ItemAction action) => RunAsync(async token =>
    {
        if (access == null || !visible.TryGetValue(row, out var item)) return;
        if (!report.IncludesWholeItem(item))
            throw new IOException("Some contents are filtered out. Clear the filters before changing the whole folder.");
        FileActions.RequireComplete(item);
        using var destination = action == ItemAction.Move ? await FolderAccess.PickAsync(ignoreCloud) : null;
        if (action == ItemAction.Move && destination == null) return;
        string verb = action switch
        {
            ItemAction.Restore => "Restore",
            ItemAction.CompressToTrash => "Compress to Trash",
            ItemAction.Trash => "Move to Atlas Trash",
            ItemAction.Delete => "Delete permanently",
            ItemAction.Compress => "Create .7z archive",
            _ => "Move"
        };
        string detail = action switch
        {
            ItemAction.Restore => "Restores the item to its original folder. Existing files will not be replaced.",
            ItemAction.CompressToTrash => "After verifying the .7z copy in .Atlas Trash, remove the original. Restore from that folder later. Only file contents and names are preserved. No automatic expiry.",
            ItemAction.Trash => "Moves to .Atlas Trash in the same folder. To restore, open it and move the item back. This keeps the space in use.",
            ItemAction.Delete => "This cannot be undone. It includes all contents and may affect synced copies.",
            ItemAction.Compress => "Creates a compressed copy beside the original and keeps the original.",
            _ => $"Destination: {destination!.Storage.Root.Path}"
        };
        if (item.HasOtherNames)
            detail += "\n\nThis file has other hard links. Removing one name won’t free its space while another link remains.";
        if (!await Page.DisplayAlertAsync(verb + "?", $"{row.Location}\n\n{item.Files:N0} files · {item.Bytes:N0} bytes\n\n{detail}", verb, "Cancel")) return;

        Busy(row.Location, verb + "…", action is ItemAction.Compress or ItemAction.CompressToTrash or ItemAction.Restore);
        await Task.Run(async () =>
        {
#if ANDROID
            if (access.Storage is AndroidStorage documents)
            {
                await documents.ApplyAsync(item, action, destination?.Storage, ignoreCloud, token);
                return;
            }
#endif
            switch (action)
            {
                case ItemAction.Move when destination?.Storage is LocalStorage local:
                    FileActions.Move(item, local.Root.Path, ignoreCloud);
                    break;
                case ItemAction.CompressToTrash: await CompressedTrash.StoreAsync(item, ignoreCloud, token); break;
                case ItemAction.Restore: await CompressedTrash.RestoreAsync(item, ignoreCloud, token); break;
                case ItemAction.Trash: FileActions.Trash(item, ignoreCloud); break;
                case ItemAction.Delete: FileActions.Delete(item, ignoreCloud); break;
                case ItemAction.Compress: await FileActions.CompressAsync(item, ignoreCloud, token); break;
                default: throw new IOException("Choose a folder on the same storage provider.");
            }
        }, token);
        report = new();
        offset = 0;
        try { await ScanAsync(access, ignoreCloud, token, verb + " completed"); }
        catch { current = null; throw; }
    });

    public void Dispose()
    {
        disposed = true;
        Cancel();
        access?.Dispose();
    }
}
