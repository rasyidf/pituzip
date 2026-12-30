using CommunityToolkit.Mvvm.Input;

using SevenZip.App.Models;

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

    private Task ShowArchiveAnalysisAsync()
    {
        ArchiveNode root = CurrentFolder!.PathFromRoot()[0];
        IReadOnlyList<ArchiveNode> nodes = HasItemsSelected ? SelectedItems : [root];
        return _dialogs.ShowAnalysisAsync(SizeAnalysis.Of(nodes is [var node] ? node.Name : $"{nodes.Count} items in {root.Name}",
            _archive!, nodes, ItemDetails.HasOwnPackedSizes(_archive!)));
    }

    private async Task AnalyzeDiskAsync(IReadOnlyList<string> paths)
    {
        string name = paths is [var path] ? Path.GetFileName(path) is { Length: > 0 } last ? last : path : $"{paths.Count} items";
        string previousStatus = Status;
        SizeAnalysis? analysis = null;
        if (await RunAsync($"Analyzing {name}…", (progress, token) => analysis = SizeAnalysis.OfDisk(name, paths, progress, token), countsBytes: false) && !_disposed)
        {
            Status = previousStatus;
            await _dialogs.ShowAnalysisAsync(analysis!);
        }
    }
}