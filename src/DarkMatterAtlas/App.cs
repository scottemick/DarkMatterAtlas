using System.Reflection;

namespace DarkMatterAtlas;

public partial class App : Application
{
    // SE 12-22-26 Use the project's assembly metadata on packaged and unpackaged platforms.
    internal static readonly string Release = typeof(App).Assembly.GetName().Version!.ToString(3);
    internal static readonly string Copyright = typeof(App).Assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()!.Copyright;
    internal const string Technology = "Async C#   ·   .NET MAUI   ·   Avalonia";
    internal const string Platforms = "Windows   ·   macOS   ·   Android   ·   iPhone   ·   Linux";

    public App()
    {
        InitializeComponent();
        UserAppTheme = AppTheme.Dark;
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var controller = new Explorer();
        var window = new Window(controller.Page) { Title = "DarkMatter Atlas" };
        window.Destroying += (_, _) => controller.Dispose();
        return window;
    }
}
