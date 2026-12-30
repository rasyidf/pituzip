using System.ComponentModel;
using System.Diagnostics;

using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;

using SevenZip.App.Models;
using SevenZip.App.Plugins;
using SevenZip.App.Views;
using SevenZip.Engine;

namespace SevenZip.App.Services;

/// <summary>Shows dialogs on top of the main window.</summary>
public sealed class DialogService(Window owner, AppSettings settings, PluginHost plugins, PasswordBook? passwords = null) : IDialogService
{
    /// <summary>The main window. A dialog needs it on the screen, even if the user sent the app to the background.</summary>
    private Window Owner
    {
        get
        {
            ProgressPresenter.BringBack(owner);
            return owner;
        }
    }

    /// <inheritdoc />
    public async Task<string?> PickArchiveAsync()
    {
        IReadOnlyList<IStorageFile> files = await owner.StorageProvider.OpenFilePickerAsync(
            new FilePickerOpenOptions { Title = "Open archive", AllowMultiple = false });
        return files.Count == 0 ? null : files[0].TryGetLocalPath();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> PickFilesAsync() => LocalPaths(await owner.StorageProvider.OpenFilePickerAsync(
        new FilePickerOpenOptions { Title = "Choose files", AllowMultiple = true }));

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> PickFoldersAsync() => LocalPaths(await owner.StorageProvider.OpenFolderPickerAsync(
        new FolderPickerOpenOptions { Title = "Choose folders", AllowMultiple = true }));

    /// <inheritdoc />
    public Task<CompressRequest?> AskCompressAsync(string suggestedPath, string itemsText, string? singleFile) =>
        new CompressDialog(suggestedPath, itemsText, settings, plugins.Extensions, singleFile).ShowDialog<CompressRequest?>(Owner);

    /// <inheritdoc />
    public Task<string?> AskNameAsync(string currentName) => new RenameDialog(currentName).ShowDialog<string?>(Owner);

    /// <inheritdoc />
    public Task<bool> ConfirmAsync(string title, string message, string action) =>
        new ConfirmDialog(title, message, action).ShowDialog<bool>(Owner);

    /// <inheritdoc />
    public Task RevealAsync(string path)
    {
        // Avalonia can only open folders, not select a file in one.
        if (OperatingSystem.IsMacOS())
        {
            return RunAsync(new ProcessStartInfo("/usr/bin/open", ["-R", path]));
        }

        return OperatingSystem.IsWindows()
            ? RunAsync(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"")) // Explorer wants only the path in quotes.
            : OpenFolderAsync(Directory.Exists(path) ? path : Path.GetDirectoryName(path)!);
    }

    /// <inheritdoc />
    public Task OpenFolderAsync(string path) => owner.Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(path));

    /// <inheritdoc />
    public async Task OpenFileAsync(string path)
    {
        if (!await owner.Launcher.LaunchFileInfoAsync(new FileInfo(path)))
        {
            await ShowMessageAsync("Something went wrong", $"No app on this computer opens {Path.GetFileName(path)}.");
        }
    }

    /// <inheritdoc />
    public Task CopyTextAsync(string text) => owner.Clipboard?.SetTextAsync(text) ?? Task.CompletedTask;

    /// <inheritdoc />
    public async Task CopyFilesAsync(IReadOnlyList<string> paths)
    {
        if (owner.Clipboard is { } clipboard)
        {
            await clipboard.SetFilesAsync(await owner.StorageProvider.FindItemsAsync(paths));
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> GetCopiedFilesAsync() =>
        owner.Clipboard is { } clipboard && await clipboard.TryGetFilesAsync() is { } items ? LocalPaths(items) : [];

    /// <inheritdoc />
    public Task<bool> ShowPreviewAsync(FilePreview preview) => new PreviewDialog(preview).ShowDialog<bool>(Owner);

    /// <inheritdoc />
    public Task ShowAnalysisAsync(SizeAnalysis analysis) => new AnalysisDialog(analysis).ShowDialog(Owner);

    private async Task RunAsync(ProcessStartInfo start)
    {
        try
        {
            using Process? process = Process.Start(start);
        }
        catch (Win32Exception e)
        {
            await ShowMessageAsync("Something went wrong", e.Message);
        }
    }

    private static IReadOnlyList<string> LocalPaths(IEnumerable<IStorageItem> items) =>
        [.. items.Select(i => i.TryGetLocalPath()).OfType<string>()];

    /// <inheritdoc />
    public Task<ExtractRequest?> AskExtractAsync(string suggestedDestination, string itemsText, bool needsPassword) =>
        new ExtractDialog(suggestedDestination, itemsText, settings, needsPassword).ShowDialog<ExtractRequest?>(Owner);

    /// <inheritdoc />
    public Task<OverwriteAnswer?> AskOverwriteAsync(OverwriteQuestion question) =>
        new OverwriteDialog(question).ShowDialog<OverwriteAnswer?>(Owner);

    /// <inheritdoc />
    public Task ShowSettingsAsync(SettingsPage page) => new SettingsDialog(settings, plugins, this, page, passwords).ShowDialog(Owner);

    /// <inheritdoc />
    public Task<PasswordAnswer?> AskPasswordAsync(string archiveName, bool previousWasWrong, bool canRemember) =>
        new PasswordDialog(archiveName, previousWasWrong, canRemember).ShowDialog<PasswordAnswer?>(Owner);

    /// <inheritdoc />
    public Task ShowMessageAsync(string title, string message, IReadOnlyList<string>? details = null) =>
        new MessageDialog(title, message, details ?? []).ShowDialog(Owner);
}