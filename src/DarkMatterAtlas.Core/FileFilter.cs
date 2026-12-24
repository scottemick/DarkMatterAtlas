using System.Collections.Frozen;

namespace DarkMatterAtlas.Core;

public enum FileKind
{
    Video, Audio, Pictures, Documents, Archives, Installers, DiskImages, Databases, Code, Logs, Temporary, Other
}

public sealed class FileFilter
{
    public static FileFilter All { get; } = new([]);
    public IReadOnlySet<FileKind> Kinds { get; }
    private readonly string[] suffixes;
    public IReadOnlyList<string> Extensions { get; }
    public bool Active => Kinds.Count != 0 || Extensions.Count != 0;

    private static readonly FrozenDictionary<string, FileKind> Types = BuildTypes();

    public FileFilter(IEnumerable<FileKind> kinds, string? extensions = null)
    {
        Kinds = kinds.ToFrozenSet();
        var parts = (extensions ?? "").Split([',', ';', ' ', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries);
        // SE 12-22-26 Normalize once so matching a large scan needs no per-file extension strings or enumerators.
        suffixes = parts.Select(Normalize).Distinct(StringComparer.OrdinalIgnoreCase).Order().ToArray();
        Extensions = Array.AsReadOnly(suffixes);
    }

    public static string Label(FileKind kind) => kind switch
    {
        FileKind.DiskImages => "Disk images",
        FileKind.Databases => "Databases & backups",
        FileKind.Code => "Code & config",
        _ => kind.ToString()
    };

    public static FileKind Classify(string name)
    {
        var extension = Path.GetExtension(name.AsSpan());
        return Types.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(extension, out var kind)
            ? kind : FileKind.Other;
    }

    public bool Matches(string name, FileKind kind)
    {
        if (!Active || Kinds.Contains(kind)) return true;
        foreach (var suffix in suffixes)
            if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static string Normalize(string value)
    {
        if (value.StartsWith("*.")) value = value[1..];
        if (value.StartsWith('.')) value = value[1..];
        if (value.Length == 0 || value.StartsWith('.') || value.EndsWith('.') ||
            value.Contains("..") || value.IndexOfAny(['*', '?', '/', '\\', ':']) >= 0)
            throw new ArgumentException("Enter file extensions such as zip, .mp4 or tar.gz.");
        return "." + value.ToLowerInvariant();
    }

    private static FrozenDictionary<string, FileKind> BuildTypes()
    {
        var types = new Dictionary<string, FileKind>(StringComparer.OrdinalIgnoreCase);
        void Add(FileKind kind, string extensions)
        {
            foreach (var extension in extensions.Split(' ')) types.Add("." + extension, kind);
        }

        Add(FileKind.Video, "mp4 mkv mov avi webm m4v mpg mpeg mts m2ts wmv flv 3gp 3g2 vob ogv asf hevc divx mxf");
        Add(FileKind.Audio, "mp3 m4a flac wav aac ogg oga opus wma aif aiff alac midi mid amr m4b ape ac3 caf");
        Add(FileKind.Pictures, "jpg jpeg jpe jfif png gif bmp webp heic heif avif tif tiff svg ico raw cr2 cr3 nef dng arw raf orf psd ai jxl");
        Add(FileKind.Documents, "pdf doc docx docm dot dotx txt rtf xls xlsx xlsm xlsb csv tsv ppt pptx pptm pps ppsx odt ods odp pages numbers key epub mobi md eml msg");
        Add(FileKind.Archives, "zip zipx 7z rar tar tgz gz gzip bz2 tbz tbz2 xz txz zst tzst cab lz lzma lzh arj jar war cpio br");
        Add(FileKind.Installers, "exe msi msp msix msixbundle appx appxbundle apk aab ipa deb rpm pkg appimage run");
        Add(FileKind.DiskImages, "iso dmg img vhd vhdx vdi vmdk qcow qcow2 bin cue wim esd");
        Add(FileKind.Databases, "db db3 sqlite sqlite3 mdb accdb mdf ndf ldf bak trn backup dump dmp bkp bacpac pst ost");
        Add(FileKind.Code, "cs vb fs csproj vbproj sln slnx sql js ts tsx jsx py java kt swift c cpp h hpp rs go rb php css html htm xaml xml json yaml yml ini config toml sh ps1 bat cmd");
        Add(FileKind.Logs, "log evtx etl trace out");
        Add(FileKind.Temporary, "tmp temp cache part partial crdownload download swp old");
        return types.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }
}
