using System.ComponentModel;
using System.Diagnostics;

using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;

using SevenZip.App.Plugins;
using SevenZip.App.Views;
using SevenZip.Engine;

namespace SevenZip.App.Services;

/// <summary>Shows dialogs on top of the main window.</summary>
public sealed class DialogService(Window owner, AppSettings settings, PluginHost plugins) : IDialogService
{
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
        new CompressDialog(suggestedPath, itemsText, settings, plugins.Extensions, singleFile).ShowDialog<CompressRequest?>(owner);

    /// <inheritdoc />
    public Task<string?> AskNameAsync(string currentName) => new RenameDialog(currentName).ShowDialog<string?>(owner);

    /// <inheritdoc />
    public Task<bool> ConfirmAsync(string title, string message, string action) =>
        new ConfirmDialog(title, message, action).ShowDialog<bool>(owner);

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
        new ExtractDialog(suggestedDestination, itemsText, settings, needsPassword).ShowDialog<ExtractRequest?>(owner);

    /// <inheritdoc />
    public Task<OverwriteAnswer?> AskOverwriteAsync(OverwriteQuestion question) =>
        new OverwriteDialog(question).ShowDialog<OverwriteAnswer?>(owner);

    /// <inheritdoc />
    public Task ShowSettingsAsync(SettingsPage page) => new SettingsDialog(settings, plugins, this, page).ShowDialog(owner);

    /// <inheritdoc />
    public Task<string?> AskPasswordAsync(string archiveName, bool previousWasWrong) =>
        new PasswordDialog(archiveName, previousWasWrong).ShowDialog<string?>(owner);

    /// <inheritdoc />
    public Task ShowMessageAsync(string title, string message, IReadOnlyList<string>? details = null) =>
        new MessageDialog(title, message, details ?? []).ShowDialog(owner);
}