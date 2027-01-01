namespace PituZip.Engine;

/// <summary>
/// The small Windows program from 7-Zip that unpacks the 7z archive behind it. Together they are a self-extracting file, which
/// can be made on any system but only runs on Windows.
/// </summary>
public static class SelfExtractor
{
    /// <summary>Extension of a self-extracting file, without the dot.</summary>
    public const string Extension = "exe";

    private const string ModuleName = "7z.sfx";

    /// <summary>Path of the program, or null if this copy of the app came without it.</summary>
    /// <remarks>In a Mac app it is with the other resources, as only code for the Mac belongs beside the app itself.</remarks>
    public static string? ModulePath { get; } = new[]
    {
        Path.Combine(AppContext.BaseDirectory, ModuleName),
        Path.Combine(AppContext.BaseDirectory, "..", "Resources", ModuleName),
    }.FirstOrDefault(File.Exists);

    /// <summary>Writes the program, and then the archive behind it.</summary>
    /// <param name="stream">The file to write, still empty.</param>
    /// <param name="write">Writes the archive to a stream that starts behind the program.</param>
    /// <exception cref="SevenZipException">The program is missing, or the file is too large for Windows to run.</exception>
    internal static T Write<T>(Stream stream, Func<Stream, T> write)
    {
        using (FileStream module = File.OpenRead(ModulePath ?? throw new SevenZipException(Tr.Get("errors.engine.noSfxModule"))))
        {
            module.CopyTo(stream);
        }

        T result = write(new TailStream(stream, stream.Position));
        return stream.Length <= uint.MaxValue ? result : throw new SevenZipException(Tr.Get("errors.engine.sfxTooLarge"));
    }

    /// <summary>The part of a stream behind a certain position, as a stream of its own. Does not close the other one.</summary>
    private sealed class TailStream(Stream stream, long start) : Stream
    {
        public override bool CanRead => stream.CanRead;

        public override bool CanSeek => true;

        public override bool CanWrite => stream.CanWrite;

        public override long Length => stream.Length - start;

        public override long Position
        {
            get => stream.Position - start;
            set => stream.Position = value + start;
        }

        public override int Read(byte[] buffer, int offset, int count) => stream.Read(buffer, offset, count);

        public override int Read(Span<byte> buffer) => stream.Read(buffer);

        public override void Write(byte[] buffer, int offset, int count) => stream.Write(buffer, offset, count);

        public override void Write(ReadOnlySpan<byte> buffer) => stream.Write(buffer);

        public override long Seek(long offset, SeekOrigin origin) =>
            stream.Seek(origin == SeekOrigin.Begin ? offset + start : offset, origin) - start;

        public override void SetLength(long value) => stream.SetLength(value + start);

        public override void Flush() => stream.Flush();
    }
}