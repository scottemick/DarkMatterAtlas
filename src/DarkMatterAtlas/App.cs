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
#if WINDOWS
        window.Created += SetInitialWindowSize;
#elif ATLAS_DESKTOP
        if (OperatingSystem.IsMacOS()) window.HandlerChanged += SetInitialWindowSize;
#endif
        window.Destroying += (_, _) => controller.Dispose();
        return window;
    }

#if WINDOWS || ATLAS_DESKTOP
    // SE 12-24-26 Match the Mac home window in logical units, without locking later resizes.
    private static void SetInitialWindowSize(object? sender, EventArgs args)
    {
        if (sender is not Window window) return;
        const int width = 1151, height = 699;
#if WINDOWS
        if (window.Handler?.PlatformView is not Microsoft.UI.Xaml.Window native) return;
        window.Created -= SetInitialWindowSize;
        var app = native.AppWindow;
        var area = Microsoft.UI.Windowing.DisplayArea.GetFromWindowId(app.Id,
            Microsoft.UI.Windowing.DisplayAreaFallback.Nearest).WorkArea;
        var handle = WinRT.Interop.WindowNative.GetWindowHandle(native);
        var scale = GetDpiForWindow(handle) / 96.0;
        if (scale <= 0 || area.Width <= 0 || area.Height <= 0) return;
        int w = Math.Min(area.Width, (int)Math.Round(width * scale) + app.Size.Width - app.ClientSize.Width);
        int h = Math.Min(area.Height, (int)Math.Round(height * scale) + app.Size.Height - app.ClientSize.Height);
        app.MoveAndResize(new Windows.Graphics.RectInt32(area.X + (area.Width - w) / 2,
            area.Y + (area.Height - h) / 2, w, h));
#else
        if (window.Handler?.PlatformView is not Avalonia.Controls.Window native) return;
        window.HandlerChanged -= SetInitialWindowSize;
        var screen = native.Screens.ScreenFromWindow(native) ?? native.Screens.Primary;
        // Avalonia sizes the content below the 28-point macOS title bar.
        const int titleBar = 28;
        window.Width = width;
        window.Height = height - titleBar;
        if (screen is { Scaling: > 0, WorkingArea.Width: > 0, WorkingArea.Height: > 0 })
        {
            window.Width = Math.Min(width, screen.WorkingArea.Width / screen.Scaling);
            window.Height = Math.Min(height, screen.WorkingArea.Height / screen.Scaling) - titleBar;
        }
        native.WindowStartupLocation = Avalonia.Controls.WindowStartupLocation.CenterScreen;
#endif
    }
#endif

#if WINDOWS
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint window);
#endif
}
