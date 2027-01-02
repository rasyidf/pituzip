using CommunityToolkit.Mvvm.Input;

using PituZip.App.Models;
using PituZip.App.Services;

namespace PituZip.App.ViewModels;

// Actions of the start page and for files on disk.
public sealed partial class MainWindowViewModel
{
    private bool CanClose => IsIdle && HasArchive;

    /// <summary>Closes the archive and shows the folder it is in.</summary>
    [RelayCommand(CanExecute = nameof(CanClose))]
    private async Task CloseAsync()
    {
        string? file = OutermostPath;
        CloseArchive();
        Status = string.Empty;
        await (file is null ? Start.RefreshAsync() : Start.ShowFileAsync(file));
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task OpenRecentAsync(RecentArchive item)
    {
        if (File.Exists(item.Path))
        {
            await OpenPathAsync(item.Path);
        }
        else if (await _dialogs.ConfirmAsync(Tr.Get("dialogs.recentGone.title"),
            Tr.Get("dialogs.recentGone.message", item.Name, item.Folder), Tr.Get("common.actions.remove")))
        {
            Start.RemoveRecent(item);
        }
    }

    /// <summary>Shows a folder, checks the files of a checksum list, opens an archive, or shows any other file as the user chose.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task OpenDiskItemAsync(DiskItem? item) => item switch
    {
        null => Task.CompletedTask,
        { IsDirectory: true } => Start.NavigateAsync(item.Path),
        _ when ChecksumFile.HasUsualName(item.Path) => CheckAsync(item.Path),
        _ when StartPageViewModel.LooksLikeArchive(item) => OpenPathAsync(item.Path),
        _ when Settings.OpenFilesWith == FileAction.DefaultApp => _dialogs.OpenFileAsync(item.Path),
        _ => PreviewAsync(item),
    };

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task CompressSelectedAsync() => CompressAsync([.. Start.SelectedItems.Select(i => i.Path)]);

    /// <summary>Puts the folder that is shown in a new archive.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task CompressFolderAsync() => CompressAsync([Start.CurrentPath]);

    /// <summary>Opens the selected file with the app the system uses for it.</summary>
    [RelayCommand(CanExecute = nameof(CanOpenInDefaultApp))]
    private Task OpenInDefaultAppAsync() => IsArchiveShown ? OpenInDefaultAppAsync(SelectedItems[0]) : _dialogs.OpenFileAsync(Start.SelectedItems[0].Path);

    /// <summary>Tries to open the selected file as an archive, whatever its name says.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task OpenAsArchiveAsync() => Start.SelectedItems is [{ IsDirectory: false } item] ? OpenPathAsync(item.Path) : Task.CompletedTask;
}