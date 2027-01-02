using System.Globalization;

using Avalonia.Controls;
using Avalonia.Interactivity;

using PituZip.App.Models;
using PituZip.App.Services;
using PituZip.Engine;
using PituZip.Plugins;

namespace PituZip.App.Views;

/// <summary>Asks what to do with a file that already exists. Closes with an <see cref="OverwriteAnswer"/>, or null to stop.</summary>
public sealed partial class OverwriteDialog : Window
{
    /// <summary>Creates an empty dialog for the previewer.</summary>
    public OverwriteDialog() => InitializeComponent();

    /// <summary>Creates the dialog for a file.</summary>
    public OverwriteDialog(OverwriteQuestion question) : this()
    {
        var existing = new FileInfo(question.Path);
        NameText.Text = existing.Name;
        ToolTip.SetTip(NameText, existing.Name);
        FolderText.Text = Tr.Get("dialogs.overwrite.folder", existing.DirectoryName);
        FileIcon.FileName = existing.Name;
        FileIcon.Kind = DiskItem.HasArchiveExtension(existing.Name) ? FileKind.Archive : FileKinds.Of(existing.Name);
        ExistingSize.Text = Size(existing.Exists ? existing.Length : null);
        ExistingTime.Text = Time(existing.LastWriteTimeUtc);
        NewSize.Text = Size(question.Entry.Size);
        NewTime.Text = Time(question.Entry.ModifiedUtc);
    }

    private static string Size(long? size) => size is null ? "–" : Tr.Get("details.values.bytes", FileSize.Format(size), size);

    private static string Time(DateTime? utc) => utc?.ToLocalTime().ToString("G", CultureInfo.CurrentCulture) ?? "–";

    private void Answer(OverwriteMode mode) => Close(new OverwriteAnswer(mode, ForAllBox.IsChecked == true));

    private void OnReplace(object? sender, RoutedEventArgs e) => Answer(OverwriteMode.Overwrite);

    private void OnSkip(object? sender, RoutedEventArgs e) => Answer(OverwriteMode.Skip);

    private void OnRename(object? sender, RoutedEventArgs e) => Answer(OverwriteMode.Rename);

    private void OnStop(object? sender, RoutedEventArgs e) => Close(null);
}