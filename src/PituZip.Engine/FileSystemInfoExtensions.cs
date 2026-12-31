namespace PituZip.Engine;

/// <summary>Questions about files and folders on disk.</summary>
public static class FileSystemInfoExtensions
{
    extension(FileSystemInfo info)
    {
        /// <summary>
        /// True for a link, also one that leads nowhere. Quicker than <see cref="FileSystemInfo.LinkTarget"/> alone: the attributes
        /// are read together with size and time, and most files need no second look.
        /// </summary>
        public bool IsLink
        {
            get
            {
                try
                {
                    // On Windows, files in cloud folders have this attribute too, without being links.
                    if ((info.Attributes & FileAttributes.ReparsePoint) == 0)
                    {
                        return false;
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // Whoever uses the file finds out why it cannot be read.
                }

                return info.LinkTarget is not null;
            }
        }
    }
}