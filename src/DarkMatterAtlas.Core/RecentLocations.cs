using System.Text.Json;
using System.Text.Json.Serialization;

namespace DarkMatterAtlas.Core;

public sealed record ScanLocation(string Path, string? AccessData = null);

public sealed class RecentLocations(string file)
{
    private const int Limit = 10;
    private readonly List<ScanLocation> places = [];
    public IReadOnlyList<ScanLocation> Places => places;

    public ScanLocation? Find(string path) => places.FirstOrDefault(x => SamePath(x.Path, path));

    private static bool SamePath(string left, string right) =>
        string.Equals(Path.TrimEndingDirectorySeparator(left), Path.TrimEndingDirectorySeparator(right),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    public static string ParsePath(string input)
    {
        var path = input.Trim().Trim('"');
        if (OperatingSystem.IsWindows())
        {
            if (path.Length == 2 && char.IsAsciiLetter(path[0]) && path[1] == ':') path += @"\";
            path = path.Replace('/', '\\');
            if (path.StartsWith(@"\\.\") || path.StartsWith(@"\\?\") ||
                path.StartsWith(@"\\") && path.Split('\\', StringSplitOptions.RemoveEmptyEntries).Length < 2)
                throw new ArgumentException(@"Enter a drive, folder or full network share such as \\server\share.");
        }
        if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("Enter the full path to a drive or folder.");
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }

    public async Task LoadAsync()
    {
        // SE 12-22-26 Never probe remembered drives on startup. Some shares may be offline.
        try
        {
            await using var stream = File.OpenRead(file);
            var saved = await JsonSerializer.DeserializeAsync(stream, LocationJson.Default.ScanLocationArray);
            foreach (var item in saved ?? [])
            {
                if (item == null || string.IsNullOrWhiteSpace(item.Path) || Find(item.Path) != null) continue;
                places.Add(item);
                if (places.Count == Limit) break;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // SE 12-22-26 Missing or damaged preferences must not prevent a new scan.
        }
    }

    public async Task<ScanLocation?> RememberAsync(ScanLocation place)
    {
        if (places.Count > 0 && places[0] == place) return null;
        var previous = Find(place.Path);
        if (previous != null) places.Remove(previous);
        places.Insert(0, place);
        var removed = previous;
        if (places.Count > Limit)
        {
            removed = places[^1];
            places.RemoveAt(Limit);
        }

        var temporary = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await using (var stream = File.Open(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                await JsonSerializer.SerializeAsync(stream, places.ToArray(), LocationJson.Default.ScanLocationArray);
            File.Move(temporary, file, overwrite: true);
        }
        finally { File.Delete(temporary); }
        return removed;
    }
}

[JsonSerializable(typeof(ScanLocation[]))]
internal partial class LocationJson : JsonSerializerContext;
