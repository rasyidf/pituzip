using System.Globalization;

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

using SevenZip.App.Services;
using SevenZip.Engine;

namespace SevenZip.App.Views;

/// <summary>Asks for the settings of a new archive. Closes with a <see cref="CompressRequest"/>, or null when cancelled.</summary>
public sealed partial class CompressDialog : Window
{
    // Same order as the items of FormatBox and StrengthBox.
    private static readonly string[] Formats = ["7z", "zip", "tar"];
    private static readonly CompressionStrength[] Strengths =
    [
        CompressionStrength.Store, CompressionStrength.Fastest, CompressionStrength.Fast,
        CompressionStrength.Normal, CompressionStrength.Maximum, CompressionStrength.Ultra,
    ];

    // Null is automatic.
    private static readonly int?[] DictionarySizes = [null, 1, 4, 16, 64, 256];
    private static readonly int?[] ThreadCounts = [null, .. new[] { 1, 2, 4, 8, 16, 32 }.Where(n => n <= Environment.ProcessorCount).Cast<int?>()];

    private readonly AppSettings? _settings;
    private IReadOnlyList<CompressionMethod> _methods = [];

    /// <summary>Creates an empty dialog for the previewer.</summary>
    public CompressDialog() : this(string.Empty, "items", null) { }

    /// <summary>Creates the dialog with a suggested path that has no extension. Choices are taken from the settings and stored there.</summary>
    public CompressDialog(string suggestedPath, string itemsText, AppSettings? settings)
    {
        InitializeComponent();
        _settings = settings;
        if (settings is not null)
        {
            FormatBox.SelectedIndex = Math.Max(0, Array.IndexOf(Formats, settings.Format));
            StrengthBox.SelectedIndex = Math.Max(0, Array.IndexOf(Strengths, settings.Strength));
            SkipSystemFilesBox.IsChecked = settings.SkipSystemFiles;
            TestBox.IsChecked = settings.TestAfterCreate;
        }

        DictionaryBox.ItemsSource = DictionarySizes.Select(s => s is null ? "Automatic" : $"{s} MB").ToList();
        DictionaryBox.SelectedIndex = 0;
        ThreadsBox.ItemsSource = ThreadCounts.Select(n => n?.ToString(CultureInfo.CurrentCulture) ?? "Automatic").ToList();
        ThreadsBox.SelectedIndex = 0;
        ShowMethods();
        Prompt.Text = $"Compress {itemsText} to:";
        PathBox.Text = $"{suggestedPath}.{Format}";
        FormatBox.SelectionChanged += (_, _) => OnFormatChanged();
        StrengthBox.SelectionChanged += (_, _) => Validate();
        MethodBox.SelectionChanged += (_, _) => Validate();
        PathBox.TextChanged += (_, _) => Validate();
        PasswordBox.TextChanged += (_, _) => Validate();
        RepeatBox.TextChanged += (_, _) => Validate();
        Validate();
    }

    private string Format => Formats[FormatBox.SelectedIndex];

    private string? Password => Format == "tar" || string.IsNullOrEmpty(PasswordBox.Text) ? null : PasswordBox.Text;

    private CompressionMethod Method => MethodBox.SelectedIndex > 0 ? _methods[MethodBox.SelectedIndex] : CompressionMethod.Automatic;

    private void ShowMethods()
    {
        _methods = CreateOptions.MethodsFor(Format);
        MethodBox.ItemsSource = _methods.Select(m => m switch
        {
            CompressionMethod.Automatic => "Automatic",
            CompressionMethod.Ppmd => "PPMd (for text)",
            CompressionMethod.Lzma or CompressionMethod.Lzma2 => m.ToString().ToUpperInvariant(),
            _ => m.ToString(),
        }).ToList();
        MethodBox.SelectedIndex = 0;
    }

    private void OnFormatChanged()
    {
        ShowMethods();
        // Swap only an extension this dialog put there, so "report.v2" keeps its ".v2".
        string path = PathBox.Text ?? string.Empty;
        string? old = Formats.FirstOrDefault(f => path.EndsWith("." + f, StringComparison.OrdinalIgnoreCase));
        PathBox.Text = $"{(old is null ? path : path[..^(old.Length + 1)])}.{Format}";
        Validate();
    }

    private void Validate()
    {
        StrengthBox.IsEnabled = Format != "tar";
        PasswordPanel.IsVisible = Format != "tar";
        bool compresses = Format != "tar" && Strengths[StrengthBox.SelectedIndex] != CompressionStrength.Store;
        MethodPanel.IsVisible = Format != "tar";
        MethodBox.IsEnabled = compresses;
        DictionaryBox.IsEnabled = compresses && CreateOptions.UsesDictionary(Format, Method);
        SolidBox.IsVisible = Format == "7z";
        EncryptNamesBox.IsVisible = Format == "7z";
        EncryptNamesBox.IsEnabled = Password is not null;

        string path = PathBox.Text ?? string.Empty;
        string? problem = !Path.IsPathFullyQualified(path) || Path.GetFileName(path).Length == 0 ? "Enter a full path with a file name."
            : Directory.Exists(path) ? "A folder with this name already exists."
            : Password is null ? (Format != "tar" && !string.IsNullOrEmpty(RepeatBox.Text) ? "The passwords do not match." : null)
            : CreateOptions.CheckPassword(Format, Password)
                ?? (Password == RepeatBox.Text ? null : "The passwords do not match.");
        Problem.Text = problem;
        Problem.IsVisible = problem is not null;
        CreateButton.IsEnabled = problem is null;
    }

    private async void OnBrowse(object? sender, RoutedEventArgs e)
    {
        IReadOnlyList<IStorageFolder> folders = await StorageProvider.OpenFolderPickerAsync(
            new FolderPickerOpenOptions { Title = "Save in", AllowMultiple = false });
        if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } folder)
        {
            PathBox.Text = Path.Combine(folder, Path.GetFileName(PathBox.Text ?? string.Empty));
        }
    }

    private void OnCreate(object? sender, RoutedEventArgs e)
    {
        CompressionStrength strength = Strengths[StrengthBox.SelectedIndex];
        bool skipSystemFiles = SkipSystemFilesBox.IsChecked == true;
        bool test = TestBox.IsChecked == true;
        if (_settings is not null)
        {
            _settings.Format = Format;
            _settings.Strength = strength;
            _settings.SkipSystemFiles = skipSystemFiles;
            _settings.TestAfterCreate = test;
        }

        Close(new CompressRequest(PathBox.Text!, Format, strength, Password,
            Format == "7z" && Password is not null && EncryptNamesBox.IsChecked == true)
        {
            Method = Method,
            DictionaryMegabytes = DictionarySizes[DictionaryBox.SelectedIndex],
            Solid = SolidBox.IsChecked == true,
            Threads = ThreadCounts[ThreadsBox.SelectedIndex],
            SkipSystemFiles = skipSystemFiles,
            TestAfterCreate = test,
        });
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(null);
}