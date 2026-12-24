using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Uri = Android.Net.Uri;

namespace DarkMatterAtlas;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode |
        ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    private const int FolderRequest = 141;
    private TaskCompletionSource<Uri?>? pending;

    public Task<Uri?> PickTreeAsync(bool localOnly)
    {
        var request = new Intent(Intent.ActionOpenDocumentTree);
        request.PutExtra(Intent.ExtraLocalOnly, localOnly);
        request.AddFlags(ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantWriteUriPermission |
            ActivityFlags.GrantPersistableUriPermission);
        pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        StartActivityForResult(request, FolderRequest);
        return pending.Task;
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode == FolderRequest)
        {
            pending?.TrySetResult(resultCode == Result.Ok ? data?.Data : null);
            pending = null;
        }
    }
}
