using DarkMatterAtlas.Core;

namespace DarkMatterAtlas;

public sealed partial class MainPage
{
    // SE 12-24-26 Checkboxes compare volumes without reading files. Scans remain explicit per drive.
    private void DriveOverview(Dashboard state, IReadOnlyList<DriveRow> entries)
    {
        var volumes = entries.Where(x => !x.Shortcut).ToArray();
        var options = new List<(CheckBox Toggle, VolumeSpace Space)>();
        var rows = new VerticalStackLayout { Spacing = 10 };
        var summary = new VerticalStackLayout { Spacing = 9 };
        bool batching = false;

        Button toggleAll = null!;
        toggleAll = Button("Clear selection", () =>
        {
            bool select = options.Any(x => !x.Toggle.IsChecked);
            batching = true;
            foreach (var item in options) item.Toggle.IsChecked = select;
            batching = false;
            UpdateSummary();
            return Task.CompletedTask;
        });
        var controls = Controls(Button("Back", actions.CloseDrivesAsync), Button("Refresh", actions.DrivesAsync, true));
        var title = Text("All drives", 27, White, true);
        body.Add(wide ? Columns(title, controls) : new VerticalStackLayout { Spacing = 12, Children = { title, controls } });
        body.Add(CloudSwitch(state));
        if (volumes.Length > 0)
        {
            body.Add(Card(summary, 16));
            body.Add(Text("Select drives to compare totals. Scan a drive to explore its folders.", 13, Muted));
        }
        else body.Add(Text("No drives are visible with the current permissions and filters.", 14, Muted));

        foreach (var entry in volumes)
        {
            var toggle = new CheckBox { Color = Mint, IsChecked = entry.Space != null, IsEnabled = entry.Space != null };
            SemanticProperties.SetDescription(toggle, $"Include {entry.Title} in total");
            if (entry.Space != null) options.Add((toggle, entry.Space));
            toggle.CheckedChanged += (_, _) => { if (!batching) UpdateSummary(); };
            var name = Split(toggle, Text(entry.Title, 17, White, true), GridLength.Auto, GridLength.Star, 6);
            var scan = Button("Scan", () => actions.ScanDriveAsync(entry));
            SemanticProperties.SetDescription(scan, $"Scan {entry.Title}");
            var details = new VerticalStackLayout { Spacing = 9 };
            details.Add(Pair(name, scan));
            if (entry.Space is { } space) details.Add(DriveUsage(space));
            else details.Add(Text("Space unavailable", 13, Muted));
            rows.Add(Card(details, 16));
        }
        UpdateSummary();
        body.Add(rows);
        body.Add(Eyebrow("FOLDER SHORTCUTS"));
        foreach (var entry in entries.Where(x => x.Shortcut))
        {
            string label = entry.Space is { } stats ? $"{entry.Title}   ·   {Size(stats.Available)} free" : entry.Title;
            body.Add(Button(label, () => actions.ScanDriveAsync(entry)));
        }
        if (!state.IgnoreCloud)
            body.Add(Text("Mapped drives can share the same storage. Totals add each selected drive separately.", 12, Muted));

        void UpdateSummary()
        {
            var selected = options.Where(x => x.Toggle.IsChecked).Select(x => x.Space).ToArray();
            toggleAll.Text = selected.Length == options.Count ? "Clear selection" : "Select all";
            toggleAll.IsEnabled = options.Count > 0;
            summary.Children.Clear();
            summary.Add(Pair(Eyebrow($"{selected.Length} OF {volumes.Length} SELECTED"), toggleAll));
            if (selected.Length > 0)
            {
                try { summary.Add(DriveUsage(VolumeSpace.Combine(selected))); }
                catch (OverflowException) { summary.Add(Text("Combined capacity exceeds the display limit.", 13, Muted)); }
            }
        }
    }

    private static View DriveUsage(VolumeSpace space)
    {
        var usage = new VerticalStackLayout { Spacing = 7 };
        usage.Add(SpaceMeter(space));
        usage.Add(Text($"{Size(space.Used)} used", 13, Muted));
        return usage;
    }
}
