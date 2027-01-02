using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using PituZip.App.Models;

namespace PituZip.App.ViewModels;

// The switch between the start page and the explorer, and what the explorer does alike on disk and in an archive.
public sealed partial class MainWindowViewModel
{
    /// <summary>True for the explorer, false for the start page. An open archive stays open on the start page.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsArchiveShown), nameof(IsDiskShown), nameof(CanEdit), nameof(EditTip), nameof(DropActionText),
        nameof(ExtractHereLabel), nameof(TestHereLabel), nameof(IsStatusVisible), nameof(StatusText), nameof(StatusFacts), nameof(IsDamaged), nameof(IsProgramShown), nameof(RenameTip), nameof(DeleteTip), nameof(ConvertTip), nameof(RescueTip))]
    [NotifyCanExecuteChangedFor(nameof(GoUpCommand), nameof(ExtractHereCommand), nameof(TestHereCommand), nameof(ExtractCommand),
        nameof(TestCommand), nameof(TestProgramCommand), nameof(AddFilesCommand), nameof(AddFoldersCommand), nameof(RenameCommand), nameof(DeleteCommand),
        nameof(PreviewCommand), nameof(OpenInDefaultAppCommand), nameof(CopyCommand), nameof(PasteCommand), nameof(AnalyzeCommand), nameof(ShowPropertiesCommand),
        nameof(ConvertCommand), nameof(EditCommentCommand), nameof(RescueCommand), nameof(SearchInFilesCommand))]
    public partial bool IsExplorer { get; private set; }

    /// <summary>True while the explorer lists an archive.</summary>
    public bool IsArchiveShown => IsExplorer && HasArchive;

    /// <summary>True while the explorer lists a folder on disk.</summary>
    public bool IsDiskShown => IsExplorer && !HasArchive;

    /// <summary>The path above the list: folders on disk, then the open archive and the folders in it.</summary>
    public IReadOnlyList<AddressPart> Address => HasArchive && Link is { } link
        ? [new AddressPart(link.Address.Host, true, null, null), .. Breadcrumbs.Select(c => new AddressPart(c.Name, false, null, c.Node))]
        : HasArchive && OutermostPath is { } archive
        ? [.. Start.LinksTo(Path.GetDirectoryName(archive)!).Select(ToPart), .. Breadcrumbs.Select(c => new AddressPart(c.Name, false, null, c.Node))]
        : [.. Start.Breadcrumbs.Select(ToPart)];

    /// <summary>Tells on the start page which archive is still open.</summary>
    public string OpenArchiveText => Outermost is { } archive ? Tr.Get("pages.start.openArchive", NameOf(archive)) : string.Empty;

    /// <summary>Label of the extract button for what is shown.</summary>
    public string ExtractHereLabel => IsArchiveShown ? ExtractLabel : Start.ExtractLabel;

    /// <summary>Label of the test button for what is shown.</summary>
    public string TestHereLabel => IsArchiveShown ? Tr.Get("common.actions.test") : Start.TestLabel;

    private bool CanWorkHere => CanWorkOnArchive || (IsIdle && IsDiskShown && Start.HasOnlyFilesSelected);

    private bool CanGoUpHere => CanWorkOnArchive || (IsIdle && IsDiskShown && Start.UpCommand.CanExecute(null));

    private static AddressPart ToPart(FolderLink link) => new(link.Name, link.IsFirst, link.Path, null);

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void ShowStart() => SwitchTo(explorer: false);

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void ShowExplorer() => SwitchTo(explorer: true);

    private void SwitchTo(bool explorer)
    {
        IsExplorer = explorer;
        Settings.UsedExplorer = explorer;
    }

    /// <summary>Goes to the folder above. From the top of an archive, that is the folder on disk that the archive is in.</summary>
    [RelayCommand(CanExecute = nameof(CanGoUpHere))]
    private Task GoUpAsync()
    {
        if (!HasArchive)
        {
            return Start.UpCommand.ExecuteAsync(null);
        }

        if (!CanGoUp)
        {
            return CloseAsync();
        }

        Up();
        return Task.CompletedTask;
    }

    /// <summary>Goes to a part of the path. A folder on disk closes the archive.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task GoToAsync(AddressPart part)
    {
        if (part.Folder is not { } folder)
        {
            Navigate(part.Node);
            return;
        }

        if (HasArchive)
        {
            CloseArchive();
            Status = string.Empty;
        }

        await Start.NavigateAsync(folder);
    }

    /// <summary>Extracts from the open archive, or the archives selected on disk.</summary>
    [RelayCommand(CanExecute = nameof(CanWorkHere))]
    private Task ExtractHereAsync() => IsArchiveShown ? ExtractAsync() : ExtractSelectedAsync();

    /// <summary>Tests the open archive, or the archives selected on disk.</summary>
    [RelayCommand(CanExecute = nameof(CanWorkHere))]
    private Task TestHereAsync() => IsArchiveShown ? TestAsync() : TestSelectedAsync();

    private void OnStartChanged(string? property)
    {
        switch (property)
        {
            case nameof(StartPageViewModel.SelectedItems):
                OnPropertyChanged(nameof(ExtractHereLabel));
                OnPropertyChanged(nameof(TestHereLabel));
                OnPropertyChanged(nameof(ExtractToFolderLabel));
                OnPropertyChanged(nameof(CompressQuicklyLabel));
                ExtractHereCommand.NotifyCanExecuteChanged();
                TestHereCommand.NotifyCanExecuteChanged();
                ConvertCommand.NotifyCanExecuteChanged();
                PreviewCommand.NotifyCanExecuteChanged();
                OpenInDefaultAppCommand.NotifyCanExecuteChanged();
                CopyCommand.NotifyCanExecuteChanged();
                break;
            case nameof(StartPageViewModel.CurrentPath):
                OnPropertyChanged(nameof(Address));
                GoUpCommand.NotifyCanExecuteChanged();
                break;
            case nameof(StartPageViewModel.SelectedPlace) when Start.SelectedPlace is not null && HasArchive && IsIdle:
                // The user chose a place while an archive was listed. The page has gone there already, unless it was there before.
                CloseArchive();
                Status = string.Empty;
                _ = Start.RefreshAsync();
                break;
        }
    }
}