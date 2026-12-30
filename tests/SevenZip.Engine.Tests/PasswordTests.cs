namespace SevenZip.Engine.Tests;

public sealed class PasswordTests : ArchiveTestBase
{
    [Theory]
    [InlineData("encrypted.7z")]
    [InlineData("encrypted.zip")]
    public void Encrypted_items_need_the_right_password(string fixture)
    {
        using SevenZipArchive archive = Library.Open(Fixture(fixture));
        Assert.Contains(archive.Entries, e => e.IsEncrypted);
        Assert.False(Assert.Throws<ArchivePasswordException>(() => archive.Extract(Output)).WasProvided);

        archive.Password = "wrong";
        OperationSummary summary = archive.Extract(Output);
        Assert.Contains(summary.Issues, i => i.Status == EntryStatus.WrongPassword);
        Assert.DoesNotContain("docs/hello.txt", OutputFiles());

        archive.Password = Password;
        Assert.True(archive.Test().IsSuccess);
        archive.Extract(Output, overwrite: OverwriteMode.Overwrite);
        Assert.Equal("hello\n", File.ReadAllText(Path.Combine(Output, "docs", "hello.txt")));
    }

    [Fact]
    public void Encrypted_file_list_needs_the_password_to_open()
    {
        string path = Fixture("encrypted-names.7z");
        Assert.False(Assert.Throws<ArchivePasswordException>(() => Library.Open(path)).WasProvided);
        Assert.True(Assert.Throws<ArchivePasswordException>(() => Library.Open(path, "wrong")).WasProvided);

        using SevenZipArchive archive = Library.Open(path, Password);
        Assert.True(archive.Extract(Output).IsSuccess);
        Assert.Contains("docs/hello.txt", OutputFiles());
    }
}