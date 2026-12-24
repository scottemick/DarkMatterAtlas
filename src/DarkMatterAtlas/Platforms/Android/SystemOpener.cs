using Android.Content;
using FileProvider = AndroidX.Core.Content.FileProvider;
using DarkMatterAtlas.Core;

namespace DarkMatterAtlas;

internal static partial class SystemOpener
{
    private static async partial Task LaunchAsync(IStorage storage, StorageItem item, OpenTarget target)
    {
        var activity = Platform.CurrentActivity ?? throw new IOException("No active window.");
        var selected = target == OpenTarget.FileManager && !item.IsFolder ? item.Parent! : item;
        var uri = storage is AndroidStorage provider
            ? provider.Document(selected)
            : FileProvider.GetUriForFile(activity, activity.PackageName + ".fileProvider", new Java.IO.File(selected.Path))
                ?? throw new IOException("This file cannot be opened outside Atlas.");

        var mime = selected.IsFolder ? "vnd.android.document/directory" :
            await Task.Run(() => activity.ContentResolver?.GetType(uri)) ?? "*/*";
        var view = new Intent(Intent.ActionView);
        view.SetDataAndType(uri, mime);
        view.AddFlags(ActivityFlags.GrantReadUriPermission);
        try
        {
            var intent = target == OpenTarget.ChooseApp ? Intent.CreateChooser(view, "Open with") : view;
            activity.StartActivity(intent);
        }
        catch (ActivityNotFoundException)
        {
            throw new IOException(selected.IsFolder
                ? "No file manager can browse this provider."
                : "No installed app can open this file type.");
        }
    }
}
