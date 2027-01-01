namespace PituZip.Engine.Tests;

public sealed class CreateTests : WriteTestBase
{
    private sealed class Reporter(Action<OperationProgress> action) : IProgress<OperationProgress>
    {
        public void Report(OperationProgress value) => action(value);
    }

    [Theory]
    [InlineData("7z")]
    [InlineData("zip")]
    [InlineData("tar")]
    public void Round_trips_files_folders_times_and_modes(string format)
    {
        string script = WriteSource("run.sh", "#!/bin/sh");
        var time = new DateTime(2021, 3, 4, 5, 6, 8, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(script, time);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        using SevenZipArchive archive = Library.Open(CreateSample(format));
        Assert.Equal(format, archive.Format.Name);
        Assert.True(archive.CanEdit);
        Assert.False(archive.IsEncrypted);
        Assert.Equal(["src", "src/a.txt", "src/empty-dir", "src/empty.txt", "src/run.sh", "src/sub", "src/sub/b.txt", "src/sub/ünï-文-😀.txt"],
            Paths(archive));

        Assert.True(archive.Extract(Output).IsSuccess);
        Assert.Equal("beta", ReadOutput("src/sub/b.txt"));
        Assert.Equal("unicode", ReadOutput("src/sub/ünï-文-😀.txt"));
        Assert.True(Directory.Exists(Path.Combine(Output, "src", "empty-dir")));
        string extracted = Path.Combine(Output, "src", "run.sh");
        Assert.Equal(time, File.GetLastWriteTimeUtc(extracted));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(File.GetUnixFileMode(script), File.GetUnixFileMode(extracted));
        }

        AssertNoLeftovers();
    }

    public static TheoryData<string, CompressionMethod, string> Methods => new()
    {
        { "7z", CompressionMethod.Automatic, "LZMA2" },
        { "7z", CompressionMethod.Lzma2, "LZMA2" },
        { "7z", CompressionMethod.Lzma, "LZMA:" },
        { "7z", CompressionMethod.Ppmd, "PPMD" },
        { "7z", CompressionMethod.BZip2, "BZip2" },
        { "zip", CompressionMethod.Automatic, "Deflate" },
        { "zip", CompressionMethod.Deflate, "Deflate" },
        { "zip", CompressionMethod.Deflate64, "Deflate64" },
        { "zip", CompressionMethod.BZip2, "BZip2" },
        { "zip", CompressionMethod.Lzma, "LZMA" },
    };

    [Theory]
    [MemberData(nameof(Methods))]
    public void Uses_the_chosen_method(string format, CompressionMethod method, string expected)
    {
        using SevenZipArchive archive = CreateText(new CreateOptions(Format(format)) { Method = method, DictionaryMegabytes = 1, Threads = 1 });
        Assert.StartsWith(expected, archive.Entries[0].Method);
        Assert.True(archive.Test().IsSuccess);
    }

    [Fact]
    public void Uses_the_chosen_dictionary_and_solid_setting()
    {
        // The engine lowers the dictionary to the data size, so only a small one shows.
        using SevenZipArchive archive = CreateText(new CreateOptions(Format("7z")) { DictionaryMegabytes = 1, Solid = false });
        Assert.Equal("LZMA2:20", archive.Entries[0].Method);
        Assert.All(archive.Entries, e => Assert.NotNull(e.PackedSize));
    }

    [Fact]
    public void Store_ignores_the_method_and_wrong_methods_are_refused()
    {
        using SevenZipArchive archive = CreateText(new CreateOptions(Format("7z")) { Strength = CompressionStrength.Store, Method = CompressionMethod.Lzma });
        Assert.Equal("Copy", archive.Entries[0].Method);
        archive.Dispose();
        File.Delete(Archive("7z"));
        Assert.Contains("does not work", Assert.Throws<SevenZipException>(
            () => CreateText(new CreateOptions(Format("zip")) { Method = CompressionMethod.Ppmd })).Message);
        AssertNoLeftovers();
    }

    private SevenZipArchive CreateText(CreateOptions options)
    {
        string text = string.Concat(Enumerable.Range(0, 300_000).Select(i => $"line {i} "));
        string[] files = [WriteSource("big.txt", text), WriteSource("other.txt", text)];
        string path = Archive(options.Format.Name);
        Library.Create(path, SourceScan.Run(files).Items, options);
        return Library.Open(path);
    }

    [Theory]
    [InlineData("7z", false)]
    [InlineData("7z", true)]
    [InlineData("zip", false)]
    public void Encrypts(string format, bool encryptNames)
    {
        string path = CreateSample(format, Password, encryptNames);
        if (encryptNames)
        {
            Assert.Throws<ArchivePasswordException>(() => Library.Open(path));
        }

        using SevenZipArchive archive = Library.Open(path, encryptNames ? Password : null);
        Assert.True(archive.IsEncrypted);
        ArchiveEntry entry = Find(archive, "src/a.txt");
        Assert.True(entry.IsEncrypted);
        Assert.Contains("AES", entry.Method);
        archive.Password = "wrong";
        Assert.False(archive.Test([entry]).IsSuccess);
        archive.Password = Password;
        Assert.True(archive.Test().IsSuccess);
    }

    [Fact]
    public void Password_with_emoji_works()
    {
        IReadOnlyList<SourceItem> items = SourceScan.Run([WriteSource("a.txt", "a")]).Items;
        Library.Create(Archive("7z"), items, new CreateOptions(Format("7z")) { Password = "pä😀" });
        using SevenZipArchive archive = Library.Open(Archive("7z"), "pä😀");
        Assert.True(archive.Test().IsSuccess);
        archive.Password = "pä😁";
        Assert.False(archive.Test().IsSuccess);
    }

    [Fact]
    public void Rejects_passwords_the_format_cannot_use()
    {
        IReadOnlyList<SourceItem> items = SourceScan.Run([WriteSource("a.txt", "a")]).Items;
        Assert.Contains("English", Assert.Throws<SevenZipException>(() =>
            Library.Create(Archive("zip"), items, new CreateOptions(Format("zip")) { Password = "pässword" })).Message);
        Assert.Throws<SevenZipException>(() =>
            Library.Create(Archive("tar"), items, new CreateOptions(Format("tar")) { Password = "x" }));
        Assert.Throws<SevenZipException>(() => Library.Create(Archive("iso"), items, new CreateOptions(Format("Iso"))));
        Assert.Equal(["src/a.txt"], Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(Root, f).Replace('\\', '/')));
    }

    [Theory]
    [InlineData("7z")]
    [InlineData("zip")]
    public void Strength_changes_the_size(string format)
    {
        IReadOnlyList<SourceItem> items = SourceScan.Run([WriteSource("a.txt", new string('x', 100_000))]).Items;
        Library.Create(Archive(format), items, new CreateOptions(Format(format)) { Strength = CompressionStrength.Store });
        Assert.True(new FileInfo(Archive(format)).Length > 100_000);
        Library.Create(Archive(format), items, new CreateOptions(Format(format)) { Strength = CompressionStrength.Ultra }, overwrite: true);
        Assert.True(new FileInfo(Archive(format)).Length < 2_000);
    }

    [Fact]
    public void Keeps_an_existing_file_unless_told_to_overwrite()
    {
        File.WriteAllText(Archive("7z"), "mine");
        IReadOnlyList<SourceItem> items = SourceScan.Run([WriteSource("a.txt", "a")]).Items;
        Assert.Throws<IOException>(() => Library.Create(Archive("7z"), items, new CreateOptions(Format("7z"))));
        Assert.Equal("mine", File.ReadAllText(Archive("7z")));
    }

    [Theory]
    [InlineData("7z")]
    [InlineData("zip")]
    [InlineData("tar")]
    public void Unreadable_file_is_reported_and_the_rest_is_added(string format)
    {
        WriteSource("a.txt", "a");
        string gone = WriteSource("gone.txt", "gone");
        WriteSource("z.txt", "z");
        IReadOnlyList<SourceItem> items = SourceScan.Run([Source]).Items;
        File.Delete(gone);

        OperationSummary summary = Library.Create(Archive(format), items, new CreateOptions(Format(format)));
        EntryIssue issue = Assert.Single(summary.Issues);
        Assert.Equal((gone, EntryStatus.ReadError), (issue.Path, issue.Status));
        Assert.Equal(3, summary.SucceededCount);
        using SevenZipArchive archive = Library.Open(Archive(format));
        Assert.True(archive.Test().IsSuccess);
        Assert.Equal(["src", "src/a.txt", "src/z.txt"], Paths(archive));
    }

    [Theory]
    [InlineData("7z")]
    [InlineData("zip")]
    [InlineData("tar")]
    public void Packs_more_files_than_the_handle_limit(string format)
    {
        for (int i = 0; i < 3000; i++)
        {
            WriteSource($"{i}.txt", $"file {i}");
        }

        Library.Create(Archive(format), SourceScan.Run([Source]).Items, new CreateOptions(Format(format)));
        using SevenZipArchive archive = Library.Open(Archive(format));
        Assert.Equal(3001, archive.Entries.Count);
        Assert.True(archive.Test().IsSuccess);
    }

    [Theory]
    [InlineData("7z")]
    [InlineData("zip")]
    public void Reports_progress_of_each_file(string format)
    {
        var data = new byte[12 * 1024 * 1024];
        new Random(1).NextBytes(data);
        string[] files = [WriteSource("a.bin", ""), WriteSource("b.bin", "")];
        Array.ForEach(files, f => File.WriteAllBytes(f, data));
        var reports = new List<OperationProgress>();
        Library.Create(Archive(format), SourceScan.Run(files).Items, new CreateOptions(Format(format)),
            progress: new Reporter(p => { lock (reports) { reports.Add(p); } }));

        Assert.All(["a.bin", "b.bin"], name => Assert.Contains(reports, p => p.CurrentPath == name && p.CurrentCompleted > 0));
        Assert.All(reports, p => Assert.True(p.CurrentCompleted <= p.CurrentTotal));
        Assert.Contains(reports, p => p.CurrentTotal == (ulong)data.Length && p.Total >= 2 * (ulong)data.Length);
    }

    [Theory]
    [InlineData("7z")]
    [InlineData("zip")]
    public void Cancelling_leaves_nothing_behind(string format)
    {
        var data = new byte[24 * 1024 * 1024];
        new Random(1).NextBytes(data);
        string file = WriteSource("large.bin", "");
        File.WriteAllBytes(file, data);
        using var source = new CancellationTokenSource();
        var progress = new Reporter(p =>
        {
            if (p.Completed > 0)
            {
                source.Cancel();
            }
        });

        Assert.ThrowsAny<OperationCanceledException>(() => Library.Create(Archive(format), SourceScan.Run([file]).Items,
            new CreateOptions(Format(format)), progress: progress, cancellationToken: source.Token));
        Assert.False(File.Exists(Archive(format)));
        AssertNoLeftovers();
    }

    [Fact]
    public void Scan_does_not_follow_links_and_skips_the_archive_itself()
    {
        WriteSource("a.txt", "a");
        string own = WriteSource("own.7z", "");
        Directory.CreateSymbolicLink(Path.Combine(Source, "loop"), Source);

        SourceScan scan = SourceScan.Run([Source + "/"], "in/here", own);
        Assert.Equal(["in/here/src", "in/here/src/a.txt", "in/here/src/loop"], scan.Items.Select(i => i.ArchivePath));
        Assert.Equal(Source.Replace('\\', '/'), scan.Items[2].LinkTarget);
        Assert.Empty(scan.Issues);
        Assert.Equal(EntryStatus.ReadError, Assert.Single(SourceScan.Run([Path.Combine(Root, "none")]).Issues).Status);
    }

}