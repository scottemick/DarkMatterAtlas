using Microsoft.Maui.Handlers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace DarkMatterAtlas;

internal sealed class LocationCombo(string[] paths, string? initial, Func<string, Task> scan) : View
{
    public string[] Paths { get; } = paths;
    public string Initial { get; } = initial ?? "";
    public string Text => (Handler?.PlatformView as ComboBox)?.Text ?? Initial;
    public Task SubmitAsync() => scan(Text);
}

internal sealed class LocationComboHandler() : ViewHandler<LocationCombo, ComboBox>(ViewMapper)
{
    protected override ComboBox CreatePlatformView() => new()
    {
        IsEditable = true,
        PlaceholderText = "Type or select a drive or folder",
        HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Stretch,
        MaxDropDownHeight = 480
    };

    protected override void ConnectHandler(ComboBox combo)
    {
        base.ConnectHandler(combo);
        combo.ItemsSource = VirtualView.Paths;
        combo.SelectedIndex = Array.IndexOf(VirtualView.Paths, VirtualView.Initial);
        if (combo.SelectedIndex < 0 && VirtualView.Initial.Length > 0) combo.Text = VirtualView.Initial;
        combo.PreviewKeyDown += SubmitOnEnter;
    }

    protected override void DisconnectHandler(ComboBox combo)
    {
        combo.PreviewKeyDown -= SubmitOnEnter;
        base.DisconnectHandler(combo);
    }

    private async void SubmitOnEnter(object sender, KeyRoutedEventArgs args)
    {
        if (args.Key != Windows.System.VirtualKey.Enter || PlatformView.IsDropDownOpen) return;
        args.Handled = true;
        await VirtualView.SubmitAsync();
    }
}
