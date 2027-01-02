using System.Collections.Concurrent;
using System.Text;

namespace PituZip.Engine;

/// <summary>What a search found.</summary>
/// <param name="Found">The files that contain the text, in the order of the archive.</param>
/// <param name="NotText">How many files were left out because they are not text.</param>
/// <param name="Summary">Files that could not be read are listed there. They are never among those found.</param>
public sealed record TextSearchResult(IReadOnlyList<ArchiveEntry> Found, int NotText, OperationSummary Summary);

/// <summary>Looks for text in the files of an archive, without writing them to the disk.</summary>
/// <remarks>Files can be UTF-8, or UTF-16 in either byte order. In files with another encoding, only plain English letters are found.</remarks>
public static class TextSearch
{
    // As much as git looks at to tell text from other data.
    private const int SampleSize = 8000;

    /// <summary>Looks for text. Archives inside the archive are not opened, and links are not followed.</summary>
    /// <param name="archive">The archive.</param>
    /// <param name="entries">Where to look.</param>
    /// <param name="text">What to look for.</param>
    /// <param name="matchCase">True if capital and small letters are different.</param>
    /// <param name="progress">Optional progress receiver, called on engine threads.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <exception cref="ArchivePasswordException">A file is encrypted and the archive has no password set.</exception>
    public static TextSearchResult Run(SevenZipArchive archive, IEnumerable<ArchiveEntry> entries, string text, bool matchCase,
        IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);
        StringComparison comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var readers = new ConcurrentBag<(ArchiveEntry Entry, Finder Finder)>();
        OperationSummary summary = archive.Read(entries.Where(e => e is { IsDirectory: false, IsLink: false, IsSpecial: false }), entry =>
        {
            var finder = new Finder(text, comparison);
            readers.Add((entry, finder));
            return finder;
        }, progress, cancellationToken);
        var failed = new HashSet<ArchiveEntry>(summary.Issues.Select(i => i.Entry!), ReferenceEqualityComparer.Instance);
        (ArchiveEntry Entry, Finder Finder)[] read = [.. readers.Where(r => !failed.Contains(r.Entry))];
        return new TextSearchResult([.. read.Where(r => r.Finder.HasFound).Select(r => r.Entry).OrderBy(e => e.Index)],
            read.Count(r => r.Finder.IsOther), summary);
    }

    /// <summary>Returns the encoding of a text from its start, or null if it is not text.</summary>
    internal static Encoding? Detect(ReadOnlySpan<byte> start)
    {
        if (start.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]))
        {
            return Encoding.Unicode;
        }

        if (start.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]))
        {
            return Encoding.BigEndianUnicode;
        }

        if (!start.Contains((byte)0))
        {
            return Encoding.UTF8;
        }

        // UTF-16 without a mark: in most languages many characters, at least spaces and line ends, have a zero in the same half.
        int even = 0, odd = 0;
        for (int i = 0; i < start.Length; i++)
        {
            if (start[i] == 0)
            {
                _ = i % 2 == 0 ? even++ : odd++;
            }
        }

        int enough = Math.Max(1, start.Length / 20);
        Encoding? guess = even == 0 && odd >= enough ? Encoding.Unicode : odd == 0 && even >= enough ? Encoding.BigEndianUnicode : null;
        return guess is not null && !HasControlCharacters(guess.GetString(start[..(start.Length / 2 * 2)])) ? guess : null;
    }

    private static bool HasControlCharacters(string text) => text.Any(c => char.IsControl(c) && c is not ('\t' or '\n' or '\r' or '\f'));

    /// <summary>Gets the content of one file in pieces, and keeps no more of it than one piece.</summary>
    private sealed class Finder(string text, StringComparison comparison) : Stream
    {
        private const int PieceSize = 32 << 10;

        private byte[]? _sample = new byte[SampleSize];
        private int _sampleLength;
        private Decoder? _decoder;
        private char[] _characters = [];
        private int _kept;

        public bool HasFound { get; private set; }

        /// <summary>True if the file is not text.</summary>
        public bool IsOther { get; private set; }

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (_sample is not null)
            {
                int taken = Math.Min(buffer.Length, _sample.Length - _sampleLength);
                buffer[..taken].CopyTo(_sample.AsSpan(_sampleLength));
                _sampleLength += taken;
                buffer = buffer[taken..];
                if (_sampleLength < _sample.Length)
                {
                    return;
                }

                Start();
            }

            Search(buffer);
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing && _sample is not null)
            {
                Start();
            }

            // Thousands of these wait for the end of the search.
            _characters = [];
            _decoder = null;
            base.Dispose(disposing);
        }

        private void Start()
        {
            ReadOnlySpan<byte> start = _sample.AsSpan(0, _sampleLength);
            _sample = null;
            Encoding? encoding = Detect(start);
            IsOther = encoding is null;
            if (encoding is not null)
            {
                _decoder = encoding.GetDecoder();
                _characters = new char[text.Length - 1 + encoding.GetMaxCharCount(PieceSize)];
                Search(start);
            }
        }

        private void Search(ReadOnlySpan<byte> bytes)
        {
            while (_decoder is not null && !HasFound && bytes.Length > 0)
            {
                ReadOnlySpan<byte> piece = bytes[..Math.Min(bytes.Length, PieceSize)];
                bytes = bytes[piece.Length..];
                int length = _kept + _decoder.GetChars(piece, _characters.AsSpan(_kept), flush: false);
                ReadOnlySpan<char> characters = _characters.AsSpan(0, length);
                HasFound = characters.Contains(text, comparison);

                // The text may begin in this piece and end in the next one.
                _kept = Math.Min(length, text.Length - 1);
                characters[^_kept..].CopyTo(_characters);
            }
        }
    }
}