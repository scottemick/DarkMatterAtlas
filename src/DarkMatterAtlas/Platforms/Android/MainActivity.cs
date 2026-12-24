using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Settings = Android.Provider.Settings;
using Uri = Android.Net.Uri;

namespace DarkMatterAtlas;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode |
        ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    private const int FolderRequest = 141;
    private const int StorageRequest = 142;
    private TaskCompletionSource<Uri?>? pending;
    private TaskCompletionSource<bool>? storageRequest;

    // SE 12-24-26 The document picker cannot grant the shared storage root. Only the
    // user's choice in Settings authorizes this scan. The activity result code is unreliable.
    public async Task<bool> RequestPhoneStorageAsync()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(30)) return false;
        if (Android.OS.Environment.IsExternalStorageManager) return true;
        if (storageRequest != null) throw new InvalidOperationException("Storage settings are already open.");
        storageRequest = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            try
            {
                using var settings = new Intent(Settings.ActionManageAppAllFilesAccessPermission,
                    Uri.Parse("package:" + PackageName));
                StartActivityForResult(settings, StorageRequest);
            }
            catch (ActivityNotFoundException)
            {
                using var settings = new Intent(Settings.ActionManageAllFilesAccessPermission);
                StartActivityForResult(settings, StorageRequest);
            }
            await storageRequest.Task;
            return Android.OS.Environment.IsExternalStorageManager;
        }
        finally { storageRequest = null; }
    }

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
        if (requestCode == StorageRequest)
            storageRequest?.TrySetResult(true);
        else if (requestCode == FolderRequest)
        {
            pending?.TrySetResult(resultCode == Result.Ok ? data?.Data : null);
            pending = null;
        }
    }
}
