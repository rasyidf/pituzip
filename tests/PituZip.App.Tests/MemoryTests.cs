using PituZip.App.Services;
using PituZip.Engine;

namespace PituZip.App.Tests;

/// <summary>The question before extracting needs a lot of memory.</summary>
public sealed class MemoryTests : AppTestBase
{
    [Fact]
    public async Task Asks_before_using_much_memory()
    {
        ViewModel.MemoryLimit = 1;
        Dialogs.Extract = new ExtractRequest(Output, OverwriteMode.Overwrite);
        Dialogs.Confirm = false;
        await ViewModel.OpenPathAsync(Fixture("plain.7z"));
        await ViewModel.ExtractCommand.ExecuteAsync(null);
        Assert.Contains("plain.7z needs about", Assert.Single(Dialogs.Confirmations));
        Assert.Equal("Cancelled", ViewModel.Status);
        Assert.Empty(OutputFiles());

        // After a yes, the same archive does not ask again.
        Dialogs.Confirm = true;
        await ViewModel.ExtractCommand.ExecuteAsync(null);
        await ViewModel.TestCommand.ExecuteAsync(null);
        Assert.Equal(2, Dialogs.Confirmations.Count);
        Assert.NotEmpty(OutputFiles());
    }

    [Fact]
    public async Task Asks_again_after_the_archive_was_closed()
    {
        ViewModel.MemoryLimit = 1;
        for (int i = 1; i <= 2; i++)
        {
            await ViewModel.OpenPathAsync(Fixture("plain.7z"));
            await ViewModel.TestCommand.ExecuteAsync(null);
            Assert.Equal(i, Dialogs.Confirmations.Count);
        }
    }

    [Fact]
    public async Task Does_not_ask_for_usual_archives()
    {
        Assert.InRange(ViewModel.MemoryLimit, 1, 4L << 30);
        await ViewModel.OpenPathAsync(Fixture("plain.7z"));
        await ViewModel.TestCommand.ExecuteAsync(null);
        ViewModel.MemoryLimit = 1;
        await ViewModel.OpenPathAsync(CreateZip("a.zip", ("a.txt", [1])));
        await ViewModel.TestCommand.ExecuteAsync(null);
        Assert.Empty(Dialogs.Confirmations);
    }

    [Fact]
    public async Task Several_archives_go_on_after_a_no()
    {
        ViewModel.MemoryLimit = 1;
        Dialogs.Confirm = false;
        Dialogs.Extract = new ExtractRequest(Output, OverwriteMode.Overwrite);
        await ViewModel.OpenPathsAsync([Fixture("plain.7z"), CreateZip("b.zip", ("b.txt", [1]))]);
        Assert.Equal(["b/b.txt"], OutputFiles());
        Assert.StartsWith("plain.7z: skipped, because it needs about", Assert.Single(Dialogs.LastDetails));
    }
}