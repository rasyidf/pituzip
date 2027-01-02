using System.Buffers.Binary;

namespace PituZip.Engine.Tests;

/// <summary>Archives behind a Windows program, and what is said about that program.</summary>
public sealed class SelfExtractorTests : WriteTestBase
{
    private const string Setup = ";!@Install@!UTF-8!\nRunProgram=\"setup.exe\"\n;!@InstallEnd@!";

    private static byte[] Program => File.ReadAllBytes(SelfExtractor.ModulePath!);

    /// <summary>Puts parts behind each other in one file.</summary>
    private string Join(params byte[][] parts)
    {
        string path = Path.Combine(Root, "setup.exe");
        File.WriteAllBytes(path, [.. parts.SelectMany(p => p)]);
        return path;
    }

    private byte[] CreateArchive(string kind)
    {
        string path = Path.Combine(Root, "a." + kind);
        if (kind == "rar")
        {
            RarBuilder.Write(path, ("a.txt", Text("hello")));
        }
        else
        {
            Library.Create(path, SourceScan.Run([WriteSource("a.txt", "hello")]).Items, new CreateOptions(Format(kind)));
        }

        return File.ReadAllBytes(path);
    }

    /// <summary>Writes into the header that a signature is at some place.</summary>
    private static byte[] WithSignature(byte[] program, int start, int length)
    {
        int header = BinaryPrimitives.ReadInt32LittleEndian(program.AsSpan(60)) + 24;
        int entry = header + (BinaryPrimitives.ReadUInt16LittleEndian(program.AsSpan(header)) == 0x20B ? 112 : 96) + 32;
        BinaryPrimitives.WriteInt32LittleEndian(program.AsSpan(entry), start);
        BinaryPrimitives.WriteInt32LittleEndian(program.AsSpan(entry + 4), length);
        return program;
    }

    [Theory]
    [InlineData("7z")]
    [InlineData("zip")]
    [InlineData("rar")]
    public void An_archive_behind_a_program_opens(string kind)
    {
        string path = Join(Program, CreateArchive(kind));
        using SevenZipArchive archive = Library.Open(path);
        Assert.True(archive.IsBehindProgram);
        Assert.Equal(Program.Length, archive.ArchiveStart);
        Assert.False(archive.CanEdit);
        Assert.True(archive.Extract(Output).IsSuccess);
        Assert.Equal("hello", File.ReadAllText(Path.Combine(Output, "a.txt")));

        ProgramFacts facts = archive.InspectProgram()!;
        Assert.Equal(("7-Zip 26.06", null, false, SignatureState.None), (facts.KnownAs, facts.Instructions, facts.HasOtherData, facts.Signature));

        using SevenZipArchive stream = Library.Open(File.OpenRead(path), "setup.exe", isDownloaded: true);
        Assert.Equal(facts, stream.InspectProgram());
    }

    [Fact]
    public void A_zip_that_counts_from_the_start_of_the_program_opens_too()
    {
        byte[] zip = CreateArchive("zip");
        int list = zip.AsSpan().IndexOf("PK\u0001\u0002"u8), end = zip.AsSpan().LastIndexOf("PK\u0005\u0006"u8);
        foreach (int offset in (int[])[list + 42, end + 16])
        {
            Span<byte> field = zip.AsSpan(offset);
            BinaryPrimitives.WriteInt32LittleEndian(field, BinaryPrimitives.ReadInt32LittleEndian(field) + Program.Length);
        }

        using SevenZipArchive archive = Library.Open(Join(Program, zip));
        Assert.True(archive.Test().IsSuccess);
        Assert.Equal((true, (long)Program.Length, false), (archive.IsBehindProgram, archive.ArchiveStart, archive.CanEdit));
    }

    [Fact]
    public void A_changed_program_is_not_known()
    {
        byte[] program = Program;
        program[5000] ^= 1;
        using SevenZipArchive archive = Library.Open(Join(program, CreateArchive("7z")));
        ProgramFacts facts = archive.InspectProgram()!;
        Assert.Equal((null, false), (facts.KnownAs, facts.HasOtherData));
    }

    [Theory]
    [InlineData(Setup, Setup, false)]
    [InlineData("something else", null, true)]
    [InlineData("x" + Setup, Setup, true)]
    [InlineData("\0\0\0\0", null, false)]
    public void What_is_between_program_and_archive_is_told(string between, string? instructions, bool hasOther)
    {
        using SevenZipArchive archive = Library.Open(Join(Program, Text(between), CreateArchive("7z")));
        ProgramFacts facts = archive.InspectProgram()!;
        Assert.Equal(("7-Zip 26.06", instructions, hasOther), (facts.KnownAs, facts.Instructions, facts.HasOtherData));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_signature_is_seen_before_and_behind_the_archive(bool isBefore)
    {
        byte[] archive = CreateArchive("7z"), signature = [.. Enumerable.Repeat((byte)7, 64)];
        byte[] program = WithSignature(Program, isBefore ? Program.Length : Program.Length + archive.Length, signature.Length);
        using SevenZipArchive opened = Library.Open(isBefore ? Join(program, signature, archive) : Join(program, archive, signature));
        ProgramFacts facts = opened.InspectProgram()!;

        // It is none that Windows could accept. Signing changes the header, so the program is another one.
        Assert.Equal((null, false, OperatingSystem.IsWindows() ? SignatureState.Broken : SignatureState.Unchecked),
            (facts.KnownAs, facts.HasOtherData, facts.Signature));
    }

    [Theory]
    [InlineData("zip")]
    [InlineData("rar")]
    public void An_archive_among_the_data_of_a_program_is_not_shown_instead(string kind)
    {
        byte[] program = Program;
        CreateArchive(kind).CopyTo(program, 100_000);
        using SevenZipArchive archive = Library.Open(Join(program));
        Assert.Equal("PE", archive.Format.Name);
        Assert.Null(archive.InspectProgram());
    }

    [Fact]
    public void Other_files_have_no_program()
    {
        using SevenZipArchive archive = Library.Open(CreateZip("a.zip", ("a", Text("x"))));
        Assert.False(archive.IsBehindProgram);
        Assert.Null(archive.InspectProgram());
    }
}