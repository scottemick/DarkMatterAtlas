namespace DarkMatterAtlas.Core;

// SE 12-24-26 APFS firmlinks expose Data folders at ordinary system paths. Keep
// the ordinary paths and prune only the matching backing trees before queueing.
internal sealed class MacVolumeLayout
{
    private readonly Dictionary<string, HashSet<string>> excluded = new(StringComparer.Ordinal);

    public MacVolumeLayout(string volume, string scanRoot, string[]? firmlinks)
    {
        bool wholeDrive = scanRoot == volume;
        if (wholeDrive) Exclude(Path.Combine(volume, "Volumes")); // Mounted drives are separate scans.
        var data = Path.Combine(volume, "System", "Volumes", "Data");
        foreach (var line in firmlinks ?? ReadMap())
        {
            var fields = line.Split('\t', StringSplitOptions.TrimEntries);
            if (fields.Length != 2 || !fields[0].StartsWith('/')) continue;
            var source = fields[0][1..];
            var target = fields[1];
            if (!Relative(source) || !Relative(target)) continue;
            // A /System scan also sees /System/Library/Caches, but not /Users.
            if (!wholeDrive && !source.StartsWith("System/", StringComparison.Ordinal)) continue;
            if (!Directory.Exists(Path.Combine(volume, Native(source)))) continue;
            Exclude(Path.Combine(data, Native(target)));
        }
    }

    public HashSet<string>? ExcludedChildren(string directory) => excluded.GetValueOrDefault(directory);

    private void Exclude(string path)
    {
        var parent = Path.GetDirectoryName(path)!;
        if (!excluded.TryGetValue(parent, out var names))
            excluded[parent] = names = new(StringComparer.Ordinal);
        names.Add(Path.GetFileName(path));
    }

    private static string Native(string path) => path.Replace('/', Path.DirectorySeparatorChar);
    private static bool Relative(string path) => !path.Contains('\\') && !path.Contains(':') &&
        !path.Split('/').Any(part => part is "" or "." or "..");

    private static string[] ReadMap()
    {
        try
        {
            var lines = File.ReadAllLines("/usr/share/firmlinks");
            if (lines.Length > 0) return lines;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }

        // Keep unique entries at the root of Data visible even without the system map.
        string[] common = ["Users", "Applications", "Library", "private", "Volumes", "opt", "cores",
            "usr/local", "System/Library/Caches", "System/Library/AssetsV2"];
        return common.Select(path => $"/{path}\t{path}").ToArray();
    }
}
