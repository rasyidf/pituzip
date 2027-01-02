using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;

using CommunityToolkit.Mvvm.ComponentModel;

using PituZip.App.Models;

namespace PituZip.App.Views;

/// <summary>A line of the table with checksums.</summary>
/// <param name="checksum">The checksum.</param>
public sealed partial class ChecksumRow(ChecksumValue checksum) : ObservableObject
{
    /// <summary>The checksum.</summary>
    public ChecksumValue Checksum { get; } = checksum;

    /// <summary>True if it is the one the user compares with.</summary>
    [ObservableProperty]
    public partial bool IsMatch { get; set; }
}

/// <summary>Shows the checksums of a file in a table, copies them, and compares them with a published one.</summary>
public sealed partial class ChecksumDialog : Window
{
    private readonly ChecksumTable _table;
    private readonly IReadOnlyList<ChecksumRow> _rows;

    /// <summary>Creates an empty dialog for the previewer.</summary>
    public ChecksumDialog() : this(string.Empty, new ChecksumTable(string.Empty, [])) { }

    /// <summary>Creates the dialog.</summary>
    /// <param name="title">Title of the window.</param>
    /// <param name="table">The checksums.</param>
    public ChecksumDialog(string title, ChecksumTable table)
    {
        InitializeComponent();
        _table = table;
        _rows = [.. table.Values.Select(v => new ChecksumRow(v))];
        Title = title;
        NameText.Text = table.FileName;
        FileIcon.FileName = table.FileName;
        FileIcon.Kind = DiskItem.HasArchiveExtension(table.FileName) ? FileKind.Archive : FileKinds.Of(table.FileName);
        RowList.ItemsSource = _rows;

        // With one line, its own button does the same.
        CopyAllButton.IsVisible = _rows.Count > 1;
    }

    private void OnCompare(object? sender, TextChangedEventArgs e)
    {
        string text = CompareBox.Text ?? string.Empty;
        ChecksumValue? match = _table.Find(text);
        foreach (ChecksumRow row in _rows)
        {
            row.IsMatch = row.Checksum == match;
        }

        ResultText.Classes.Set("error", match is null && !string.IsNullOrWhiteSpace(text));
        ResultText.Text = string.IsNullOrWhiteSpace(text) ? " "
            : match is null ? Tr.Get("dialogs.checksum.results.noneSame") : Tr.Get("dialogs.checksum.results.same", match.Name);
    }

    private async void OnCopy(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: ChecksumRow row })
        {
            await CopyAsync(row.Checksum.Value);
        }
    }

    private async void OnCopyAll(object? sender, RoutedEventArgs e) => await CopyAsync(_table.Text);

    private Task CopyAsync(string text) => Clipboard?.SetTextAsync(text) ?? Task.CompletedTask;

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}