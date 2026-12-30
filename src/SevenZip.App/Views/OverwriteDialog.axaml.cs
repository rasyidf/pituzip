using System.Globalization;

using Avalonia.Controls;
using Avalonia.Interactivity;

using SevenZip.App.Services;
using SevenZip.Engine;
using SevenZip.Plugins;

namespace SevenZip.App.Views;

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
        FolderText.Text = existing.DirectoryName;
        ExistingText.Text = Describe(existing.Exists ? existing.Length : null, existing.LastWriteTimeUtc);
        NewText.Text = Describe(question.Entry.Size, question.Entry.ModifiedUtc);
    }

    private static string Describe(long? size, DateTime? modified) => string.Join(", ", new[]
    {
        size is null ? null : Tr.Get("details.values.bytes", FileSize.Format(size), size),
        modified?.ToLocalTime().ToString("G", CultureInfo.CurrentCulture),
    }.OfType<string>());

    private void Answer(OverwriteMode mode) => Close(new OverwriteAnswer(mode, ForAllBox.IsChecked == true));

    private void OnReplace(object? sender, RoutedEventArgs e) => Answer(OverwriteMode.Overwrite);

    private void OnSkip(object? sender, RoutedEventArgs e) => Answer(OverwriteMode.Skip);

    private void OnRename(object? sender, RoutedEventArgs e) => Answer(OverwriteMode.Rename);

    private void OnStop(object? sender, RoutedEventArgs e) => Close(null);
}