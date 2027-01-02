using PituZip.Links;

namespace PituZip.App.Models;

/// <summary>What to do with the files on the command line.</summary>
public enum StartAction
{
    /// <summary>Open them.</summary>
    Open,

    /// <summary>Extract them into the folder they are in.</summary>
    ExtractHere,

    /// <summary>Extract each to a folder with its name.</summary>
    ExtractToFolder,

    /// <summary>Ask for the choices, then put them in a new archive.</summary>
    Compress,
}

/// <summary>What the app was started for.</summary>
/// <param name="Action">What to do.</param>
/// <param name="Paths">Full paths of files and folders, or a link to an archive.</param>
public sealed record StartRequest(StartAction Action, IReadOnlyList<string> Paths)
{
    /// <summary>Reads the command line: an option, or none to open, followed by files.</summary>
    public static StartRequest Parse(IReadOnlyList<string> arguments)
    {
        StartAction? action = arguments.Count == 0 ? null : arguments[0] switch
        {
            "--extract-here" => StartAction.ExtractHere,
            "--extract-to-folder" => StartAction.ExtractToFolder,
            "--compress" => StartAction.Compress,
            _ => null,
        };
        return new StartRequest(action ?? StartAction.Open, [.. arguments.Skip(action is null ? 0 : 1).Select(a => LinkSource.IsLink(a) ? a : Path.GetFullPath(a))]);
    }
}