using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;

using PituZip.App.Models;
using PituZip.App.Views;

namespace PituZip.App.Tests;

/// <summary>The table with checksums.</summary>
public sealed class ChecksumDialogTests
{
    private static readonly ChecksumTable Table = new("photos.zip",
        [new ChecksumValue("CRC-32", "cbf43926"), new ChecksumValue("MD5", "25f9e794323b453885f5181f1b624d0b")]);

    [Theory]
    [InlineData("cbf43926", "CRC-32")]
    [InlineData("  25F9E794323B453885F5181F1B624D0B  photos.zip", "MD5")]
    [InlineData("MD5 (photos.zip) = 25f9e794323b453885f5181f1b624d0b", "MD5")]
    [InlineData("25f9e794323b453885f5181f1b624d0", null)]
    [InlineData("25f9e794323b453885f5181f1b624d0bff", null)]
    [InlineData("", null)]
    public void Finds_a_published_checksum(string text, string? expected) => Assert.Equal(expected, Table.Find(text)?.Name);

    [Fact]
    public void Copies_names_only_with_several()
    {
        Assert.Equal($"CRC-32: cbf43926{Environment.NewLine}MD5: 25f9e794323b453885f5181f1b624d0b", Table.Text);
        Assert.Equal("cbf43926", (Table with { Values = [Table.Values[0]] }).Text);
    }

    [AvaloniaFact]
    public void Marks_the_line_that_is_the_same()
    {
        var dialog = new ChecksumDialog("Checksums", Table);
        dialog.Show();
        ChecksumRow[] rows = [.. dialog.FindControl<ItemsControl>("RowList")!.Items.Cast<ChecksumRow>()];
        TextBox box = dialog.FindControl<TextBox>("CompareBox")!;
        TextBlock result = dialog.FindControl<TextBlock>("ResultText")!;
        box.Text = Table.Values[1].Value;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal([false, true], rows.Select(r => r.IsMatch));
        Assert.Equal("The same as MD5.", result.Text);

        box.Text = "12345678";
        Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain(rows, r => r.IsMatch);
        Assert.Contains("error", result.Classes);
        dialog.Close();
    }
}