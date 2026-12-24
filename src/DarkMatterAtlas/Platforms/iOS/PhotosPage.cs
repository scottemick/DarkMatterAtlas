using CoreGraphics;
using DarkMatterAtlas.Core;
using Photos;
using PhotosUI;

namespace DarkMatterAtlas;

public sealed partial class MainPage
{
    private Button PhotosButton() => Button("Scan photos & videos", async () =>
    {
        var page = new PhotosPage();
        await Navigation.PushModalAsync(page);
        await page.ScanAsync();
    }, true);

    // SE 12-24-26 This view owns a read-only Photos session. Closing it restores
    // the existing folder results without saving media identifiers in recents.
    private sealed class PhotosPage : ContentPage
    {
        private const int PageSize = 20;
        private readonly Grid layout = new() { RowDefinitions = [new(GridLength.Auto), new(GridLength.Star)] };
        private readonly VerticalStackLayout content = new() { Spacing = 10, Padding = new Thickness(16, 6, 16, 24) };
        private readonly ScrollView scroll;
        private readonly Button refresh;
        private CancellationTokenSource? scanning;
        private CancellationTokenSource images = new();
        private PhotoReport[]? reports;
        private PhotoKind kind;
        private bool top, limited, closed, selecting;
        private bool localOnly = !OperatingSystem.IsIOSVersionAtLeast(27);
        private int offset;

        public PhotosPage()
        {
            BackgroundColor = Ink;
            refresh = Button("Refresh", ScanAsync);
            var header = Pair(Text("Photos & videos", 21, White, true),
                new HorizontalStackLayout { Spacing = 6, Children = {
                    refresh, Button("Done", async () => await Navigation.PopModalAsync(), true) } });
            header.Margin = new Thickness(16, 12);
            layout.Add(header);
            scroll = new ScrollView { Content = content };
            layout.Add(scroll, 0, 1);
            Content = layout;
        }

        protected override void OnDisappearing()
        {
            if (!selecting)
            {
                closed = true;
                scanning?.Cancel();
                images.Cancel();
            }
            base.OnDisappearing();
        }

        private void ResetView()
        {
            images.Cancel();
            images.Dispose();
            images = new();
            content.Children.Clear();
            if (scroll.ScrollY > 0) _ = scroll.ScrollToAsync(0, 0, false);
        }

        public async Task ScanAsync()
        {
            if (scanning != null || closed) return;
            using var job = new CancellationTokenSource();
            scanning = job;
            refresh.IsEnabled = false;
            reports = null;
            ResetView();
            try
            {
                content.Add(Eyebrow("PHOTO LIBRARY"));
                var message = Text("Checking Photos access…", 16, White, true);
                content.Add(message);
                var access = PHPhotoLibrary.GetAuthorizationStatus(PHAccessLevel.ReadWrite);
                if (access == PHAuthorizationStatus.NotDetermined)
                    access = await PHPhotoLibrary.RequestAuthorizationAsync(PHAccessLevel.ReadWrite);
                job.Token.ThrowIfCancellationRequested();
                if (access is not (PHAuthorizationStatus.Authorized or PHAuthorizationStatus.Limited))
                {
                    message.Text = access == PHAuthorizationStatus.Restricted
                        ? "Photos access is restricted on this device."
                        : "Allow selected photos or your full library in Settings, then tap Refresh.";
                    if (access == PHAuthorizationStatus.Denied)
                        content.Add(Button("Open Settings", () => { AppInfo.ShowSettingsUI(); return Task.CompletedTask; }, true));
                    return;
                }
                limited = access == PHAuthorizationStatus.Limited;
                var meter = new ProgressBar { ProgressColor = Mint, HeightRequest = 6 };
                content.Add(meter);
                content.Add(Text(localOnly ? "Measuring local originals. Large videos may take a while." :
                    "Reading original sizes. No downloads from iCloud.", 14, Muted));
                content.Add(Button("Cancel scan", () => { job.Cancel(); return Task.CompletedTask; }));
                message.Text = "Reading your library…";
                var progress = new Progress<PhotoScanner.Progress>(p =>
                {
                    if (scanning != job || closed) return;
                    message.Text = $"{p.Done:N0} of {p.Total:N0} checked";
                    meter.Progress = p.Total == 0 ? 0 : (double)p.Done / p.Total;
                });
                reports = await PhotoScanner.ScanAsync(localOnly, progress, job.Token);
                job.Token.ThrowIfCancellationRequested();
                offset = 0;
                RenderResults();
            }
            catch (OperationCanceledException) { if (!closed) ShowError("Scan cancelled. Tap Refresh to try again."); }
            catch (Exception ex) { if (!closed) ShowError("Couldn’t scan Photos. " + ex.Message); }
            finally { scanning = null; refresh.IsEnabled = true; }
        }

        private void ShowError(string text)
        {
            ResetView();
            content.Add(Text(text, 15, White));
        }

        private async Task ChangeSelectionAsync()
        {
            if (Platform.GetCurrentUIViewController() is not { } host || scanning != null || selecting) return;
            try
            {
                selecting = true;
                await PHPhotoLibrary.SharedPhotoLibrary.PresentLimitedLibraryPickerAsync(host);
            }
            catch (Exception ex) { if (!closed) ShowError(ex.Message); return; }
            finally { selecting = false; }
            await ScanAsync();
        }

        private Task ChangeView(PhotoKind next, bool topOnly, int start = 0)
        {
            kind = next;
            top = topOnly;
            offset = start;
            RenderResults();
            return Task.CompletedTask;
        }

        private void RenderResults()
        {
            ResetView();
            var all = reports![(int)PhotoKind.All];
            var photos = reports[(int)PhotoKind.Photos];
            var videos = reports[(int)PhotoKind.Videos];
            var selected = reports[(int)kind];
            var stats = new VerticalStackLayout { Spacing = 8 };
            stats.Add(Eyebrow(limited ? "SELECTED PHOTOS ACCESS" : "PHOTO LIBRARY"));
            stats.Add(Pair(Text(Size(all.Bytes), 29, White, true), Text($"{all.Items.Length:N0} items", 14, Muted)));
            if (all.Bytes > 0)
            {
                var bar = new Grid { HeightRequest = 7, ColumnDefinitions = [
                    new(new GridLength((double)photos.Bytes / all.Bytes, GridUnitType.Star)),
                    new(new GridLength((double)videos.Bytes / all.Bytes, GridUnitType.Star))] };
                bar.Add(new BoxView { Color = Mint });
                bar.Add(new BoxView { Color = Palette[1] }, 1);
                stats.Add(bar);
            }
            stats.Add(Pair(Text($"Photos  {photos.Items.Length:N0}", 14, Mint), Text(Size(photos.Bytes), 14, White, true)));
            stats.Add(Pair(Text($"Videos  {videos.Items.Length:N0}", 14, Palette[1]), Text(Size(videos.Bytes), 14, White, true)));
            stats.Add(Text(localOnly ? "Local originals only. No iCloud downloads." :
                "Original sizes may include iCloud items. Actual space on this phone can differ.", 12, Muted));
            if (all.Unavailable > 0)
                stats.Add(Text($"{all.Unavailable:N0} sizes unavailable and excluded from totals.", 12, Palette[4]));
            content.Add(Card(stats, 14));
            if (limited) content.Add(Button("Manage selected photos", ChangeSelectionAsync));
            if (OperatingSystem.IsIOSVersionAtLeast(27))
                content.Add(Button(localOnly ? "Use library sizes" : "Measure local originals only",
                    () => { localOnly = !localOnly; return ScanAsync(); }));
            content.Add(Controls(Enum.GetValues<PhotoKind>().Select(k =>
                Button(k.ToString(), () => ChangeView(k, top), k == kind)).ToArray()));
            content.Add(Controls(Button("Largest first", () => ChangeView(kind, false), !top),
                Button("Top 100", () => ChangeView(kind, true), top)));
            int count = top ? selected.TopCount : selected.Items.Length;
            if (count == 0)
            {
                content.Add(Text(selected.Items.Length > 0 ? "No measured sizes. Tap Largest first to show unavailable items." :
                    "No items in this selection.", 14, Muted));
                return;
            }
            int end = Math.Min(count, offset + PageSize);
            content.Add(Text($"{offset + 1:N0}–{end:N0} of {count:N0}   ·   {Size(top ? selected.TopBytes : selected.Bytes)} combined", 13, Muted));
            for (int i = offset; i < end; i++) content.Add(MediaRow(selected.Items[i], i + 1));
            if (count > PageSize)
                content.Add(Controls(Button("Previous", () => ChangeView(kind, top, offset - PageSize), enabled: offset > 0),
                    Button("Next", () => ChangeView(kind, top, end), enabled: end < count)));
        }

        private View MediaRow(PhotoItem item, int rank)
        {
            var preview = new Image { WidthRequest = 54, HeightRequest = 54, Aspect = Aspect.AspectFill };
            var tile = new Grid { WidthRequest = 54, HeightRequest = 54, BackgroundColor = Ink };
            tile.Add(Text($"#{rank}", 12, Muted));
            tile.Add(preview);
            _ = LoadPreviewAsync(item.Id, preview, 160, images.Token);
            var name = Text($"#{rank}  {item.Name}", 14, White, true);
            name.LineBreakMode = LineBreakMode.MiddleTruncation;
            name.MaxLines = 1;
            var info = new VerticalStackLayout { Spacing = 3, VerticalOptions = LayoutOptions.Center };
            info.Add(name);
            info.Add(Text(Describe(item), 12, Muted));
            info.Add(Text(item.Bytes is long size ? Size(size) : "Size unavailable", 14, Mint, true));
            var row = Card(Split(tile, info, GridLength.Auto, GridLength.Star, 12), 10);
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) => ShowPreview(item);
            row.GestureRecognizers.Add(tap);
            return row;
        }

        private static string Describe(PhotoItem item)
        {
            var label = item.Video ? "Video" : item.Live ? "Live Photo" : "Photo";
            if (item.Video && double.IsFinite(item.Seconds) && item.Seconds > 0)
            {
                var time = TimeSpan.FromSeconds(Math.Round(item.Seconds));
                label += time.TotalHours >= 1 ? $" · {(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}"
                    : $" · {time.Minutes}:{time.Seconds:00}";
            }
            return item.Taken is DateTime date ? $"{label}  ·  {date:d}" : label;
        }

        private void ShowPreview(PhotoItem item)
        {
            var overlay = new Grid { BackgroundColor = Ink, Padding = 16, RowSpacing = 12,
                RowDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)] };
            var image = new Image { Aspect = Aspect.AspectFit };
            var loading = Text("Loading local preview…", 14, Muted);
            loading.VerticalOptions = LayoutOptions.Center;
            loading.HorizontalOptions = LayoutOptions.Center;
            var request = CancellationTokenSource.CreateLinkedTokenSource(images.Token);
            overlay.Add(Pair(Text(item.Name, 16, White, true), Button("Close", () =>
            {
                request.Cancel();
                request.Dispose();
                layout.Children.Remove(overlay);
                return Task.CompletedTask;
            }, true)));
            overlay.Add(loading, 0, 1);
            overlay.Add(image, 0, 1);
            var size = item.Bytes is long bytes ? Size(bytes) : "Size unavailable";
            overlay.Add(Text($"{Describe(item)}\n{item.Width} × {item.Height}   ·   {size}", 15, White), 0, 2);
            layout.Add(overlay);
            Grid.SetRowSpan(overlay, 2);
            _ = LoadPreviewAsync(item.Id, image, 1280, request.Token, loading);
        }

        // SE 12-24-26 Only request previews for the current page. The callback
        // materializes a bounded image while PhotoKit still owns the native result.
        private static async Task LoadPreviewAsync(string id, Image view, int pixels, CancellationToken token, Label? status = null)
        {
            try
            {
                using var found = PHAsset.FetchAssetsUsingLocalIdentifiers([id], null);
                if (found.Count == 0) return;
                using var asset = (PHAsset)found[0];
                using var options = new PHImageRequestOptions
                {
                    NetworkAccessAllowed = false, Synchronous = false,
                    DeliveryMode = PHImageRequestOptionsDeliveryMode.FastFormat,
                    ResizeMode = PHImageRequestOptionsResizeMode.Fast
                };
                var manager = PHImageManager.DefaultManager;
                var result = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
                int request = manager.RequestImageForAsset(asset, new CGSize(pixels, pixels), PHImageContentMode.AspectFit,
                    options, (image, _) =>
                    {
                        try
                        {
                            using var data = image?.AsJPEG(0.85f);
                            result.TrySetResult(data?.ToArray());
                        }
                        catch (Exception) { result.TrySetResult(null); }
                    });
                using var registration = token.Register(() => { manager.CancelImageRequest(request); result.TrySetCanceled(token); });
                var bytes = await result.Task;
                if (token.IsCancellationRequested || bytes == null) return;
                view.Source = ImageSource.FromStream(() => new MemoryStream(bytes, writable: false));
                if (status != null) status.IsVisible = false;
            }
            catch (OperationCanceledException) { }
            catch (Exception) { /* Previews are optional when local image data is unavailable. */ }
            finally { if (status != null && !token.IsCancellationRequested) status.Text = "No preview available on this device."; }
        }
    }
}
