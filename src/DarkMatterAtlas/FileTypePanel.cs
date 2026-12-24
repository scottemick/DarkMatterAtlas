using DarkMatterAtlas.Core;

namespace DarkMatterAtlas;

public sealed partial class MainPage
{
    private View FilterBar(Dashboard state)
    {
        var filter = state.Filter ?? FileFilter.All;
        var panel = new VerticalStackLayout { Spacing = 12 };
        var editor = new ContentView { IsVisible = false };
        var choose = Button("File types  ▾", async () =>
        {
            editor.IsVisible = !editor.IsVisible;
            if (!editor.IsVisible || editor.Content != null) return;
            if (state.Report != null)
            {
                editor.Content = Text("Counting file types…", 13, Muted);
                await state.Report.PrepareTypesAsync();
                if (!ReferenceEquals(current, state)) return;
            }
            editor.Content = FilterEditor(state, filter);
        }, filter.Active);
        choose.AutomationId = "FileTypes";
        var toggle = new Switch { IsToggled = state.ShowHidden, OnColor = Mint, AutomationId = "ShowHidden" };
        SemanticProperties.SetDescription(toggle, "Show hidden files and folders");
        toggle.Toggled += async (_, e) => await actions.FilterAsync(filter, e.Value);
        var hidden = new HorizontalStackLayout { Spacing = 8, Children = { toggle, Text("Show hidden", 14, White) } };
        var buttons = new HorizontalStackLayout { Spacing = 8, Children = { choose } };
        if (filter.Active)
        {
            var clear = Button("Clear", () => actions.FilterAsync(FileFilter.All, state.ShowHidden));
            clear.AutomationId = "ClearFileTypes";
            buttons.Add(clear);
        }
        var summary = filter.Active
            ? string.Join(", ", filter.Kinds.Order().Select(FileFilter.Label).Concat(filter.Extensions))
            : "All file types";
        var label = Text(summary, 14, filter.Active ? Mint : Muted, filter.Active);
        if (wide) panel.Add(Pair(Split(buttons, label, GridLength.Auto, GridLength.Star, 14), hidden));
        else if (filter.Active)
        {
            panel.Add(buttons);
            panel.Add(Pair(label, hidden));
        }
        else panel.Add(Pair(buttons, hidden));
        panel.Add(editor);
        return panel;
    }

    private View FilterEditor(Dashboard state, FileFilter filter)
    {
        var box = new VerticalStackLayout { Spacing = 12 };
        box.Add(Eyebrow("FILE TYPES"));
        box.Add(Text("Choose one or more types. Sizes include subfolders.", 13, Muted));
        var choices = new Dictionary<FileKind, CheckBox>();
        var grid = new Grid { ColumnSpacing = 18, RowSpacing = 3 };
        int columns = wide ? 2 : 1;
        for (int column = 0; column < columns; column++) grid.ColumnDefinitions.Add(new(GridLength.Star));
        int index = 0;
        foreach (var kind in Enum.GetValues<FileKind>())
        {
            if (index % columns == 0) grid.RowDefinitions.Add(new(GridLength.Auto));
            var usage = state.Report?.ForType(kind) ?? default;
            var label = FileFilter.Label(kind);
            var check = new CheckBox
            {
                Color = Mint, IsChecked = filter.Kinds.Contains(kind), AutomationId = "Type" + kind,
                VerticalOptions = LayoutOptions.Center
            };
            choices.Add(kind, check);
            SemanticProperties.SetDescription(check, $"{label}, {usage.Files:N0} files, {Size(usage.Bytes)}");
            var stats = Text($"{usage.Files:N0}  ·  {Size(usage.Bytes)}", 12, Muted);
            var detail = Pair(Text(label, 14, usage.Files > 0 ? White : Muted, true), stats);
            var select = new TapGestureRecognizer();
            select.Tapped += (_, _) => check.IsChecked = !check.IsChecked;
            detail.GestureRecognizers.Add(select);
            grid.Add(Split(check, detail, GridLength.Auto, GridLength.Star, 6), index % columns, index / columns);
            index++;
        }
        box.Add(grid);
        box.Add(Text("Also include extensions", 14, White, true));
        var extensions = new Entry
        {
            Text = string.Join(", ", filter.Extensions), Placeholder = "e.g.  .zip, .bak, .mp4",
            PlaceholderColor = Muted, TextColor = White, BackgroundColor = Ink,
            IsSpellCheckEnabled = false, IsTextPredictionEnabled = false, ReturnType = ReturnType.Done,
            AutomationId = "CustomExtensions"
        };
        SemanticProperties.SetDescription(extensions, "Additional file extensions, separated by commas");
        box.Add(extensions);
        var error = Text("", 13, Palette[3]);
        error.IsVisible = false;
        box.Add(error);

        async Task ApplyAsync()
        {
            FileFilter next;
            try
            {
                next = new FileFilter(choices.Where(x => x.Value.IsChecked).Select(x => x.Key), extensions.Text);
            }
            catch (ArgumentException ex)
            {
                error.Text = ex.Message;
                error.IsVisible = true;
                return;
            }
            await actions.FilterAsync(next, state.ShowHidden);
        }

        var apply = Button("Apply filters", ApplyAsync, true);
        apply.AutomationId = "ApplyFileTypes";
        extensions.Completed += async (_, _) => await ApplyAsync();
        box.Add(Controls(Button("All types", () => actions.FilterAsync(FileFilter.All, state.ShowHidden)), apply));
        return Card(box);
    }
}
