using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;

using SevenZip.App.Models;

namespace SevenZip.App.Views;

/// <summary>
/// Shows a text, a picture, the files of an archive, or the bytes of any other file. Its result is true if the user wants to
/// open the file with its usual app.
/// </summary>
public sealed partial class PreviewDialog : Window
{
    private readonly FilePreview _preview;

    /// <summary>Creates an empty dialog for the previewer.</summary>
    public PreviewDialog() : this(new FilePreview(string.Empty, PreviewKind.Message, string.Empty)) { }

    /// <summary>Creates the dialog. It disposes the picture when it closes.</summary>
    public PreviewDialog(FilePreview preview)
    {
        InitializeComponent();
        _preview = preview;
        bool hasLines = preview.Kind is PreviewKind.Text or PreviewKind.Bytes;
        Title = preview.Name;
        InfoText.Text = preview.Kind == PreviewKind.Message ? null : preview.Info;
        MessageText.Text = preview.Kind == PreviewKind.Message ? preview.Info : null;
        LineList.ItemsSource = preview.Lines;
        LineList.IsVisible = hasLines;
        CopyButton.IsVisible = hasLines;
        Picture.Source = preview.Image;
        Picture.IsVisible = preview.Image is not null;
        FileGrid.ItemsSource = preview.Files;
        FileGrid.IsVisible = preview.Kind == PreviewKind.Archive;
        LineList.KeyDown += (_, e) =>
        {
            if (e.Key == Key.C && e.KeyModifiers == (OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control))
            {
                OnCopy(this, e);
                e.Handled = true;
            }
        };
    }

    /// <summary>The selected lines, or all of them, in the order of the file.</summary>
    internal string SelectedText => string.Join(Environment.NewLine, LineList.Selection.SelectedIndexes is { Count: > 0 } selected
        ? selected.Order().Select(i => _preview.Lines[i]) : _preview.Lines);

    /// <inheritdoc />
    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        Picture.Source = null;
        _preview.Image?.Dispose();
    }

    private async void OnCopy(object? sender, RoutedEventArgs e) => await (Clipboard?.SetTextAsync(SelectedText) ?? Task.CompletedTask);

    private void OnOpen(object? sender, RoutedEventArgs e) => Close(true);

    private void OnClose(object? sender, RoutedEventArgs e) => Close(false);
}