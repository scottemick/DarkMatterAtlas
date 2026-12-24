using DarkMatterAtlas.Core;
using Microsoft.Maui.Controls.Shapes;

namespace DarkMatterAtlas;

public sealed partial class MainPage : ContentPage
{
    private static readonly Color Ink = Color.FromArgb("#0A1020"), Panel = Color.FromArgb("#111C31"),
        Muted = Color.FromArgb("#A7B6CE"), Mint = Color.FromArgb("#4AE4CA"), White = Color.FromArgb("#F1F6FF");
    private static readonly Color[] Palette = [Mint, Color.FromArgb("#A896FF"), Color.FromArgb("#62ADFF"),
        Color.FromArgb("#FA96B5"), Color.FromArgb("#FFCB75"), Color.FromArgb("#697DA0")];

    private readonly IDashboardActions actions;
    private readonly ScrollView scroll = new();
    private readonly VerticalStackLayout body = new() { Spacing = 18, MaximumWidthRequest = 1160 };
    private Label? progress;
    private Func<string>? locationText;
    private string? draft;
    private string? currentRoot;
    private Dashboard? current;
    private bool donut = true;
    private bool wide;

    public MainPage(IDashboardActions actions)
    {
        this.actions = actions;
        BackgroundColor = Ink;
        scroll.Content = body;
        Content = LaunchSplash.Wrap(scroll);
        SizeChanged += (_, _) =>
        {
            if (wide == (Width >= 860)) return;
            wide = Width >= 860;
            if (current != null) LayoutPage(current);
        };
    }

    public void Render(Dashboard state)
    {
        var previous = current;
        current = state;
        if (state.Busy && progress != null && previous is { Busy: true } &&
            state.Path == previous.Path && state.CanCancel == previous.CanCancel)
        {
            progress.Text = state.Status;
            return;
        }
        LayoutPage(state);
        if (scroll.ScrollY > 0) _ = scroll.ScrollToAsync(0, 0, false);
    }

    private void LayoutPage(Dashboard state)
    {
        if (locationText != null) draft = locationText();
        if (state.Busy || state.RecentPaths?.FirstOrDefault() != currentRoot)
            draft = null;
        currentRoot = state.RecentPaths?.FirstOrDefault();
        locationText = null;
        progress = null;
        body.Children.Clear();
        body.Padding = wide ? new Thickness(38, 26, 38, 46) : new Thickness(16, 18, 16, 32);
        body.Add(BrandHeader());
        if (state.Busy)
        {
            var scan = new VerticalStackLayout { Spacing = 20, Padding = 16 };
            scan.Add(new ActivityIndicator { IsRunning = true, Color = Mint });
            scan.Add(Text(state.Path ?? "", 19, White, true));
            // SE 12-21-26 The old panel still owns its WinUI label after leaving the page.
            progress = Text(state.Status, 16, Mint);
            scan.Add(progress);
            if (state.CanCancel) scan.Add(Button("Cancel", () => { actions.Cancel(); return Task.CompletedTask; }));
            body.Add(Card(scan));
        }
        else if (state.Drives != null) DriveOverview(state, state.Drives);
        else if (state.Path == null) Landing(state);
        else DashboardView(state);
    }

    private View BrandHeader()
    {
        var logo = new Image { Source = "atlasmark.png", WidthRequest = 42, HeightRequest = 42 };
        var identity = new VerticalStackLayout { Spacing = 1, VerticalOptions = LayoutOptions.Center };
        identity.Add(Text("DarkMatter Atlas", 19, White, true));
        identity.Add(Text(App.Copyright, 12, Muted));
        var version = Button($"v{App.Release}", () => DisplayAlertAsync("DarkMatter Atlas",
            $"Version {App.Release}   ·   {App.Copyright}\n\n{App.Technology}\n\n{App.Platforms}\n\n" +
            "Avalonia powers the desktop build for macOS and experimental Linux support. " +
            (OperatingSystem.IsAndroidVersionAtLeast(30) ? "Scan phone storage for shared files or choose just one folder." :
                "On phones, choose a folder to grant access."), "Close"));
        version.BackgroundColor = Color.FromArgb("#102B34");
        version.TextColor = Mint;
        version.BorderColor = Color.FromArgb("#24535B");
        version.BorderWidth = 1;
        version.CornerRadius = 16;
        version.VerticalOptions = LayoutOptions.Center;
        SemanticProperties.SetDescription(version, $"About DarkMatter Atlas, version {App.Release}");
        var brand = Split(logo, identity, GridLength.Auto, GridLength.Star, 10);
        if (!wide) return Pair(brand, version);
        return Pair(Pair(brand, TechnologyCredit()), version);
    }

    private static View TechnologyCredit()
    {
        return new VerticalStackLayout
        {
            Spacing = 2, VerticalOptions = LayoutOptions.Center, Margin = new Thickness(0, 0, 10, 0),
            Children = { Text(App.Technology, 13, Mint, true), Text(App.Platforms, 12, Muted) }
        };
    }

    private void Landing(Dashboard state)
    {
        var copy = new VerticalStackLayout { Spacing = 17, VerticalOptions = LayoutOptions.Center, Padding = wide ? 24 : 0 };
        copy.Add(Eyebrow("STORAGE EXPLORER"));
        copy.Add(Text("Map your" + (wide ? "\n" : " ") + "disk space.", wide ? 52 : 32, White, true));
        copy.Add(Text("Find the biggest files and folders. See what’s worth moving, compressing or clearing.", 16, Muted));
        if (!MobileStorage || state.RecentPaths is { Length: > 0 }) copy.Add(LocationBar(state));
#if ANDROID
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
            copy.Add(Button("Scan phone storage", actions.ScanPhoneAsync, true));
#elif IOS
        copy.Add(PhotosButton());
#endif
        copy.Add(Controls(Button("Choose folder", actions.PickAsync, OperatingSystem.IsAndroid() && !OperatingSystem.IsAndroidVersionAtLeast(30)), StorageButton()));
        copy.Add(CloudSwitch(state));
        var art = new Grid { HeightRequest = wide ? 410 : 195 };
        art.Add(new GraphicsView { Drawable = new Orbit() });
        art.Add(new Image { Source = "atlasmark.png", WidthRequest = wide ? 245 : 132, HeightRequest = wide ? 245 : 132,
            VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.Center });
        body.Add(Card(wide ? Columns(copy, art) : new VerticalStackLayout { Spacing = 10, Children = { art, copy } }));
        body.Add(Text("Scans read file sizes locally. You choose what changes.", 13, Muted));
        if (!wide) body.Add(TechnologyCredit());
    }

    private void DashboardView(Dashboard s)
    {
        body.Add(LocationBar(s));
        var tools = Controls(Button("Choose folder", actions.PickAsync), StorageButton(),
            Button("Up", actions.UpAsync, enabled: s.CanGoUp), Button("Refresh", actions.RefreshAsync));
        body.Add(wide ? Columns(tools, CloudSwitch(s)) : new VerticalStackLayout { Children = { tools, CloudSwitch(s) } });
        var path = Text(s.Path!, wide ? 23 : 17, White, true);
        if (s.CanShowFolder)
        {
            var show = Button(SystemOpener.FolderLabel, () => actions.OpenExternalAsync(null, OpenTarget.FileManager));
            body.Add(wide ? Pair(path, show) : new VerticalStackLayout { Spacing = 8, Children = { path, show } });
        }
        else body.Add(path);
        body.Add(SpaceMeter(s.Space));
        body.Add(FilterBar(s));
        body.Add(Text($"{s.Files:N0} files    /    {s.Folders:N0} folders    /    {s.Skipped:N0} skipped     ·     {s.Status}", 13, Muted));
        var chart = new VerticalStackLayout { Spacing = 14 };
        bool filtered = s.Filter?.Active == true || !s.ShowHidden;
        bool macDrive = (OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst()) && s.Path == "/";
        chart.Add(Eyebrow(filtered ? "MATCHING SIZE" : macDrive ? "SCANNED FILE SIZES" : "FOLDER SIZE"));
        chart.Add(Text(Size(s.Bytes), 36, White, true));
        if (macDrive && s.Space is { } drive)
            chart.Add(Text($"{Size(drive.Used)} used on disk  ·  File sizes can differ from disk usage.", 13, Muted));
        if (filtered) chart.Add(Text($"of {Size(s.FullBytes)} in this folder", 13, Muted));
        chart.Add(Controls(Button("Donut", () => ChartAsync(true), donut), Button("Bars", () => ChartAsync(false), !donut)));
        var rows = s.Rows.Take(5).ToList();
        if (s.Bytes > 0 && rows.Count != 0)
        {
            if (donut) chart.Add(new GraphicsView { HeightRequest = 182, Drawable = new Donut(rows, s.Bytes) });
            long other = s.Bytes - rows.Sum(x => x.Bytes);
            if (other > 0) rows.Add(new("Other", "", false, other, 0, false));
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                var color = row.Location == "" ? Palette[5] : Palette[i];
                var label = Text(row.Name, 13, color, true);
                label.MaxLines = 1;
                label.LineBreakMode = LineBreakMode.TailTruncation;
                chart.Add(Pair(label, Text(Size(row.Bytes), 13, White)));
                if (!donut)
                    chart.Add(new ProgressBar { Progress = (double)row.Bytes / s.Bytes, ProgressColor = color, HeightRequest = 8 });
            }
        }
        else chart.Add(Text("No measurable items in this view.", 14, Muted));

        var list = new VerticalStackLayout { Spacing = 8 };
        var modes = Controls(Enum.GetValues<Listing>().Select(mode =>
            Button(mode == Listing.Top100 ? "Top 100" : mode.ToString(), () => actions.ListAsync(mode), s.Listing == mode)).ToArray());
        if (wide) list.Add(modes);
        else body.Add(modes);
        string empty = filtered ? "No matches in this view. Try Files or change the filter." : "No items here";
        // SE 12-24-26 The ranked subset has its own subtotal. The chart still covers the entire selection.
        string summary = s.Listing == Listing.Top100
            ? $"{s.Count:N0} of {s.Files:N0} files   ·   {Size(s.Rows.Sum(row => row.Bytes))} combined   ·   Largest first"
            : $"{s.Offset + 1:N0}–{s.Offset + s.Rows.Count:N0} of {s.Count:N0}   ·   Largest first";
        list.Add(Text(s.Count == 0 ? empty : summary, 13, Muted));
        for (int i = 0; i < s.Rows.Count; i++) list.Add(Row(s.Rows[i], s, s.Offset + i + 1));
        if (s.Count > s.Rows.Count)
            list.Add(Controls(Button("Previous", () => actions.PageAsync(-1), enabled: s.Offset > 0),
                Button("Next", () => actions.PageAsync(1), enabled: s.Offset + s.Rows.Count < s.Count)));
        var breakdown = Card(chart);
        breakdown.VerticalOptions = LayoutOptions.Start;
        if (wide) body.Add(Columns(breakdown, list, 0.75));
        else { body.Add(breakdown); body.Add(list); }
    }

    private Task ChartAsync(bool ring)
    {
        donut = ring;
        LayoutPage(current!);
        return Task.CompletedTask;
    }

    private View Row(UsageRow row, Dashboard state, int rank)
    {
        var name = Text(state.Listing == Listing.Top100 ? $"#{rank}   {row.Name}" : row.Name, 15, White, true);
        name.MaxLines = 2;
        name.LineBreakMode = LineBreakMode.TailTruncation;
        var info = new VerticalStackLayout { Spacing = 4, VerticalOptions = LayoutOptions.Center };
        info.Add(name);
        string kind = row.IsFolder ? "Folder" : FileFilter.Label(FileFilter.Classify(row.Name));
        if (row.Hidden) kind += "   ·   Hidden";
        if (row.HasOtherNames) kind += "   ·   Hard linked";
        if (row.ExtraLinks > 0) kind += $"   ·   {row.ExtraLinks:N0} extra hard link{(row.ExtraLinks == 1 ? "" : "s")}";
        if (row.Partial) kind += "   ·   Filtered";
        info.Add(Text($"{kind}   ·   {Size(row.Bytes)}" + (row.Skipped > 0 ? $"   ·   {row.Skipped} skipped" : ""), 12, Mint));
        if (state.Listing is Listing.Files or Listing.Top100)
        {
            var path = Text(row.Location, 11, Muted);
            path.LineBreakMode = LineBreakMode.HeadTruncation;
            info.Add(path);
        }
        var command = Button("•••", () => ActionsAsync(row, state));
        SemanticProperties.SetDescription(command, "Actions for " + row.Name);
        var trailing = new HorizontalStackLayout { Spacing = 5, VerticalOptions = LayoutOptions.Center };
        if (row.IsFolder && wide) trailing.Add(Button("Open", () => actions.OpenAsync(row)));
        if (!row.IsFolder && wide)
            trailing.Add(Button(SystemOpener.OpenLabel, () => actions.OpenExternalAsync(row, SystemOpener.PrimaryTarget)));
        trailing.Add(command);
        var card = Card(Pair(info, trailing), 12);
        if (row.IsFolder)
        {
            var open = new TapGestureRecognizer();
            open.Tapped += async (_, _) => await actions.OpenAsync(row);
            info.GestureRecognizers.Add(open);
            SemanticProperties.SetHint(info, "Open folder");
        }
        return card;
    }

    private async Task ActionsAsync(UsageRow row, Dashboard state)
    {
        var open = new Dictionary<string, OpenTarget>();
        if (!row.IsFolder)
        {
            open.Add(SystemOpener.OpenLabel, SystemOpener.PrimaryTarget);
            if (SystemOpener.HasSeparateChooser) open.Add("Open with…", OpenTarget.ChooseApp);
        }
        if (state.CanShowFolder)
            open.Add(row.IsFolder ? SystemOpener.FolderLabel : SystemOpener.ContainingFolderLabel, OpenTarget.FileManager);

        if (row.Partial)
        {
            const string clear = "Show all types and hidden items";
            var selection = await DisplayActionSheetAsync("Filtered folder · " + row.Name, "Cancel", null, [.. open.Keys, clear]);
            if (selection == clear) await actions.FilterAsync(FileFilter.All, true);
            else if (selection != null && open.TryGetValue(selection, out var selected)) await actions.OpenExternalAsync(row, selected);
            return;
        }

        var options = new Dictionary<string, ItemAction>();
        if (row.InTrash) options.Add("Restore", ItemAction.Restore);
        options.Add("Move", ItemAction.Move);
        options.Add("Compress .7z", ItemAction.Compress);
        if (!row.InTrash && row.Name != FileActions.TrashName)
        {
            if (state.CanCompressToTrash) options.Add("Compress to Trash", ItemAction.CompressToTrash);
            if (state.CanTrash) options.Add("Move to Trash", ItemAction.Trash);
        }
        var choice = await DisplayActionSheetAsync(row.Name, "Cancel", "Delete permanently", open.Keys.Concat(options.Keys).ToArray());
        if (choice == "Delete permanently") await actions.ApplyAsync(row, ItemAction.Delete);
        else if (choice != null && open.TryGetValue(choice, out var target)) await actions.OpenExternalAsync(row, target);
        else if (choice != null && options.TryGetValue(choice, out var action)) await actions.ApplyAsync(row, action);
    }

    private View LocationBar(Dashboard state)
    {
        var paths = state.RecentPaths ?? [];
        var initial = draft ?? paths.FirstOrDefault();
#if WINDOWS
        var picker = new LocationCombo(paths, initial, actions.ScanLocationAsync) { MinimumHeightRequest = 44 };
        locationText = () => picker.Text;
        var scan = Button("Scan", picker.SubmitAsync, true);
#else
        var picker = new Picker
        {
            Title = "Recent drives and folders", TitleColor = Muted, TextColor = White,
            FontFamily = "OpenSansRegular", FontSize = 14, MinimumHeightRequest = 44,
            BackgroundColor = Color.FromArgb("#192941"), ItemsSource = paths,
            SelectedIndex = Array.IndexOf(paths, initial)
        };
        locationText = () => picker.SelectedItem as string ?? "";
        var scan = Button("Scan", () => actions.ScanLocationAsync(picker.SelectedItem as string ?? ""), true);
        picker.IsEnabled = scan.IsEnabled = paths.Length > 0;
#endif
        picker.AutomationId = "ScanLocation";
        SemanticProperties.SetDescription(picker, "Scan location");
        scan.AutomationId = "ScanLocationButton";
        scan.MinimumWidthRequest = 76;
        return Pair(picker, scan);
    }

    private View CloudSwitch(Dashboard state)
    {
        var toggle = new Switch { IsToggled = state.IgnoreCloud, OnColor = Mint };
        SemanticProperties.SetDescription(toggle, "Ignore cloud and network storage");
        toggle.Toggled += async (_, e) => await actions.IgnoreCloudAsync(e.Value);
        return new HorizontalStackLayout { Spacing = 8, Children = { toggle, Text("Ignore cloud storage", 14, Muted) } };
    }

    // SE 12-24-26 Volume capacity is independent of both folder size and filtered results.
    private static View SpaceMeter(VolumeSpace? space)
    {
        if (space == null) return Text("Drive space unavailable for this location", 13, Muted);

        string free = $"{Size(space.Available)} free";
        string total = $"{Size(space.Capacity)} total";
        Color accent = space.FractionFree < 0.1 ? Color.FromArgb("#FFD181") : Mint;
        var bar = new ProgressBar
        {
            Progress = space.FractionFree, ProgressColor = accent,
            BackgroundColor = Color.FromArgb("#263752"), HeightRequest = 6
        };
        SemanticProperties.SetDescription(bar, $"Drive space, {free} of {total}");
        return new VerticalStackLayout
        {
            Spacing = 5,
            Children = { Pair(Text(free, 15, accent, true), Text($"{space.FractionFree:P1} free   ·   {total}", 12, Muted)), bar }
        };
    }

    private static Grid Pair(View left, View right) => Split(left, right, GridLength.Star, GridLength.Auto, 8);
    private static Grid Columns(View left, View right, double ratio = 1) =>
        Split(left, right, new GridLength(ratio, GridUnitType.Star), GridLength.Star, 24);

    private static Grid Split(View left, View right, GridLength first, GridLength second, double spacing)
    {
        var grid = new Grid { ColumnDefinitions = [new(first), new(second)], ColumnSpacing = spacing };
        grid.Add(left);
        grid.Add(right, 1);
        return grid;
    }

    private static View Controls(params Button[] buttons)
    {
        var grid = new Grid { ColumnSpacing = 5, RowSpacing = 5 };
        int columns = buttons.Length == 4 && !OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS() && DeviceInfo.Idiom == DeviceIdiom.Phone
            ? 2 : buttons.Length;
        for (int i = 0; i < columns; i++) grid.ColumnDefinitions.Add(new(GridLength.Star));
        for (int i = 0; i < buttons.Length; i++)
        {
            if (i % columns == 0) grid.RowDefinitions.Add(new(GridLength.Auto));
            grid.Add(buttons[i], i % columns, i / columns);
        }
        return grid;
    }

    private static Button Button(string title, Func<Task> action, bool primary = false, bool enabled = true)
    {
        var button = new Button
        {
            Text = title, FontFamily = "OpenSansSemibold", IsEnabled = enabled,
            BackgroundColor = primary ? Mint : Color.FromArgb("#223452"), TextColor = primary ? Ink : White,
            FontSize = 13, CornerRadius = 10, Padding = new Thickness(9, 8), MinimumHeightRequest = 42
        };
        button.Clicked += async (_, _) => await action();
        return button;
    }

    private static Label Eyebrow(string title) => new() { Text = title, CharacterSpacing = 2.1, FontFamily = "OpenSansSemibold", FontSize = 11, TextColor = Mint };
    private static Label Text(string value, double size, Color color, bool bold = false) => new()
    {
        Text = value, FontSize = size, TextColor = color, FontFamily = bold ? "OpenSansSemibold" : "OpenSansRegular",
        LineBreakMode = LineBreakMode.CharacterWrap, VerticalOptions = LayoutOptions.Center
    };
    private static Border Card(View content, int padding = 20) => new()
    {
        BackgroundColor = Panel, Stroke = Color.FromArgb("#243552"), StrokeThickness = 1,
        StrokeShape = new RoundRectangle { CornerRadius = 18 }, Padding = padding, Content = content
    };

    private static string Size(long bytes)
    {
        double value = bytes;
        string[] units = ["B", "KiB", "MiB", "GiB", "TiB", "PiB"];
        int unit = 0;
        while (value >= 1024 && unit < units.Length - 1) { value /= 1024; unit++; }
        return $"{value:0.##} {units[unit]}";
    }

    private sealed class Donut(List<UsageRow> rows, long total) : IDrawable
    {
        public void Draw(ICanvas canvas, RectF bounds)
        {
            float diameter = Math.Min(bounds.Width, bounds.Height) - 30;
            float x = (bounds.Width - diameter) / 2, y = (bounds.Height - diameter) / 2;
            canvas.StrokeSize = 24;
            canvas.StrokeColor = Palette[5];
            canvas.DrawEllipse(x, y, diameter, diameter);
            float start = 90;
            for (int i = 0; i < Math.Min(rows.Count, 5); i++)
            {
                if (rows[i].Location == "" || rows[i].Bytes == 0) continue;
                float sweep = (float)(360d * rows[i].Bytes / total);
                canvas.StrokeColor = Palette[i];
                if (sweep >= 359.99f) canvas.DrawEllipse(x, y, diameter, diameter);
                else canvas.DrawArc(x, y, diameter, diameter, start, start - sweep, true, false);
                start -= sweep;
            }
            canvas.FontColor = White;
            canvas.FontSize = 21;
            canvas.DrawString($"{(double)rows[0].Bytes / total:P0}", bounds.Center.X, bounds.Center.Y, HorizontalAlignment.Center);
        }
    }

    private sealed class Orbit : IDrawable
    {
        public void Draw(ICanvas canvas, RectF bounds)
        {
            float size = Math.Min(bounds.Width, bounds.Height);
            if (size <= 0) return;
            canvas.Translate(bounds.Center.X, bounds.Center.Y);
            var stars = new Random(17);
            for (int i = 0; i < 84; i++)
            {
                canvas.FillColor = Palette[i % 3].WithAlpha(0.35f);
                canvas.FillCircle((stars.NextSingle() - .5f) * bounds.Width, (stars.NextSingle() - .5f) * bounds.Height, stars.NextSingle() * 1.6f);
            }
            for (int i = 0; i < 3; i++)
            {
                canvas.Rotate(31);
                float r = size * (.34f + .057f * i);
                canvas.StrokeColor = Palette[i].WithAlpha(.21f);
                canvas.DrawEllipse(-r, -r, 2 * r, 2 * r);
                canvas.FillColor = Palette[i];
                canvas.FillCircle(r, 0, 3);
            }
        }
    }
}
