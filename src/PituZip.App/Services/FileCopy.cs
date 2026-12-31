using PituZip.Engine;

namespace PituZip.App.Services;

/// <summary>Copies files and folders on disk without replacing anything.</summary>
internal static class FileCopy
{
    /// <summary>Copies an item into a folder. If its name is taken, the copy gets a number.</summary>
    /// <param name="source">Full path of a file or folder.</param>
    /// <param name="folder">The folder to copy it into.</param>
    /// <param name="problems">Gets what was left out: links, and what cannot be read.</param>
    /// <param name="cancellationToken">Stops between two files. What was copied stays.</param>
    /// <returns>Full path of the copy.</returns>
    /// <exception cref="IOException">The item cannot be copied, or a folder would be copied into itself.</exception>
    public static string Copy(string source, string folder, List<string> problems, CancellationToken cancellationToken)
    {
        source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source));
        string target = FreePath(folder, Path.GetFileName(source), Directory.Exists(source));
        if (!Directory.Exists(source))
        {
            File.Copy(source, target);
            return target;
        }

        if ((Path.GetFullPath(folder) + Path.DirectorySeparatorChar).StartsWith(source + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new IOException(Tr.Get("errors.copy.intoItself"));
        }

        var pending = new Stack<(string From, string To)>([(source, target)]);
        while (pending.TryPop(out var step))
        {
            Directory.CreateDirectory(step.To);
            foreach (FileSystemInfo item in new DirectoryInfo(step.From).EnumerateFileSystemInfos())
            {
                cancellationToken.ThrowIfCancellationRequested();
                string copy = Path.Combine(step.To, item.Name);
                try
                {
                    // Following a link could copy half the disk, or never end.
                    if (item.IsLink)
                    {
                        problems.Add(Tr.Get("errors.copy.linkSkipped", item.Name));
                    }
                    else if (item is DirectoryInfo)
                    {
                        pending.Push((item.FullName, copy));
                    }
                    else
                    {
                        File.Copy(item.FullName, copy);
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    problems.Add($"{item.Name}: {e.Message}");
                }
            }
        }

        return target;
    }

    private static string FreePath(string folder, string name, bool isFolder)
    {
        string stem = isFolder ? name : Path.GetFileNameWithoutExtension(name);
        string extension = isFolder ? string.Empty : Path.GetExtension(name);
        string path = Path.Combine(folder, name);
        for (int i = 2; Path.Exists(path); i++)
        {
            path = Path.Combine(folder, $"{stem} ({i}){extension}");
        }

        return path;
    }
}