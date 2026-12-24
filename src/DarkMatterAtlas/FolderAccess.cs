using DarkMatterAtlas.Core;
#if ATLAS_DESKTOP
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
#endif
#if IOS || MACCATALYST
using Foundation;
using UIKit;
using UniformTypeIdentifiers;
#endif

namespace DarkMatterAtlas;

internal sealed class FolderAccess(IStorage storage, Action? release = null, Func<string?>? bookmark = null) : IDisposable
{
    public IStorage Storage { get; } = storage;
    public void Dispose() => release?.Invoke();

#if ATLAS_DESKTOP
    public static string AppDirectory => Directory.CreateDirectory(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DarkMatterAtlas")).FullName;
#else
    public static string AppDirectory => FileSystem.AppDataDirectory;
#endif

    public ScanLocation Location()
    {
#if ANDROID
        if (Storage is AndroidStorage documents)
        {
            var resolver = Android.App.Application.Context.ContentResolver!;
            try { resolver.TakePersistableUriPermission(documents.Tree, Grants); }
            catch (Java.Lang.SecurityException) { /* SE 12-22-26 Some providers only grant session access. */ }
            return new(Storage.Root.Path, documents.Tree.ToString());
        }
#endif
        return new(Storage.Root.Path, bookmark?.Invoke());
    }

    public static FolderAccess Reopen(ScanLocation place)
    {
#if ANDROID
        if (place.AccessData != null)
        {
            var tree = Android.Net.Uri.Parse(place.AccessData);
            if (tree?.Scheme != "content") throw new IOException("Choose the folder again to renew access.");
            return new(new AndroidStorage(tree));
        }
#elif IOS || MACCATALYST
        if (place.AccessData != null)
        {
            using var data = NSData.FromArray(Convert.FromBase64String(place.AccessData));
            var url = NSUrl.FromBookmarkData(data, NSUrlBookmarkResolutionOptions.WithoutUI, null, out _, out _);
            if (url?.Path == null) throw new IOException("Choose the folder again to renew access.");
            return OpenAppleFolder(url);
        }
#endif
        return new(new LocalStorage(place.Path));
    }

    public static void Forget(ScanLocation place)
    {
#if ANDROID
        var resolver = Android.App.Application.Context.ContentResolver!;
        var tree = Android.Net.Uri.Parse(place.AccessData);
        if (tree != null && resolver.PersistedUriPermissions?.Any(p => p.Uri?.Equals(tree) == true) == true)
            resolver.ReleasePersistableUriPermission(tree, Grants);
#endif
    }

#if ANDROID
    // SE 12-24-26 Resolve the primary volume for this Android user, never a hard-coded /sdcard alias.
    public static string PhoneRoot()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(30))
            throw new PlatformNotSupportedException("Choose a folder on this version of Android.");
        var manager = Android.App.Application.Context.GetSystemService(Android.Content.Context.StorageService)
            as Android.OS.Storage.StorageManager;
        return manager?.PrimaryStorageVolume?.Directory?.AbsolutePath
            ?? throw new IOException("Shared phone storage is unavailable. Choose a folder instead.");
    }

    private const Android.Content.ActivityFlags Grants =
        Android.Content.ActivityFlags.GrantReadUriPermission | Android.Content.ActivityFlags.GrantWriteUriPermission;
#elif IOS || MACCATALYST
    private static FolderAccess OpenAppleFolder(NSUrl url)
    {
        bool scoped = url.StartAccessingSecurityScopedResource();
        return new(new LocalStorage(url.Path!), scoped ? url.StopAccessingSecurityScopedResource : null, () =>
        {
            using var data = url.CreateBookmarkData(NSUrlBookmarkCreationOptions.MinimalBookmark, null, null, out _);
            return data == null ? null : Convert.ToBase64String(data.ToArray());
        });
    }
#endif

    // SE 12-24-26 Read volume metadata only. Folder shortcuts never contribute a second copy of a drive.
    public static IReadOnlyList<DriveRow> Drives(bool ignoreCloud, CancellationToken token)
    {
        var choices = new List<DriveRow>();
#if WINDOWS || MACCATALYST || ATLAS_DESKTOP
        foreach (var drive in DriveInfo.GetDrives())
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (ignoreCloud && drive.DriveType == DriveType.Network) continue;
                if (drive.DriveType is DriveType.Unknown or DriveType.NoRootDirectory or DriveType.Ram || !drive.IsReady) continue;
                if (!OperatingSystem.IsWindows() && drive.Name != "/" &&
                    !drive.Name.StartsWith("/Volumes/") && !drive.Name.StartsWith("/media/") &&
                    !drive.Name.StartsWith("/mnt/") && !drive.Name.StartsWith("/run/media/")) continue;
                var label = drive.VolumeLabel;
                if (ignoreCloud && (LocalStorage.CloudName(label) || LocalStorage.CloudName(Path.GetFileName(drive.Name)))) continue;
                string title = string.IsNullOrWhiteSpace(label) || label == drive.Name ? drive.Name : $"{drive.Name}   {label}";
                choices.Add(new(title, drive.Name, VolumeSpace.Read(new StorageItem(drive.Name, null, true))));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException) { continue; }
        }
#endif
#if ATLAS_DESKTOP
        choices.Add(new("Home", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), null, true));
        if (OperatingSystem.IsMacOS()) choices.Add(new("Volumes", "/Volumes", null, true));
#endif
        choices.Add(new("App storage", AppDirectory, VolumeSpace.Read(new StorageItem(AppDirectory, null, true)), true));
        return choices;
    }

    public static async Task<FolderAccess?> PickAsync(bool ignoreCloud)
    {
#if WINDOWS
        var picker = new Windows.Storage.Pickers.FolderPicker();
        picker.FileTypeFilter.Add("*");
        var window = (Microsoft.UI.Xaml.Window)Application.Current!.Windows[0].Handler!.PlatformView!;
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(window));
        var folder = await picker.PickSingleFolderAsync();
        return folder == null ? null : new FolderAccess(new LocalStorage(folder.Path));
#elif ANDROID
        var activity = (MainActivity)Platform.CurrentActivity!;
        var uri = await activity.PickTreeAsync(ignoreCloud);
        return uri == null ? null : new FolderAccess(new AndroidStorage(uri));
#elif IOS || MACCATALYST
        var result = new TaskCompletionSource<FolderAccess?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var picker = new UIDocumentPickerViewController([UTTypes.Folder], false);
        picker.AllowsMultipleSelection = false;
        picker.ModalPresentationStyle = UIModalPresentationStyle.FullScreen;
        picker.WasCancelled += (_, _) => result.TrySetResult(null);
        picker.DidPickDocumentAtUrls += (_, args) =>
        {
            var url = args.Urls.FirstOrDefault();
            if (url?.Path == null) { result.TrySetResult(null); return; }
            result.TrySetResult(OpenAppleFolder(url));
        };
        var host = Platform.GetCurrentUIViewController() ?? throw new IOException("No active window.");
        await host.PresentViewControllerAsync(picker, true);
        var access = await result.Task;
        GC.KeepAlive(picker);
        return access;
#elif ATLAS_DESKTOP
        var desktop = Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
        var provider = desktop?.MainWindow?.StorageProvider ?? throw new IOException("No active desktop window.");
        var selection = await provider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Choose folder", AllowMultiple = false
        });
        using var folder = selection.FirstOrDefault();
        if (folder == null) return null;
        var path = folder.TryGetLocalPath() ?? throw new IOException("Choose a mounted filesystem folder.");
        return new(new LocalStorage(path));
#else
        await Task.Yield();
        throw new PlatformNotSupportedException();
#endif
    }
}
