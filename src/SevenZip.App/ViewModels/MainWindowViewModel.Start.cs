using CommunityToolkit.Mvvm.Input;

using SevenZip.App.Models;
using SevenZip.App.Services;

namespace SevenZip.App.ViewModels;

// Actions of the start page and for files on disk.
public sealed partial class MainWindowViewModel
{
    private bool CanClose => IsIdle && HasArchive;

    /// <summary>Closes the archive and shows the folder it is in.</summary>
    [RelayCommand(CanExecute = nameof(CanClose))]
    private async Task CloseAsync()
    {
        string file = OutermostPath!;
        CloseArchive();
        Status = string.Empty;
        await Start.ShowFileAsync(file);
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

    /// <summary>Shows a folder, checks the files of a checksum list, or tries to open any other file as an archive.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task OpenDiskItemAsync(DiskItem? item) => item switch
    {
        null => Task.CompletedTask,
        { IsDirectory: true } => Start.NavigateAsync(item.Path),
        _ when ChecksumFile.HasUsualName(item.Path) => CheckAsync(item.Path),
        _ => OpenPathAsync(item.Path),
    };

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task CompressSelectedAsync() => CompressAsync([.. Start.SelectedItems.Select(i => i.Path)]);

    /// <summary>Puts the folder that is shown in a new archive.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task CompressFolderAsync() => CompressAsync([Start.CurrentPath]);

    /// <summary>Opens the selected file with the app the system uses for it.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task OpenInDefaultAppAsync() => Start.SelectedItems is [{ IsDirectory: false } item] ? _dialogs.OpenFileAsync(item.Path) : Task.CompletedTask;
}