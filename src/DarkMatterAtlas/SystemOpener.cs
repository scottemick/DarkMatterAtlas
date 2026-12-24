using DarkMatterAtlas.Core;

namespace DarkMatterAtlas;

internal static partial class SystemOpener
{
    public static bool CanShowFolder(IStorage? storage) =>
        !OperatingSystem.IsAndroid() || storage is not LocalStorage;

    public static string FolderLabel =>
        OperatingSystem.IsWindows() ? "Open in Explorer" :
        OperatingSystem.IsMacCatalyst() || OperatingSystem.IsMacOS() ? "Open in Finder" :
        OperatingSystem.IsIOS() ? "Browse in Files" : "Open in file manager";

    public static string ContainingFolderLabel =>
        OperatingSystem.IsWindows() ? "Show in Explorer" :
        OperatingSystem.IsIOS() ? "Browse folder in Files" : "Open containing folder";

    public static OpenTarget PrimaryTarget =>
        OperatingSystem.IsIOS() && !OperatingSystem.IsMacCatalyst() ? OpenTarget.ChooseApp : OpenTarget.DefaultApp;

    public static string OpenLabel => PrimaryTarget == OpenTarget.ChooseApp ? "Open with…" : "Open";
    public static bool HasSeparateChooser => OperatingSystem.IsWindows() || OperatingSystem.IsAndroid() || OperatingSystem.IsMacCatalyst();

    internal static async Task OpenAsync(IStorage storage, StorageItem item, OpenTarget target,
        bool ignoreCloud, CancellationToken token)
    {
        if (item.IsFolder && target != OpenTarget.FileManager)
            throw new IOException("Choose a file to open in another app.");

        // SE 12-22-26 Recheck the selected entry without walking its children or rescanning the drive.
        if (storage is LocalStorage)
            await Task.Run(() => LocalStorage.CheckForOpen(item, ignoreCloud), token);
        token.ThrowIfCancellationRequested();
        await LaunchAsync(storage, item, target);
    }

    private static partial Task LaunchAsync(IStorage storage, StorageItem item, OpenTarget target);
}
