using CommunityToolkit.Mvvm.Input;

using SevenZip.App.Models;

namespace SevenZip.App.ViewModels;

// Actions of the start page, and going back to it.
public sealed partial class MainWindowViewModel
{
    /// <summary>Closes the archive and shows the start page.</summary>
    [RelayCommand(CanExecute = nameof(CanWorkOnArchive))]
    private async Task CloseAsync()
    {
        CloseArchive();
        Status = string.Empty;
        await Start.RefreshAsync();
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task OpenRecentAsync(RecentArchive item)
    {
        if (File.Exists(item.Path))
        {
            await OpenPathAsync(item.Path);
        }
        else if (await _dialogs.ConfirmAsync("Archive not found",
            $"{item.Name} is no longer in {item.Folder}, or its disk is not connected. Remove it from the recent list?", "Remove"))
        {
            Start.RemoveRecent(item);
        }
    }

    /// <summary>Shows a folder, or tries to open a file as an archive.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task OpenDiskItemAsync(DiskItem? item) => item switch
    {
        null => Task.CompletedTask,
        { IsDirectory: true } => Start.NavigateAsync(item.Path),
        _ => OpenPathAsync(item.Path),
    };

    /// <summary>Opens an archive from the file browser and goes straight to extracting it.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task ExtractDiskItemAsync(DiskItem? item)
    {
        if (item is not { IsDirectory: false })
        {
            return;
        }

        await OpenPathAsync(item.Path);
        if (_archive?.FilePath == item.Path && ExtractCommand.CanExecute(null))
        {
            await ExtractCommand.ExecuteAsync(null);
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task CompressSelectedAsync() => CompressAsync([.. Start.SelectedItems.Select(i => i.Path)]);
}