using SevenZip.Engine.Interop;

namespace SevenZip.Engine.Tests;

public sealed class SafePathTests
{
    [Theory]
    [InlineData("a/./b//c.txt", "a|b|c.txt")]
    [InlineData("..a/b..", "..a|b..")]
    [InlineData("a/../b", null)]
    [InlineData("/a", null)]
    [InlineData("", null)]
    public void Splits_unix_paths(string path, string? expected) =>
        Assert.Equal(expected?.Split('|'), SafePath.Split(path, windows: false));

    [Theory]
    [InlineData(@"a\b.txt", "a|b.txt")]
    [InlineData("console.txt", "console.txt")]
    [InlineData(@"a\..\b", null)]
    [InlineData(@"C:\a", null)]
    [InlineData(@"\\server\share", null)]
    [InlineData("a.txt:stream", null)]
    [InlineData("a/nul.txt", null)]
    [InlineData("a./b", null)]
    public void Splits_windows_paths(string path, string? expected) =>
        Assert.Equal(expected?.Split('|'), SafePath.Split(path, windows: true));

    [Fact]
    public void Decodes_both_forms_of_wide_characters() =>
        Assert.Equal("a😀😀", NativeString.DecodeWide([0x61, 0x1F600, 0xD83D, 0xDE00]));
}