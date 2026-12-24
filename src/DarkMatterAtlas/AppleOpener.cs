#if IOS || MACCATALYST
using DarkMatterAtlas.Core;
using Foundation;
using UIKit;
using UniformTypeIdentifiers;

namespace DarkMatterAtlas;

internal static partial class SystemOpener
{
    private static UIDocumentInteractionController? chooser;

    private static async partial Task LaunchAsync(IStorage storage, StorageItem item, OpenTarget target)
    {
        var selected = target == OpenTarget.FileManager && !item.IsFolder ? item.Parent! : item;
        using var url = NSUrl.FromFilename(selected.Path);
        var host = Platform.GetCurrentUIViewController() ?? throw new IOException("No active window.");
#if MACCATALYST
        if (target != OpenTarget.ChooseApp)
        {
            if (!await UIApplication.SharedApplication.OpenUrlAsync(url, new UIApplicationOpenUrlOptions()))
                throw new IOException(selected.IsFolder ? "Finder couldn’t open this folder." : "Try Open with… to select an app.");
            return;
        }
#else
        if (selected.IsFolder)
        {
            var files = new UIDocumentPickerViewController([UTTypes.Item], false)
            {
                DirectoryUrl = url,
                AllowsMultipleSelection = false
            };
            await host.PresentViewControllerAsync(files, true);
            return;
        }
#endif
        var view = host.View ?? throw new IOException("No active view.");
        chooser = UIDocumentInteractionController.FromUrl(url);
        if (!chooser.PresentOpenInMenu(view.Bounds, view, true))
            throw new IOException("No installed app can open this file type.");
    }
}
#endif
