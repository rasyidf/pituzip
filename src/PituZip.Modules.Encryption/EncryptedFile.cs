using PituZip.Engine;
using PituZip.Plugins;

namespace PituZip.Modules.Encryption;

/// <summary>Runs an <see cref="IArchiveEncryption"/> on files, with progress, cancelling and cleaning up.</summary>
public static class EncryptedFile
{
    /// <summary>Finds the encryption of a file, or returns null if it has none that is known.</summary>
    public static IArchiveEncryption? Find(string path, IReadOnlyList<IArchiveEncryption> encryptions)
    {
        using FileStream file = File.OpenRead(path);
        return Find(file, encryptions);
    }

    /// <summary>Finds the encryption of a file that is open, or returns null if it has none that is known.</summary>
    public static IArchiveEncryption? Find(Stream file, IReadOnlyList<IArchiveEncryption> encryptions)
    {
        foreach (IArchiveEncryption encryption in encryptions)
        {
            var start = new byte[encryption.SignatureLength];
            file.Position = 0;
            int length = file.ReadAtLeast(start, start.Length, throwOnEndOfStream: false);
            if (encryption.Recognizes(start.AsSpan(0, length)))
            {
                return encryption;
            }
        }

        return null;
    }

    /// <summary>Encrypts a file, and checks the result before it takes its place.</summary>
    /// <exception cref="IOException">The target exists and must not be replaced.</exception>
    public static void Encrypt(IArchiveEncryption encryption, string source, string target, string password, bool overwrite,
        IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        string temporary = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(target))!, $".{Guid.NewGuid():N}.7zpart");
        try
        {
            using (FileStream input = File.OpenRead(source))
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite))
            {
                encryption.Encrypt(new CountingStream(input, progress, cancellationToken), output, password);
                output.Flush(flushToDisk: true);

                // Reading it back is the only proof that the archive is not lost.
                input.Position = output.Position = 0;
                using var compare = new ComparingStream(input);
                encryption.Decrypt(new CountingStream(output, null, cancellationToken), compare, password);
                if (!compare.IsSame)
                {
                    throw new SevenZipException(Tr.Get("errors.encryption.checkFailed"));
                }
            }

            File.Move(temporary, target, overwrite);
        }
        catch (InvalidDataException e)
        {
            throw new SevenZipException(Tr.Get("errors.encryption.checkFailedBecause", e.Message));
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    /// <summary>Decrypts a file to a new one. Leaves nothing behind if it fails.</summary>
    /// <exception cref="ArchivePasswordException">The password is wrong.</exception>
    /// <exception cref="SevenZipException">The file is damaged.</exception>
    public static void Decrypt(IArchiveEncryption encryption, string source, string target, string password,
        IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        using FileStream input = File.OpenRead(source);
        FileStream output = new(target, FileMode.CreateNew, FileAccess.Write);
        bool completed = false;
        try
        {
            DownloadMark.Copy(source, target);
            encryption.Decrypt(new CountingStream(input, progress, cancellationToken), output, password);
            completed = true;
        }
        catch (InvalidDataException e)
        {
            throw new SevenZipException(Tr.Get("errors.encryption.damaged", Path.GetFileName(source), e.Message));
        }
        finally
        {
            output.Dispose();
            if (!completed)
            {
                File.Delete(target);
            }
        }
    }

    /// <summary>Reports how much was read, and stops when the user cancels.</summary>
    private sealed class CountingStream(Stream inner, IProgress<OperationProgress>? progress, CancellationToken cancellationToken) : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => inner.Length;

        public override long Position { get => inner.Position; set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int read = inner.Read(buffer);
            progress?.Report(new OperationProgress((ulong)inner.Position, (ulong)inner.Length, null)
            {
                CurrentCompleted = (ulong)inner.Position,
                CurrentTotal = (ulong)inner.Length,
            });
            return read;
        }

        public override void Flush() { }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>Compares what is written to it with another stream.</summary>
    private sealed class ComparingStream(Stream expected) : Stream
    {
        private bool _differs;

        public bool IsSame => !_differs && expected.Position == expected.Length;

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => expected.Length;

        public override long Position { get => expected.Position; set => throw new NotSupportedException(); }

        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            var other = new byte[buffer.Length];
            _differs |= expected.ReadAtLeast(other, other.Length, throwOnEndOfStream: false) != other.Length || !buffer.SequenceEqual(other);
        }

        public override void Flush() { }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();
    }
}