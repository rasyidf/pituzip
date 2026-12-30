namespace SevenZip.App.Models;

/// <summary>Rough kind of an item, which decides its icon.</summary>
public enum FileKind
{
    /// <summary>Anything not listed here.</summary>
    Other,

    /// <summary>A folder.</summary>
    Folder,

    /// <summary>An archive.</summary>
    Archive,

    /// <summary>A picture.</summary>
    Image,

    /// <summary>Music or speech.</summary>
    Audio,

    /// <summary>A film.</summary>
    Video,

    /// <summary>A document of an office program, a PDF file or a book.</summary>
    Document,

    /// <summary>Source code or data for programs.</summary>
    Code,

    /// <summary>A font.</summary>
    Font,

    /// <summary>A program or script.</summary>
    Program,

    /// <summary>Several items of any kind.</summary>
    Several,
}

/// <summary>Tells the kind of a file from its name.</summary>
public static class FileKinds
{
    private static readonly Dictionary<string, FileKind> ByExtension = Map(
        (FileKind.Image, "png jpg jpeg gif bmp webp ico svg tif tiff heic heif avif psd ai eps raw cr2 nef dng xcf"),
        (FileKind.Audio, "mp3 wav flac aac m4a ogg oga opus wma aif aiff mid midi"),
        (FileKind.Video, "mp4 mov avi mkv webm wmv m4v mpg mpeg flv 3gp"),
        (FileKind.Document, "pdf doc docx odt rtf xls xlsx ods csv ppt pptx odp pages numbers key epub mobi"),
        (FileKind.Code, "c h cpp hpp cs java js jsx ts tsx py rb go rs swift kt php html htm css scss xml json yaml yml toml ini sql axaml xaml csproj sln vue lua pl r"),
        (FileKind.Font, "ttf otf woff woff2 ttc"),
        (FileKind.Program, "exe msi app apk com bat cmd ps1 sh command dll so dylib jar pkg appimage"));

    /// <summary>Kind of a file or folder.</summary>
    /// <param name="name">File name.</param>
    /// <param name="isDirectory">True for folders.</param>
    public static FileKind Of(string name, bool isDirectory = false) => isDirectory ? FileKind.Folder
        : DiskItem.HasArchiveExtension(name) ? FileKind.Archive
        : ByExtension.GetValueOrDefault(Path.GetExtension(name).TrimStart('.'));

    private static Dictionary<string, FileKind> Map(params ReadOnlySpan<(FileKind Kind, string Extensions)> kinds)
    {
        var map = new Dictionary<string, FileKind>(StringComparer.OrdinalIgnoreCase);
        foreach ((FileKind kind, string extensions) in kinds)
        {
            foreach (string extension in extensions.Split(' '))
            {
                map.Add(extension, kind);
            }
        }

        return map;
    }
}