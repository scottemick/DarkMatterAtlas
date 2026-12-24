using DarkMatterAtlas.Core;
using Windows.Storage;
using Windows.System;
using Launcher = Windows.System.Launcher;

namespace DarkMatterAtlas;

internal static partial class SystemOpener
{
    private static async partial Task LaunchAsync(IStorage storage, StorageItem item, OpenTarget target)
    {
        if (target == OpenTarget.FileManager)
        {
            var folder = await StorageFolder.GetFolderFromPathAsync(item.IsFolder ? item.Path : item.Parent!.Path);
            var options = new FolderLauncherOptions();
            if (!item.IsFolder) options.ItemsToSelect.Add(await StorageFile.GetFileFromPathAsync(item.Path));
            if (!await Launcher.LaunchFolderAsync(folder, options))
                throw new IOException("Windows couldn’t open this location in File Explorer.");
            return;
        }

        var file = await StorageFile.GetFileFromPathAsync(item.Path);
        var settings = new LauncherOptions { DisplayApplicationPicker = target == OpenTarget.ChooseApp };
        if (!await Launcher.LaunchFileAsync(file, settings) && !settings.DisplayApplicationPicker)
            throw new IOException("Windows couldn’t open this file. Try Open with… to choose an app.");
    }
}
