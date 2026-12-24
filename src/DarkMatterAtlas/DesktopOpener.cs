#if ATLAS_DESKTOP
using System.Diagnostics;
using DarkMatterAtlas.Core;

namespace DarkMatterAtlas;

internal static partial class SystemOpener
{
    private static async partial Task LaunchAsync(IStorage storage, StorageItem item, OpenTarget target)
    {
        var selected = target == OpenTarget.FileManager && !item.IsFolder ? item.Parent! : item;
        var openerPath = OperatingSystem.IsMacOS() ? "/usr/bin/open" : "xdg-open";
        var request = new ProcessStartInfo(openerPath)
        {
            UseShellExecute = false,
            ArgumentList = { selected.Path }
        };
        using var opener = Process.Start(request) ?? throw new IOException($"Couldn’t start {openerPath}.");
        // SE 12-22-26 Some desktop handlers wait until the viewer closes.
        var exit = opener.WaitForExitAsync();
        if (await Task.WhenAny(exit, Task.Delay(750)) == exit && opener.ExitCode != 0)
            throw new IOException("The desktop couldn’t find an app to open this item.");
    }
}
#endif
