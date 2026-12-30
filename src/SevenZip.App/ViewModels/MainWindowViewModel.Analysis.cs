using CommunityToolkit.Mvvm.Input;

using SevenZip.App.Models;
using SevenZip.Engine;

namespace SevenZip.App.ViewModels;

// Showing what takes the space, and how well it compresses.
public sealed partial class MainWindowViewModel
{
    /// <summary>True if there is a folder or archive to analyze.</summary>
    public bool CanAnalyze => IsIdle && IsExplorer;

    /// <summary>
    /// Analyzes the selection, or everything shown if there is none. A single archive on disk is opened for that, other files
    /// and folders are read.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanAnalyze))]
    private async Task AnalyzeAsync()
    {
        if (IsArchiveShown)
        {
            await ShowArchiveAnalysisAsync();
        }
        else if (Start.HasOnlyArchivesSelected && SelectedArchives() is [var archive])
        {
            await OpenPathAsync(archive);
            if (OutermostPath == archive && IsArchiveShown)
            {
                await ShowArchiveAnalysisAsync();
            }
        }
        else
        {
            await AnalyzeDiskAsync(Start.HasSelection ? [.. Start.SelectedItems.Select(i => i.Path)] : [Start.CurrentPath]);
        }
    }

    /// <summary>Shows everything about the selection, or about the folder or archive if there is none.</summary>
    [RelayCommand(CanExecute = nameof(CanAnalyze))]
    private async Task ShowPropertiesAsync()
    {
        if (IsArchiveShown)
        {
            await _dialogs.ShowPropertiesAsync(HasItemsSelected ? ItemProperties.OfItems(Details)
                : ItemProperties.OfArchive(_archive!, CurrentFolder!.PathFromRoot()[0], Details));
            return;
        }

        IReadOnlyList<DiskItem> selected = Start.SelectedItems;
        ItemDetails details = ItemDetails.Of(Start.CurrentPath, Start.Items, selected);
        if (selected is [{ IsArchive: true, IsDirectory: false } archive] && await ReadPropertiesAsync(archive.Path) is { } properties)
        {
            await _dialogs.ShowPropertiesAsync(properties);
            return;
        }

        string? path = selected.Count switch { 0 => Start.CurrentPath, 1 => selected[0].Path, _ => null };
        (int, long)? content = null;
        if (selected is not [{ IsDirectory: false }])
        {
            string[] paths = path is null ? [.. selected.Select(i => i.Path)] : [path];
            string previousStatus = Status;
            if (!await RunAsync(Tr.Get("status.busy.reading", details.Name), (progress, token) =>
                content = SizeAnalysis.OfDisk(details.Name, paths, progress, token) is var all ? (all.Files, all.Size) : null, countsBytes: false) || _disposed)
            {
                return;
            }

            Status = previousStatus;
        }

        await _dialogs.ShowPropertiesAsync(ItemProperties.OfDisk(details, path, content));
    }

    /// <summary>Reads an archive on disk for its properties. Returns null if it needs a password or cannot be read.</summary>
    private async Task<ItemProperties?> ReadPropertiesAsync(string path)
    {
        ItemProperties? properties = null;
        string previousStatus = Status;
        await RunAsync(Tr.Get("status.busy.reading", Path.GetFileName(path)), (_, token) =>
        {
            try
            {
                using SevenZipArchive archive = _library.Value.Open(path, null, token);
                ArchiveNode root = ArchiveNode.Build(Path.GetFileName(path), archive.Entries);
                properties = ItemProperties.OfArchive(archive, root, ItemDetails.Of(archive, root, []));
            }
            catch (SevenZipException)
            {
                // The facts about the file are shown instead.
            }
        });
        Status = previousStatus;
        return _disposed ? null : properties;
    }

    private Task ShowArchiveAnalysisAsync()
    {
        ArchiveNode root = CurrentFolder!.PathFromRoot()[0];
        IReadOnlyList<ArchiveNode> nodes = HasItemsSelected ? SelectedItems : [root];
        return _dialogs.ShowAnalysisAsync(SizeAnalysis.Of(nodes is [var node] ? node.Name : Tr.Get("common.phrases.countIn", CountItems(nodes.Count), root.Name),
            _archive!, nodes, ItemDetails.HasOwnPackedSizes(_archive!)));
    }

    private async Task AnalyzeDiskAsync(IReadOnlyList<string> paths)
    {
        string name = paths is [var path] ? Path.GetFileName(path) is { Length: > 0 } last ? last : path : CountItems(paths.Count);
        string previousStatus = Status;
        SizeAnalysis? analysis = null;
        if (await RunAsync(Tr.Get("status.busy.analyzing", name), (progress, token) => analysis = SizeAnalysis.OfDisk(name, paths, progress, token), countsBytes: false) && !_disposed)
        {
            Status = previousStatus;
            await _dialogs.ShowAnalysisAsync(analysis!);
        }
    }
}