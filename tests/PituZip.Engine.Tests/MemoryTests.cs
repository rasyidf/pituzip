namespace PituZip.Engine.Tests;

public sealed class MemoryTests : WriteTestBase
{
    [Theory]
    [InlineData("LZMA2:26", 64)]
    [InlineData("LZMA2:1536m", 1536)]
    [InlineData("LZMA:24:lc4", 16)]
    [InlineData("BCJ2 LZMA:26 LZMA:20 LZMA:20", 66)]
    [InlineData("LZMA2:27 CRC32", 128)]
    [InlineData("LZMA2:25 7zAES:19", 32)]
    [InlineData("PPMD:o8:mem20", 1)]
    [InlineData("PPMd:o32:mem2g", 2048)]
    [InlineData("v6:m3:128M", 128)]
    [InlineData("v7:m5:64G", 65536)]
    [InlineData("v7:m0:64G", 0)]
    [InlineData("AES-256 LZMA:eos", 0)]
    [InlineData("Deflate:Maximum", 0)]
    [InlineData("LZMA2:99", 1L << 30)]
    [InlineData("LZMA2:99999999999999m", 1L << 30)]
    [InlineData("LZMA2:", 0)]
    [InlineData("", 0)]
    public void Reads_the_dictionary_from_the_method(string method, long megabytes) =>
        Assert.Equal(megabytes << 20, MemoryEstimate.OfMethod(method));

    [Fact]
    public void Estimates_what_the_engine_reports()
    {
        string path = Path.Combine(Root, "a.rar");
        RarBuilder.WriteClaim(path, 1 | (3 << 7) | (19 << 10));
        using (SevenZipArchive rar = Library.Open(path))
        {
            Assert.Equal((64L << 30) + (2 << 20), MemoryEstimate.ToExtract(rar.Entries));
        }

        using SevenZipArchive plain = Library.Open(Fixture("plain.7z"));
        Assert.InRange(MemoryEstimate.ToExtract(plain.Entries), 1, 1 << 30);
        Assert.Equal(0, MemoryEstimate.ToExtract([]));
    }
}