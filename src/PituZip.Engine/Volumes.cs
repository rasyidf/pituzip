using System.Globalization;
using System.Text.RegularExpressions;

using PituZip.Engine.Interop;

namespace PituZip.Engine;

/// <summary>The files of an open archive: one, or several for an archive that was split into parts.</summary>
internal sealed partial class Volumes : IDisposable
{
    private readonly string? _folder;
    private readonly List<(Stream Stream, InStreamAdapter Adapter)> _files = [];
    private readonly List<string> _paths;

    public Volumes(string path)
    {
        _folder = Path.GetDirectoryName(path)!;
        FirstName = Path.GetFileName(path);
        _paths = [path];
        First = Add(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read));
    }

    /// <summary>Reads numbered parts (.001, .002, …) as the one file they were cut from.</summary>
    /// <param name="wholePath">Path without the part number.</param>
    /// <param name="parts">The parts, in order.</param>
    public Volumes(string wholePath, IReadOnlyList<string> parts)
    {
        _folder = Path.GetDirectoryName(wholePath)!;
        FirstName = Path.GetFileName(wholePath);
        IsJoined = true;
        _paths = [.. parts];
        First = Add(SplitFile.OpenRead(parts));
    }

    /// <summary>Reads an archive that is not a file, and so has no other parts.</summary>
    /// <param name="stream">The whole archive. It stays open until <see cref="OwnsFirst"/> is set.</param>
    /// <param name="name">A file name for it, without a folder.</param>
    public Volumes(Stream stream, string name)
    {
        FirstName = name;
        _paths = [];
        OwnsFirst = false;
        First = Add(stream);
    }

    /// <summary>True if the archive does not come from a file.</summary>
    public bool IsStream => _folder is null;

    /// <summary>True if <see cref="First"/> is closed with this object.</summary>
    public bool OwnsFirst { get; set; } = true;

    /// <summary>The file the archive was opened with.</summary>
    public Stream First { get; }

    /// <summary>Its name. For numbered parts, without the number.</summary>
    public string FirstName { get; }

    /// <summary>True if numbered parts are read as one file.</summary>
    public bool IsJoined { get; }

    /// <summary>All files on disk that belong to the archive, the first one first.</summary>
    public IReadOnlyList<string> Paths => _paths;

    /// <summary>Size of all files together.</summary>
    public long TotalLength => _files.Sum(f => f.Stream.Length);

    /// <summary>What the engine reads that file through.</summary>
    public InStreamAdapter FirstAdapter => _files[0].Adapter;

    /// <summary>True if the engine asked for more parts and got them.</summary>
    public bool AreSeveral => _files.Count > 1;

    /// <summary>Set for the duration of an operation, so its cancellation and errors are seen by all files.</summary>
    public OperationContext? Context
    {
        get => FirstAdapter.Context;
        set => _files.ForEach(f => f.Adapter.Context = value);
    }

    /// <summary>Opens another part. Returns null if it does not exist.</summary>
    public InStreamAdapter? Open(string name)
    {
        // The engine derives the names from the first part's, so a path can only mean trouble.
        if (_folder is null || name.Length == 0 || Path.GetFileName(name) != name)
        {
            return null;
        }

        string path = Path.Combine(_folder, name);
        if (!File.Exists(path))
        {
            return null;
        }

        Add(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read));
        _paths.Add(path);
        _files[^1].Adapter.Context = Context;
        return _files[^1].Adapter;
    }

    /// <summary>Closes the parts that were opened after the first one.</summary>
    public void CloseOthers()
    {
        foreach ((Stream stream, _) in _files.Skip(1))
        {
            stream.Dispose();
        }

        _files.RemoveRange(1, _files.Count - 1);
        if (!IsJoined && !IsStream)
        {
            _paths.RemoveRange(1, _paths.Count - 1);
        }
    }

    public void Dispose()
    {
        foreach ((Stream stream, _) in _files.Skip(OwnsFirst ? 0 : 1))
        {
            stream.Dispose();
        }
    }

    /// <summary>
    /// For a later part of a split archive, returns the first part if it is there. Any other path is returned as it is.
    /// </summary>
    public static string FindFirst(string path)
    {
        string name = Path.GetFileName(path);
        string first = name;
        if (PartRar().Match(name) is { Success: true } part)
        {
            // Keeps the number of digits: part03 belongs to part01.
            string digits = part.Groups[2].Value;
            first = part.Groups[1].Value + 1.ToString(CultureInfo.InvariantCulture).PadLeft(digits.Length, '0') + part.Groups[3].Value;
        }
        else if (OldRar().Match(name) is { Success: true } old)
        {
            first = old.Groups[1].Value + "rar";
        }
        else if (Numbered().Match(name) is { Success: true } numbered)
        {
            first = numbered.Groups[1].Value + "001";
        }

        string candidate = Path.Combine(Path.GetDirectoryName(path)!, first);
        return File.Exists(candidate) ? candidate : path;
    }

    private Stream Add(Stream stream)
    {
        _files.Add((stream, new InStreamAdapter(stream)));
        return stream;
    }

    [GeneratedRegex(@"^(.+\.part)(\d+)(\.rar)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PartRar();

    [GeneratedRegex(@"^(.+\.)r\d\d$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OldRar();

    [GeneratedRegex(@"^(.+\.)\d{3}$", RegexOptions.CultureInvariant)]
    private static partial Regex Numbered();
}