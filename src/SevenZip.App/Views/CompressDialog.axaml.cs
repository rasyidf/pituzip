using System.Globalization;

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

using SevenZip.App.Plugins;
using SevenZip.App.Services;
using SevenZip.Engine;
using SevenZip.Plugins;

namespace SevenZip.App.Views;

/// <summary>Asks for the settings of a new archive. Closes with a <see cref="CompressRequest"/>, or null when cancelled.</summary>
/// <remarks>Only what is visible counts: a setting that the level or the format hides has its default value in the result. The two
/// that are also in the settings, leaving out system files and testing, are used from there.</remarks>
public sealed partial class CompressDialog : Window
{
    // Same order as the items of StrengthBox.
    private static readonly CompressionStrength[] Strengths =
    [
        CompressionStrength.Store, CompressionStrength.Fastest, CompressionStrength.Fast,
        CompressionStrength.Normal, CompressionStrength.Maximum, CompressionStrength.Ultra,
    ];

    // Null is automatic.
    private static readonly int?[] DictionarySizes = [null, 1, 2, 4, 8, 16, 32, 64, 128, 256, 512, 1024];
    private static readonly int?[] BlockSizes = [null, 1, 4, 16, 64, 256, 1 << 10, 4 << 10, 16 << 10, 64 << 10];
    private static readonly int?[] ThreadCounts =
        [null, .. new[] { 1, 2, 4, 6, 8, 12, 16, 24, 32, 64 }.Where(n => n < Environment.ProcessorCount).Append(Environment.ProcessorCount).Cast<int?>()];

    private readonly AppSettings? _settings;
    private readonly IReadOnlyList<IOutputFormat> _allFormats;
    private readonly IReadOnlyList<IArchiveEncryption> _outerEncryptions;
    private readonly string _suggestedPath;
    private readonly string? _singleFile;
    private IReadOnlyList<IOutputFormat> _formats = [];
    private IReadOnlyList<CompressionMethod> _methods = [];
    private int?[] _wordSizes = [null];
    private List<EncryptionChoice> _encryptions = [];
    private EncryptionChoice? _pickedEncryption;
    private IOutputFormat _format;
    private bool _isUpdating;

    /// <summary>Creates an empty dialog for the previewer.</summary>
    public CompressDialog() : this(string.Empty, "items", null) { }

    /// <summary>Creates the dialog. Choices are taken from the settings and stored there.</summary>
    /// <param name="suggestedPath">Suggested path, without an extension.</param>
    /// <param name="itemsText">What will be compressed.</param>
    /// <param name="settings">The remembered choices.</param>
    /// <param name="extensions">Has the formats and encryptions; null for the built-in ones.</param>
    /// <param name="singleFile">Path of the file if there is just one. Formats that hold one file are then offered too.</param>
    public CompressDialog(string suggestedPath, string itemsText, AppSettings? settings, ExtensionRegistry? extensions = null,
        string? singleFile = null)
    {
        InitializeComponent();
        _settings = settings;
        _suggestedPath = suggestedPath;
        _singleFile = singleFile;
        extensions ??= ExtensionRegistry.CreateBuiltIn();
        _allFormats = [.. extensions.Formats.Where(f => singleFile is not null || !f.HoldsOneFile)];
        _outerEncryptions = extensions.Encryptions;
        _format = _allFormats.FirstOrDefault(f => f.Id == settings?.Format) ?? _allFormats[0];
        if (settings is not null)
        {
            LevelBox.Level = settings.Level;
            StrengthBox.SelectedIndex = Math.Max(0, Array.IndexOf(Strengths, settings.Strength));
            SkipSystemFilesBox.IsChecked = settings.SkipSystemFiles;
            TestBox.IsChecked = settings.TestAfterCreate;
        }

        Fill(DictionaryBox, DictionarySizes, Megabytes);
        Fill(BlockBox, BlockSizes, Megabytes);
        Fill(ThreadsBox, ThreadCounts, n => n.ToString(CultureInfo.CurrentCulture));
        VolumePresets.Flyout = CreateVolumeSizes();
        ShowPresets();
        ShowFormats();
        ShowMethods();
        ShowEncryptions();
        Prompt.Text = $"Compress {itemsText} to:";
        PathBox.Text = $"{BasePath(_format)}.{_format.Extension}";

        LevelBox.LevelChanged += (_, _) => OnLevelChanged();
        FormatBox.SelectionChanged += (_, _) => OnFormatChanged();
        MethodBox.SelectionChanged += (_, _) => Update(ShowWordSizes);
        foreach (ComboBox box in new[] { StrengthBox, DictionaryBox, WordBox, BlockBox, ThreadsBox })
        {
            box.SelectionChanged += (_, _) => Update(null);
        }

        foreach (TextBox box in new[] { PathBox, PasswordBox, RepeatBox, VolumeBox, ParametersBox })
        {
            box.TextChanged += (_, _) => Update(null);
        }

        EncryptionBox.SelectionChanged += (_, _) => Update(() => _pickedEncryption = SelectedEncryption);
        SolidBox.IsCheckedChanged += (_, _) => Update(null);
        Validate();
    }

    private ControlLevel Level => LevelBox.Level;

    private CompressionStrength Strength => Strengths[StrengthBox.SelectedIndex];

    private string? Password => !PasswordPanel.IsVisible || string.IsNullOrEmpty(PasswordBox.Text) ? null : PasswordBox.Text;

    private CompressionMethod Method => MethodBox.SelectedIndex > 0 ? _methods[MethodBox.SelectedIndex] : CompressionMethod.Automatic;

    private EncryptionChoice? SelectedEncryption =>
        EncryptionBox.SelectedIndex >= 0 ? _encryptions[EncryptionBox.SelectedIndex] : null;

    // A hidden field means the first choice, which is never an outer one while the field can be hidden.
    private IArchiveEncryption? OuterEncryption => EncryptionField.IsVisible ? SelectedEncryption?.Outer : null;

    private static string Megabytes(int size) => size < 1024 ? $"{size} MB" : $"{size / 1024} GB";

    private static void Fill(ComboBox box, int?[] values, Func<int, string> format)
    {
        box.ItemsSource = values.Select(v => v is { } value ? format(value) : "Automatic").ToList();
        box.SelectedIndex = 0;
    }

    private MenuFlyout CreateVolumeSizes()
    {
        var menu = new MenuFlyout();
        foreach (string size in VolumeSize.Presets.Prepend("Not split"))
        {
            var item = new MenuItem { Header = size == "4095 MB" ? "4095 MB (FAT32 limit)" : size };
            item.Click += (_, _) => VolumeBox.Text = size == "Not split" ? string.Empty : size;
            menu.Items.Add(item);
        }

        return menu;
    }

    /// <summary>Runs an update of the controls once, without reacting to the changes it makes itself.</summary>
    private void Update(Action? change)
    {
        if (_isUpdating)
        {
            return;
        }

        _isUpdating = true;
        try
        {
            change?.Invoke();
            Validate();
        }
        finally
        {
            _isUpdating = false;
        }
    }

    /// <summary>Lists the formats of this level. The chosen one stays, also if it belongs to a higher level.</summary>
    private void ShowFormats()
    {
        _formats = [.. _allFormats.Where(f => f.Level <= Level || f == _format)];
        FormatBox.ItemsSource = _formats.Select(f => f.Name).ToList();
        FormatBox.SelectedIndex = _formats.ToList().IndexOf(_format);
    }

    private void ShowMethods()
    {
        _methods = _format.Methods;
        MethodBox.ItemsSource = _methods.Select(m => m switch
        {
            CompressionMethod.Automatic => "Automatic",
            CompressionMethod.Ppmd => "PPMd (for text)",
            CompressionMethod.Lzma or CompressionMethod.Lzma2 => m.ToString().ToUpperInvariant(),
            _ => m.ToString(),
        }).ToList();
        MethodBox.SelectedIndex = _methods.Count > 0 ? 0 : -1;
        ShowWordSizes();
    }

    private void ShowWordSizes()
    {
        _wordSizes = [null, .. _format.WordSizes(Method).Cast<int?>()];
        WordLabel.Text = Method == CompressionMethod.Ppmd ? "Model order" : "Word size";
        Fill(WordBox, _wordSizes, n => n.ToString(CultureInfo.CurrentCulture));
    }

    /// <summary>Lists the format's own encryption, then those for the whole file. What the user picked stays if it can.</summary>
    private void ShowEncryptions()
    {
        _encryptions =
        [
            .. _format.Encryptions.Select(e => new EncryptionChoice(e.Name, e, null)),
            .. _outerEncryptions.Select(e => new EncryptionChoice($"{e.Name} (for the whole file)", null, e)),
        ];
        EncryptionBox.ItemsSource = _encryptions.Select(e => e.Label).ToList();
        int picked = _pickedEncryption is null ? -1 : _encryptions.IndexOf(_pickedEncryption);
        EncryptionBox.SelectedIndex = _encryptions.Count > 0 ? Math.Max(0, picked) : -1;
    }

    private void OnLevelChanged()
    {
        if (_settings is not null)
        {
            _settings.Level = Level;
        }

        Update(ShowFormats);
    }

    private void OnFormatChanged() => Update(() => SetFormat(_formats[FormatBox.SelectedIndex]));

    private void SetFormat(IOutputFormat format)
    {
        IOutputFormat old = _format;
        _format = format;
        ShowMethods();
        ShowEncryptions();

        // Swap only an extension this dialog put there, so "report.v2" keeps its ".v2".
        string path = PathBox.Text ?? string.Empty;
        string stem = path.EndsWith("." + old.Extension, StringComparison.OrdinalIgnoreCase) ? path[..^(old.Extension.Length + 1)] : path;
        PathBox.Text = $"{(stem == BasePath(old) ? BasePath(_format) : stem)}.{_format.Extension}";
    }

    private void ShowPresets()
    {
        IReadOnlyList<CompressPreset> presets = _settings?.Presets ?? [];
        var menu = new MenuFlyout();
        var remove = new MenuItem { Header = "Remove" };
        foreach (CompressPreset preset in presets)
        {
            // An underscore would mark the next letter as a shortcut key.
            string header = preset.Name.Replace("_", "__");
            var use = new MenuItem { Header = header, IsEnabled = _allFormats.Any(f => f.Id == preset.Format) };
            use.Click += (_, _) => Apply(preset);
            menu.Items.Add(use);
            var delete = new MenuItem { Header = header };
            delete.Click += (_, _) => StorePresets(presets.Where(p => p != preset));
            remove.Items.Add(delete);
        }

        if (presets.Count > 0)
        {
            menu.Items.Add(new Separator());
        }

        var save = new MenuItem { Header = "Save these choices…" };
        save.Click += OnSavePreset;
        menu.Items.Add(save);
        if (presets.Count > 0)
        {
            menu.Items.Add(remove);
        }

        PresetButton.Flyout = menu;
    }

    private async void OnSavePreset(object? sender, RoutedEventArgs e)
    {
        string? name = (await new RenameDialog(string.Empty, "Save preset", "Save").ShowDialog<string?>(this))?.Trim();
        if (name is null)
        {
            return;
        }

        bool IsSame(CompressPreset preset) => preset.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase);
        if (_settings?.Presets.Any(IsSame) != true
            || await new ConfirmDialog("Save preset", $"There is a preset called {name} already. Replace it?", "Replace").ShowDialog<bool>(this))
        {
            StorePresets([.. (_settings?.Presets ?? []).Where(p => !IsSame(p)), CreatePreset(name)]);
        }
    }

    private void StorePresets(IEnumerable<CompressPreset> presets)
    {
        if (_settings is not null)
        {
            _settings.Presets = [.. presets.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];
            ShowPresets();
        }
    }

    /// <summary>Takes the choices that are visible, also those for a password that is not entered yet.</summary>
    internal CompressPreset CreatePreset(string name)
    {
        CompressRequest request = CreateRequest();
        return new CompressPreset(name, _format.Id)
        {
            Level = Level,
            Strength = request.Strength,
            Method = request.Method,
            DictionaryMegabytes = request.DictionaryMegabytes,
            WordSize = request.WordSize,
            Solid = request.Solid,
            SolidBlockMegabytes = request.SolidBlockMegabytes,
            SortByType = request.SortByType,
            Threads = request.Threads,
            Volumes = request.VolumeBytes is null ? string.Empty : VolumeBox.Text ?? string.Empty,
            Encryption = request.Encryption,
            OuterEncryption = OuterEncryption?.Id,
            EncryptNames = EncryptNamesBox.IsVisible && EncryptNamesBox.IsChecked == true,
            Parameters = request.Parameters,
            SkipSystemFiles = request.SkipSystemFiles,
            TestAfterCreate = request.TestAfterCreate,
        };
    }

    /// <summary>Sets the controls. What this computer or version does not offer becomes automatic.</summary>
    internal void Apply(CompressPreset preset)
    {
        if (_allFormats.FirstOrDefault(f => f.Id == preset.Format) is not { } format)
        {
            return;
        }

        // Before the rest: changing it stores it and updates the controls.
        LevelBox.Level = preset.Level > Level ? preset.Level : Level;
        Update(() =>
        {
            SetFormat(format);
            ShowFormats();
            StrengthBox.SelectedIndex = Array.IndexOf(Strengths, preset.Strength);
            MethodBox.SelectedIndex = _methods.Count > 0 ? Math.Max(0, _methods.ToList().IndexOf(preset.Method)) : -1;
            ShowWordSizes();
            Choose(DictionaryBox, DictionarySizes, preset.DictionaryMegabytes);
            Choose(WordBox, _wordSizes, preset.WordSize);
            Choose(BlockBox, BlockSizes, preset.SolidBlockMegabytes);
            Choose(ThreadsBox, ThreadCounts, preset.Threads);
            SolidBox.IsChecked = preset.Solid;
            SortBox.IsChecked = preset.SortByType;
            VolumeBox.Text = preset.Volumes;
            ParametersBox.Text = preset.Parameters;
            EncryptNamesBox.IsChecked = preset.EncryptNames;
            SkipSystemFilesBox.IsChecked = preset.SkipSystemFiles;
            TestBox.IsChecked = preset.TestAfterCreate;
            _pickedEncryption = _encryptions.FirstOrDefault(e => preset.OuterEncryption is { } outer ? e.Outer?.Id == outer
                : preset.Encryption is { } own && e.Own?.Id == own);
            ShowEncryptions();
        });

        static void Choose(ComboBox box, int?[] values, int? value) => box.SelectedIndex = Math.Max(0, Array.IndexOf(values, value));
    }

    /// <summary>Formats that hold one file add their extension to its full name, as others would lose track of it: notes.txt.gz.</summary>
    private string BasePath(IOutputFormat format) => format.HoldsOneFile && _singleFile is not null ? _singleFile : _suggestedPath;

    private void Validate()
    {
        bool Has(FormatOptions option) => _format.Options.HasFlag(option);
        bool advanced = Level >= ControlLevel.Advanced;
        bool professional = Level == ControlLevel.Professional;
        LevelSwitch.Resize(this, Level);
        Fields.Columns = PasswordFields.Columns = OptionFields.Columns = LevelSwitch.Columns(Level);
        FormatHeader.IsVisible = advanced;
        PasswordHeader.IsVisible = advanced;
        OptionsPanel.IsVisible = advanced;
        bool compresses = _format.Compresses && Strength != CompressionStrength.Store;

        StrengthBox.IsEnabled = _format.Compresses;
        MethodField.IsVisible = advanced && _methods.Count > 1;
        MethodBox.IsEnabled = compresses;
        DictionaryField.IsVisible = advanced && _methods.Prepend(CompressionMethod.Automatic).Any(_format.UsesDictionary);
        DictionaryBox.IsEnabled = compresses && _format.UsesDictionary(Method);
        WordField.IsVisible = professional && _methods.Prepend(CompressionMethod.Automatic).Any(m => _format.WordSizes(m).Count > 0);
        WordBox.IsEnabled = compresses && _wordSizes.Length > 1;
        // Those who see few controls have few choices to save, but may want to use what they saved before.
        PresetButton.IsVisible = _settings is not null && (advanced || _settings.Presets.Count > 0);
        SolidBox.IsVisible = advanced && Has(FormatOptions.Solid);
        SortBox.IsVisible = SolidBox.IsVisible;
        SortBox.IsEnabled = SolidBox.IsChecked == true;
        BlockField.IsVisible = professional && Has(FormatOptions.Solid);
        BlockBox.IsEnabled = SolidBox.IsChecked == true;
        ThreadsField.IsVisible = advanced && Has(FormatOptions.Threads);
        VolumeField.IsVisible = advanced && Has(FormatOptions.Volumes);
        ParametersField.IsVisible = professional && Has(FormatOptions.Parameters);
        bool ownEncryption = _format.Encryptions.Count > 0;
        PasswordPanel.IsVisible = ownEncryption || (advanced && _outerEncryptions.Count > 0);
        // Without its own encryption, the user has to see what the password will do.
        EncryptionField.IsVisible = PasswordPanel.IsVisible && (!ownEncryption || (professional && _encryptions.Count > 1));
        // An outer encryption hides the names anyway.
        EncryptNamesBox.IsVisible = Has(FormatOptions.EncryptNames) && OuterEncryption is null;
        EncryptNamesBox.IsEnabled = Password is not null;
        EncryptionBox.IsEnabled = Password is not null;
        TestBox.IsVisible = _format.CanOpen;

        CompressRequest request = CreateRequest();
        MemoryEstimate? memory = professional ? _format.EstimateMemory(request) : null;
        MemoryText.IsVisible = memory is not null;
        MemoryText.Text = memory is null ? null
            : $"Needs about {FileSize.Format(memory.Compress)} of memory to create, and {FileSize.Format(memory.Extract)} to extract.";

        NameNote.IsVisible = request.OuterEncryption is not null;
        NameNote.Text = NameNote.IsVisible ? $"The file will be named {Path.GetFileName(FinalPath(request))}." : null;

        string? problem = FindProblem(request);
        Problem.Text = problem;
        Problem.IsVisible = problem is not null;
        CreateButton.IsEnabled = problem is null;
    }

    private string? FindProblem(CompressRequest request)
    {
        if (!Path.IsPathFullyQualified(request.Path) || Path.GetFileName(request.Path).Length == 0)
        {
            return "Enter a full path with a file name.";
        }

        string final = FinalPath(request);
        if (Directory.Exists(final))
        {
            return "A folder with this name already exists.";
        }

        if (_singleFile is not null && string.Equals(final, _singleFile, StringComparison.OrdinalIgnoreCase))
        {
            return "This is the file to compress. Enter another name.";
        }

        if (VolumeField.IsVisible && !VolumeSize.TryParse(VolumeBox.Text, out _))
        {
            return "Enter the size of the parts with a unit, such as 100 MB. The smallest is 64 KB.";
        }

        if (request.OuterEncryption is not null && request.VolumeBytes is not null)
        {
            return "An archive with this encryption cannot be split into parts.";
        }

        if (CreateOptions.CheckParameters(request.Parameters) is { } parameters)
        {
            return parameters;
        }

        string? password = Password is null ? null
            : OuterEncryption is { } outer ? outer.CheckPassword(Password) : _format.CheckPassword(Password);
        if (PasswordPanel.IsVisible && (PasswordBox.Text ?? string.Empty) != (RepeatBox.Text ?? string.Empty))
        {
            return password ?? "The passwords do not match.";
        }

        return password;
    }

    /// <summary>The file that will be written: an outer encryption adds its extension.</summary>
    private string FinalPath(CompressRequest request) =>
        request.OuterEncryption is not null && OuterEncryption is { } outer ? $"{request.Path}.{outer.Extension}" : request.Path;

    private CompressRequest CreateRequest()
    {
        static T? Chosen<T>(Control field, ComboBox box, T?[] values) where T : struct =>
            field.IsVisible && box.IsEnabled && box.SelectedIndex > 0 ? values[box.SelectedIndex] : null;

        long? volume = null;
        if (VolumeField.IsVisible)
        {
            VolumeSize.TryParse(VolumeBox.Text, out volume);
        }

        return new CompressRequest(PathBox.Text ?? string.Empty, _format.Id, Strength, Password,
            EncryptNamesBox.IsVisible && Password is not null && EncryptNamesBox.IsChecked == true)
        {
            Method = MethodField.IsVisible && MethodBox.IsEnabled ? Method : CompressionMethod.Automatic,
            DictionaryMegabytes = Chosen(DictionaryField, DictionaryBox, DictionarySizes),
            WordSize = Chosen(WordField, WordBox, _wordSizes),
            Solid = !SolidBox.IsVisible || SolidBox.IsChecked == true,
            SolidBlockMegabytes = Chosen(BlockField, BlockBox, BlockSizes),
            SortByType = SortBox.IsVisible && SortBox.IsEnabled && SortBox.IsChecked == true,
            Threads = Chosen(ThreadsField, ThreadsBox, ThreadCounts),
            VolumeBytes = volume,
            Encryption = EncryptionField.IsVisible && EncryptionBox.SelectedIndex > 0 ? SelectedEncryption?.Own?.Id : null,
            OuterEncryption = Password is null ? null : OuterEncryption?.Id,
            Parameters = ParametersField.IsVisible ? ParametersBox.Text?.Trim() ?? string.Empty : string.Empty,
            SkipSystemFiles = SkipSystemFilesBox.IsChecked == true,
            TestAfterCreate = _format.CanOpen && TestBox.IsChecked == true,
        };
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
        if (_settings is not null)
        {
            _settings.Format = _format.Id;
            _settings.Strength = Strength;
            _settings.SkipSystemFiles = SkipSystemFilesBox.IsChecked == true;
            _settings.TestAfterCreate = TestBox.IsChecked == true;
        }

        Close(CreateRequest());
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(null);

    /// <summary>An item of the encryption list: either the format's own, or one for the whole file.</summary>
    private sealed record EncryptionChoice(string Label, EncryptionMethod? Own, IArchiveEncryption? Outer);
}