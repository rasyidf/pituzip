using System.IO.Compression;

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;

using PituZip.App.Views;

namespace PituZip.App.Tests;

/// <summary>Editing the path above the list.</summary>
public sealed class AddressTests : AppTestBase
{
    private async Task GoAsync(string text)
    {
        ViewModel.EditAddressCommand.Execute(null);
        ViewModel.AddressText = text;
        await ViewModel.GoToAddressCommand.ExecuteAsync(null);
    }

    private string CreateNested()
    {
        string inner = CreateZip("inner.zip", ("deep/b.txt", [2]));
        return CreateZip("outer.zip", ("docs/inner.zip", File.ReadAllBytes(inner)), ("docs/a.txt", [1]), ("other/c.txt", [3]));
    }

    private static string Join(params string[] parts) => string.Join(Path.DirectorySeparatorChar, parts);

    [Fact]
    public async Task Goes_to_folders_and_files_on_disk()
    {
        string folder = Directory.CreateDirectory(Path.Combine(Home, "docs", "my notes")).FullName;
        string file = Path.Combine(folder, "a.txt");
        File.WriteAllText(file, "a");
        await GoAsync(folder);
        Assert.Equal((folder, false, true), (Start.CurrentPath, ViewModel.IsEditingAddress, ViewModel.IsExplorer));
        await GoAsync("..");
        Assert.Equal(Path.Combine(Home, "docs"), Start.CurrentPath);
        await GoAsync("my notes" + Path.DirectorySeparatorChar);
        Assert.Equal(folder, Start.CurrentPath);
        await GoAsync("~");
        Assert.Equal(Home, Start.CurrentPath);

        await GoAsync($" \"{file}\" ");
        Assert.Equal((folder, file), (Start.CurrentPath, Start.ItemToShow?.Path));
    }

    [Fact]
    public async Task Says_if_there_is_nothing_and_stays()
    {
        await GoAsync(Path.Combine(Home, "missing", "x"));
        Assert.True(ViewModel.IsEditingAddress);
        Assert.Equal("Nothing found there", ViewModel.AddressProblem);
        ViewModel.AddressText += "y";
        Assert.Empty(ViewModel.AddressProblem);
        await GoAsync(" ");
        Assert.NotEmpty(ViewModel.AddressProblem);
        await GoAsync("a\0b");
        Assert.NotEmpty(ViewModel.AddressProblem);
        ViewModel.CancelAddressCommand.Execute(null);
        Assert.Equal((false, Home), (ViewModel.IsEditingAddress, Start.CurrentPath));
    }

    [Fact]
    public async Task Goes_on_into_archives_and_archives_inside_them()
    {
        string outer = CreateNested();
        await GoAsync(Join(outer, "docs"));
        Assert.Equal("docs", ViewModel.CurrentFolder!.FullPath);

        await GoAsync(Join(outer, "docs", "inner.zip", "deep"));
        Assert.Equal(["outer.zip", "docs", "inner.zip", "deep"], ViewModel.Breadcrumbs.Select(c => c.Name));
        ViewModel.EditAddressCommand.Execute(null);
        Assert.Equal(Join(outer, "docs", "inner.zip", "deep"), ViewModel.AddressText);

        // Both are open, so this only goes back.
        await GoAsync(Join("..", "..", "..", "other"));
        Assert.Equal(["outer.zip", "other"], ViewModel.Breadcrumbs.Select(c => c.Name));

        await GoAsync(Join(outer, "docs", "a.txt"));
        Assert.Equal("docs", ViewModel.CurrentFolder!.FullPath);
        await GoAsync(Join(outer, "none"));
        Assert.Equal((true, "docs"), (ViewModel.AddressProblem.Length > 0, ViewModel.CurrentFolder!.FullPath));

        await GoAsync(Home);
        Assert.Equal((false, Home), (ViewModel.HasArchive, Start.CurrentPath));
        await GoAsync(Join(outer, "docs", "inner.zip", "none"));
        Assert.Contains("Nothing found there", ViewModel.Status);
        Assert.Empty(Dialogs.Messages);
    }

    [Fact]
    public async Task The_path_of_a_folder_in_a_tar_gz_works_again()
    {
        string path = Path.Combine(Root, "a.tar.gz");
        string source = Directory.CreateDirectory(Path.Combine(Root, "src", "sub")).FullName;
        File.WriteAllText(Path.Combine(source, "x.txt"), "x");
        using (var gzip = new GZipStream(File.Create(path), CompressionLevel.Fastest))
        {
            System.Formats.Tar.TarFile.CreateFromDirectory(Path.Combine(Root, "src"), gzip, includeBaseDirectory: false);
        }

        await GoAsync(Join(path, "sub"));
        Assert.Equal("sub", ViewModel.CurrentFolder!.FullPath);
        ViewModel.EditAddressCommand.Execute(null);
        string text = ViewModel.AddressText;
        await GoAsync(Home);
        await GoAsync(text);
        Assert.Equal("sub", ViewModel.CurrentFolder!.FullPath);
    }

    [AvaloniaFact]
    public async Task The_path_is_a_text_box_while_it_is_edited()
    {
        string folder = Directory.CreateDirectory(Path.Combine(Home, "docs")).FullName;
        var window = new MainWindow { DataContext = ViewModel };
        window.Show();
        RawInputModifiers command = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;
        window.KeyPressQwerty(PhysicalKey.G, command | RawInputModifiers.Shift);
        Dispatcher.UIThread.RunJobs();
        TextBox box = window.FindControl<TextBox>("AddressBox")!;
        Assert.True(box.IsFocused && box.IsEffectivelyVisible);
        Assert.Equal(Home, box.SelectedText);

        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.False(box.IsEffectivelyVisible);

        ViewModel.EditAddressCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        window.KeyTextInput(folder);
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        for (int i = 0; i < 200 && Start.CurrentPath != folder; i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
        }

        Assert.Equal((folder, false), (Start.CurrentPath, ViewModel.IsEditingAddress));
        window.Close();
    }
}