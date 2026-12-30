using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;

using SevenZip.App.Models;
using SevenZip.App.Services;
using SevenZip.App.Views;
using SevenZip.Engine;

namespace SevenZip.App.Tests;

public sealed class WindowTests : AppTestBase
{
    private async Task<MainWindow> ShowAsync(string fixture)
    {
        var window = new MainWindow { DataContext = ViewModel };
        window.Show();
        await ViewModel.OpenPathAsync(Fixture(fixture));
        window.UpdateLayout();
        return window;
    }

    [AvaloniaFact]
    public async Task Shows_rows_and_navigates_with_the_keyboard()
    {
        MainWindow window = await ShowAsync("plain.7z");
        DataGrid grid = window.FindControl<DataGrid>("ItemsGrid")!;
        Assert.False(window.FindControl<Control>("StartView")!.IsVisible);
        Assert.Single(grid.GetVisualDescendants().OfType<DataGridRow>(), r => r.IsVisible);

        grid.Focus();
        grid.SelectedIndex = 0;
        Assert.Single(ViewModel.SelectedItems);
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Assert.Equal("docs", ViewModel.CurrentFolder!.Name);
        Assert.Empty(ViewModel.SelectedItems);

        window.UpdateLayout();
        grid.SelectedItem = ViewModel.Items[1];
        grid.Focus();
        window.KeyPressQwerty(PhysicalKey.Backspace, RawInputModifiers.None);
        Assert.Null(ViewModel.CurrentFolder!.Parent);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Selection_changes_the_extract_button()
    {
        MainWindow window = await ShowAsync("plain.7z");
        ViewModel.NavigateCommand.Execute(ViewModel.Items[0]);
        Dispatcher.UIThread.RunJobs();
        DataGrid grid = window.FindControl<DataGrid>("ItemsGrid")!;
        grid.SelectedItems.Add(ViewModel.Items[1]);
        grid.SelectedItems.Add(ViewModel.Items[2]);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Extract selected (2)", window.FindControl<Ribbon>("RibbonView")!.FindControl<TextBlock>("ExtractText")!.Text);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Extract_dialog_returns_the_choices()
    {
        var owner = new Window();
        owner.Show();
        var dialog = new ExtractDialog(Output, "everything", Settings);
        Task<ExtractRequest?> result = dialog.ShowDialog<ExtractRequest?>(owner);

        TextBox destination = dialog.FindControl<TextBox>("DestinationBox")!;
        destination.Text = "relative";
        Dispatcher.UIThread.RunJobs();
        Assert.False(dialog.FindControl<Button>("ExtractButton")!.IsEnabled);
        destination.Text = Output;
        Dispatcher.UIThread.RunJobs();
        dialog.FindControl<ComboBox>("OverwriteBox")!.SelectedIndex = 2;
        dialog.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);

        Assert.Equal(new ExtractRequest(Output, OverwriteMode.Rename), await result);
        owner.Close();
    }

    [AvaloniaFact]
    public async Task Password_dialog_returns_text_or_null()
    {
        var owner = new Window();
        owner.Show();
        var dialog = new PasswordDialog("a.7z", previousWasWrong: true);
        Task<PasswordAnswer?> result = dialog.ShowDialog<PasswordAnswer?>(owner);
        Assert.False(dialog.FindControl<Control>("RememberPanel")!.IsVisible);
        Assert.True(dialog.FindControl<Control>("WrongPassword")!.IsVisible);
        Assert.False(dialog.FindControl<Button>("OkButton")!.IsEnabled);
        dialog.KeyTextInput("secret");
        dialog.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Assert.Equal(new PasswordAnswer("secret", null), await result);

        dialog = new PasswordDialog("a.7z", previousWasWrong: false);
        result = dialog.ShowDialog<PasswordAnswer?>(owner);
        dialog.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.Null(await result);
        owner.Close();
    }

    [AvaloniaFact]
    public async Task Dropping_a_file_on_the_left_opens_it()
    {
        MainWindow window = await ShowAsync("plain.7z");
        await DropAsync(window, x: 200, Fixture("encrypted.zip"));
        Assert.StartsWith("encrypted.zip", ViewModel.Title);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Dropping_on_the_right_adds_and_folders_are_always_added()
    {
        string archive = Path.Combine(Root, "copy.7z");
        File.Copy(Fixture("plain.7z"), archive);
        var window = new MainWindow { DataContext = ViewModel };
        window.Show();
        await ViewModel.OpenPathAsync(archive);

        await DropAsync(window, x: 700, Fixture("encrypted.zip"));
        Assert.StartsWith("copy.7z", ViewModel.Title);
        Assert.Contains(ViewModel.Items, i => i.Name == "encrypted.zip");

        string folder = Directory.CreateDirectory(Path.Combine(Root, "dropped")).FullName;
        await DropAsync(window, x: 200, folder);
        Assert.Contains(ViewModel.Items, i => i.Name == "dropped");
        window.Close();
    }

    [AvaloniaFact]
    public async Task Compress_dialog_checks_and_returns_the_choices()
    {
        var owner = new Window();
        owner.Show();
        var dialog = new CompressDialog(Path.Combine(Root, "report.v2"), "report", Settings);
        Task<CompressRequest?> result = dialog.ShowDialog<CompressRequest?>(owner);
        TextBox path = dialog.FindControl<TextBox>("PathBox")!;
        TextBox password = dialog.FindControl<TextBox>("PasswordBox")!;
        ComboBox format = dialog.FindControl<ComboBox>("FormatBox")!;
        Button create = dialog.FindControl<Button>("CreateButton")!;
        Assert.Equal(Path.Combine(Root, "report.v2.7z"), path.Text);

        password.Text = "pä";
        Dispatcher.UIThread.RunJobs();
        Assert.False(create.IsEnabled);
        dialog.FindControl<TextBox>("RepeatBox")!.Text = "pä";
        dialog.FindControl<CheckBox>("EncryptNamesBox")!.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.True(create.IsEnabled);

        format.SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(Path.Combine(Root, "report.v2.zip"), path.Text);
        Assert.False(create.IsEnabled);
        format.SelectedIndex = 2;
        Dispatcher.UIThread.RunJobs();
        Assert.True(create.IsEnabled);
        format.SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();

        dialog.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Assert.Equal(new CompressRequest(Path.Combine(Root, "report.v2.7z"), "7z", CompressionStrength.Normal, "pä", true), await result);
        owner.Close();
    }

    [AvaloniaFact]
    public async Task Rename_dialog_selects_the_stem_and_rejects_slashes()
    {
        var owner = new Window();
        owner.Show();
        var dialog = new RenameDialog("a.txt");
        Task<string?> result = dialog.ShowDialog<string?>(owner);
        Dispatcher.UIThread.RunJobs();
        TextBox name = dialog.FindControl<TextBox>("NameBox")!;
        Assert.Equal((0, 1), (name.SelectionStart, name.SelectionEnd));
        dialog.KeyTextInput("b/");
        Dispatcher.UIThread.RunJobs();
        Assert.False(dialog.FindControl<Button>("OkButton")!.IsEnabled);
        dialog.KeyPressQwerty(PhysicalKey.Backspace, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        dialog.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Assert.Equal("b.txt", await result);
        owner.Close();
    }

    [AvaloniaFact]
    public async Task Delete_key_asks_before_deleting()
    {
        MainWindow window = await ShowAsync("plain.7z");
        Dialogs.Confirm = false;
        DataGrid grid = window.FindControl<DataGrid>("ItemsGrid")!;
        grid.Focus();
        grid.SelectedIndex = 0;
        window.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);
        Assert.Contains("Delete docs from plain.7z", Assert.Single(Dialogs.Confirmations));
        Assert.Single(ViewModel.Items);
        window.Close();
    }

    private async Task DropAsync(MainWindow window, double x, string path)
    {
        var uri = new Uri(path);
        IStorageItem? item = Directory.Exists(path)
            ? await window.StorageProvider.TryGetFolderFromPathAsync(uri)
            : await window.StorageProvider.TryGetFileFromPathAsync(uri);
        var data = new DataTransfer();
        data.Add(DataTransferItem.CreateFile(item!));
        var point = new Avalonia.Point(x, 300);
        window.DragDrop(point, Avalonia.Input.Raw.RawDragEventType.DragEnter, data, DragDropEffects.Copy);
        window.DragDrop(point, Avalonia.Input.Raw.RawDragEventType.DragOver, data, DragDropEffects.Copy);
        Assert.True(window.FindControl<Control>("DropHint")!.IsVisible);
        window.DragDrop(point, Avalonia.Input.Raw.RawDragEventType.Drop, data, DragDropEffects.Copy);
        Assert.False(window.FindControl<Control>("DropHint")!.IsVisible);

        // The drop runs several steps in a row, so wait until it stays idle.
        for (int idle = 0, i = 0; idle < 5 && i < 500; i++)
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
            idle = ViewModel.IsBusy ? 0 : idle + 1;
        }
    }
}