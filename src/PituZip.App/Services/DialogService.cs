using System.ComponentModel;
using System.Diagnostics;

using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;

using PituZip.App.Models;
using PituZip.App.Plugins;
using PituZip.App.Views;
using PituZip.Engine;

namespace PituZip.App.Services;

/// <summary>Shows dialogs on top of the main window.</summary>
public sealed class DialogService(Window owner, AppSettings settings, PluginHost plugins, PasswordBook? passwords = null) : IDialogService
{
    /// <summary>The main window. A dialog needs it on the screen, even if the user sent the app to the background.</summary>
    private Window Owner
    {
        get
        {
            ProgressPresenter.BringBack(owner);

            // A question that comes up while the preview reads the next file belongs on top of that.
            Window top = owner;
            while (top.OwnedWindows.LastOrDefault(w => w is { IsVisible: true } and not ProgressWindow) is { } dialog)
            {
                top = dialog;
            }

            return top;
        }
    }

    /// <inheritdoc />
    public async Task<string?> PickArchiveAsync()
    {
        IReadOnlyList<IStorageFile> files = await owner.StorageProvider.OpenFilePickerAsync(
            new FilePickerOpenOptions { Title = Tr.Get("dialogs.pickers.openArchive"), AllowMultiple = false });
        return files.Count == 0 ? null : files[0].TryGetLocalPath();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> PickFilesAsync() => LocalPaths(await owner.StorageProvider.OpenFilePickerAsync(
        new FilePickerOpenOptions { Title = Tr.Get("dialogs.pickers.files"), AllowMultiple = true }));

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> PickFoldersAsync() => LocalPaths(await Owner.StorageProvider.OpenFolderPickerAsync(
        new FolderPickerOpenOptions { Title = Tr.Get("dialogs.pickers.folders"), AllowMultiple = true }));

    /// <inheritdoc />
    public Task<CompressRequest?> AskCompressAsync(string suggestedPath, string itemsText, string? singleFile, CompressPreset? preset = null)
    {
        var dialog = new CompressDialog(suggestedPath, itemsText, settings, plugins.Extensions, singleFile);
        if (preset is not null)
        {
            dialog.Apply(preset);
        }

        return dialog.ShowDialog<CompressRequest?>(Owner);
    }

    /// <inheritdoc />
    public Task<CompressRequest?> AskConvertAsync(IReadOnlyList<string> archives, string suggestedPath) =>
        CompressDialog.ForConversion(archives, suggestedPath, settings, plugins.Extensions).ShowDialog<CompressRequest?>(Owner);

    /// <inheritdoc />
    public Task<string?> AskCommentAsync(string current) => new CommentDialog(current).ShowDialog<string?>(Owner);

    /// <inheritdoc />
    public Task<string?> MoveToTrashAsync(IReadOnlyList<string> paths) => Task.Run(() => Trash.Move(paths));

    /// <inheritdoc />
    public Task<string?> AskLinkAsync() => new LinkDialog().ShowDialog<string?>(Owner);

    /// <inheritdoc />
    public Task<string?> AskNameAsync(string currentName) => new RenameDialog(currentName).ShowDialog<string?>(Owner);

    /// <inheritdoc />
    public Task<bool> ConfirmAsync(string title, string message, string action, bool isDestructive = false) =>
        new ConfirmDialog(title, message, action, isDestructive).ShowDialog<bool>(Owner);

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
            await ShowMessageAsync(Tr.Get("errors.title"), Tr.Get("errors.open.noApp", Path.GetFileName(path)));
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
    public async Task OpenFileWithAsync(string path, SystemApp? app)
    {
        if (app is null && !SystemApps.HasSystemChooser)
        {
            IStorageFolder? start = OperatingSystem.IsMacOS() ? await owner.StorageProvider.TryGetFolderFromPathAsync("/Applications") : null;
            IReadOnlyList<IStorageItem> chosen = await Owner.StorageProvider.OpenFilePickerAsync(
                new FilePickerOpenOptions { Title = Tr.Get("dialogs.pickers.app"), AllowMultiple = false, SuggestedStartLocation = start });
            if (LocalPaths(chosen) is not [var program])
            {
                return;
            }

            program = Path.TrimEndingDirectorySeparator(program);
            app = new SystemApp(Path.GetFileNameWithoutExtension(program), program);
        }

        await RunAsync(SystemApps.Open(path, app));
    }

    /// <inheritdoc />
    public Task<PreviewAnswer?> ShowPreviewAsync(PreviewSession session) => new PreviewDialog(session).ShowDialog<PreviewAnswer?>(Owner);

    /// <inheritdoc />
    public Task ShowPropertiesAsync(ItemProperties properties) => new PropertiesDialog(properties).ShowDialog(Owner);

    /// <inheritdoc />
    public Task ShowChecksumsAsync(string title, ChecksumTable checksums) => new ChecksumDialog(title, checksums).ShowDialog(Owner);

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
            await ShowMessageAsync(Tr.Get("errors.title"), e.Message);
        }
    }

    private static IReadOnlyList<string> LocalPaths(IEnumerable<IStorageItem> items) =>
        [.. items.Select(i => i.TryGetLocalPath()).OfType<string>()];

    /// <inheritdoc />
    public Task<ExtractRequest?> AskExtractAsync(string suggestedDestination, string itemsText, bool needsPassword, bool fromLink = false) =>
        new ExtractDialog(suggestedDestination, itemsText, settings, needsPassword, fromLink).ShowDialog<ExtractRequest?>(Owner);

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

    /// <inheritdoc />
    public Task<bool> ShowDamageAsync(string title, string message, IReadOnlyList<string> details) =>
        new MessageDialog(title, message, details, Tr.Get("common.actions.rescue")).ShowDialog<bool>(Owner);
}