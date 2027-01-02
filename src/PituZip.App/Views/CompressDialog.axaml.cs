using System.Globalization;

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

using PituZip.App.Plugins;
using PituZip.App.Services;
using PituZip.Engine;
using PituZip.Plugins;

namespace PituZip.App.Views;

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

    // For a preset, the window has a name in place of the file and the password, and closes with a CompressPreset.
    private readonly bool _isForPreset;

    // For a conversion, the archives to convert. Null for a new archive.
    private readonly IReadOnlyList<string>? _converted;

    // The time stays the same while the window is open.
    private readonly DateTime _now = DateTime.Now;

    // What this dialog put into PathBox: all of it, and what belongs to the choices at its end.
    private string _shownPath;
    private string _shownEnding;
    private readonly ExtensionRegistry _extensions;
    private CompressPreset? _used;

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
        : this(suggestedPath, itemsText, settings, extensions, singleFile, isForPreset: false, converted: null) { }

    private CompressDialog(string suggestedPath, string itemsText, AppSettings? settings, ExtensionRegistry? extensions, string? singleFile,
        bool isForPreset, IReadOnlyList<string>? converted)
    {
        InitializeComponent();
        _isForPreset = isForPreset;
        _converted = converted;
        _settings = settings;
        _suggestedPath = suggestedPath;
        _singleFile = singleFile;
        _extensions = extensions ??= ExtensionRegistry.CreateBuiltIn();
        _allFormats = [.. extensions.Formats.Where(f => singleFile is not null || !f.HoldsOneFile)];
        _outerEncryptions = extensions.Encryptions;
        _format = _allFormats.FirstOrDefault(f => f.Id == settings?.Format) ?? _allFormats[0];
        if (settings is not null)
        {
            LevelBox.Level = settings.Level;
            StrengthBox.SelectedIndex = Math.Max(0, Array.IndexOf(Strengths, settings.Strength));
            SkipSystemFilesBox.IsChecked = settings.SkipSystemFiles;
            TestBox.IsChecked = settings.TestAfterCreate;
            ShowBox.IsChecked = settings.ShowAfterCreate;

            // The setting is about new archives. To replace an archive by another one is a choice for each time.
            TrashBox.IsChecked = settings.TrashOriginals == TrashMode.Always && !isForPreset && converted is null;
        }

        Fill(DictionaryBox, DictionarySizes, Megabytes);
        Fill(BlockBox, BlockSizes, Megabytes);
        Fill(ThreadsBox, ThreadCounts, n => n.ToString(CultureInfo.CurrentCulture));
        StampBox.ItemsSource = Enum.GetValues<NameStamp>().Select(s => s == NameStamp.None ? Tr.Get("dialogs.compress.values.noStamp") : TextOf(s)).ToList();
        StampBox.SelectedIndex = 0;
        VolumePresets.Flyout = CreateVolumeSizes();
        ShowPresets();
        ShowFormats();
        ShowMethods();
        ShowEncryptions();
        Prompt.Text = Tr.Get("dialogs.compress.heading", itemsText);
        _shownEnding = Ending;
        PathBox.Text = _shownPath = SuggestPath();

        LevelBox.LevelChanged += (_, _) => OnLevelChanged();
        FormatBox.SelectionChanged += (_, _) => OnFormatChanged();
        MethodBox.SelectionChanged += (_, _) => Update(ShowWordSizes);
        foreach (ComboBox box in new[] { StrengthBox, DictionaryBox, WordBox, BlockBox, ThreadsBox })
        {
            box.SelectionChanged += (_, _) => Update(null);
        }

        foreach (TextBox box in new[] { PresetNameBox, PathBox, PasswordBox, RepeatBox, VolumeBox, ParametersBox })
        {
            box.TextChanged += (_, _) => Update(null);
        }

        EncryptionBox.SelectionChanged += (_, _) => Update(() => _pickedEncryption = SelectedEncryption);
        SolidBox.IsCheckedChanged += (_, _) => Update(null);
        ExistingBox.SelectionChanged += (_, _) => Update(null);
        CommentBox.TextChanged += (_, _) => Update(null);
        StampBox.SelectionChanged += (_, _) => Update(ShowPath);
        SelfExtractingBox.IsCheckedChanged += (_, _) => Update(ShowPath);
        TrashBox.IsCheckedChanged += (_, _) => Update(ShowPath);
        foreach (RadioButton tab in new[] { GeneralTab, ProtectionTab, OptionsTab, CommentTab })
        {
            tab.IsCheckedChanged += (_, _) => ShowPage();
        }

        Validate();
    }

    /// <summary>Creates a dialog that makes or changes a preset. It closes with a <see cref="CompressPreset"/>, or null when cancelled.</summary>
    /// <param name="preset">The preset to change, or null for a new one.</param>
    /// <param name="settings">Has the other presets, and the choices a new one starts with.</param>
    /// <param name="extensions">Has the formats and encryptions.</param>
    internal static CompressDialog ForPreset(CompressPreset? preset, AppSettings settings, ExtensionRegistry extensions)
    {
        // Any path will do: the formats that hold one file are offered only if there is one.
        string path = Path.Combine(Path.GetTempPath(), "preset");
        var dialog = new CompressDialog(path, string.Empty, settings, extensions, path, isForPreset: true, converted: null)
        {
            Title = preset is null ? Tr.Get("dialogs.preset.titleNew") : Tr.Get("dialogs.preset.titleEdit"),
        };
        dialog.Prompt.Text = Tr.Get("dialogs.preset.heading");
        dialog.CreateButton.Content = Tr.Get("common.actions.save");
        dialog.PresetNameBox.IsVisible = true;
        dialog.PathPanel.IsVisible = dialog.PasswordField.IsVisible = dialog.RepeatField.IsVisible = dialog.RevealBox.IsVisible = false;
        dialog.LevelBox.Level = (ControlLevel)Math.Max((int)ControlLevel.Advanced, (int)settings.Level);
        dialog._used = preset;
        dialog.PresetNameBox.Text = preset?.Name;
        if (preset is not null)
        {
            dialog.Apply(preset);
        }

        dialog.Opened += (_, _) => dialog.PresetNameBox.Focus();
        dialog.Validate();
        return dialog;
    }

    /// <summary>Creates a dialog for writing archives again, in another format or with other choices.</summary>
    /// <param name="archives">The archives to convert.</param>
    /// <param name="suggestedPath">For one archive, the suggested path without an extension.</param>
    /// <param name="settings">The choices to start with. Those for a conversion are not remembered.</param>
    /// <param name="extensions">Has the formats and encryptions.</param>
    internal static CompressDialog ForConversion(IReadOnlyList<string> archives, string suggestedPath, AppSettings settings, ExtensionRegistry extensions)
    {
        bool isOne = archives.Count == 1;
        var dialog = new CompressDialog(suggestedPath, string.Empty, settings, extensions, singleFile: null, isForPreset: false, archives)
        {
            Title = Tr.Get("dialogs.convert.title"),
        };
        dialog.Prompt.Text = isOne ? Tr.Get("dialogs.convert.heading", Path.GetFileName(archives[0]))
            : Tr.Get("dialogs.convert.headingSeveral", Tr.Count("common.count.archives", archives.Count));
        dialog.CreateButton.Content = Tr.Get("dialogs.convert.button");
        dialog.PathPanel.IsVisible = isOne;

        // The setting is about folders on disk. A converted archive should have everything the old one has.
        dialog.SkipSystemFilesBox.IsChecked = false;
        dialog.TrashBox.Content = isOne ? Tr.Get("dialogs.convert.trashOne") : Tr.Get("dialogs.convert.trashSeveral");
        return dialog;
    }

    /// <summary>Adds the date and time to a name. Without a colon, which Windows does not allow in names.</summary>
    private string TextOf(NameStamp stamp) => stamp switch
    {
        NameStamp.Date => _now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        NameStamp.DateAndTime => _now.ToString("yyyy-MM-dd HH.mm", CultureInfo.InvariantCulture),
        _ => string.Empty,
    };

    private ControlLevel Level => LevelBox.Level;

    private bool IsAdvanced => Level >= ControlLevel.Advanced;

    private NameStamp Stamp => IsAdvanced && _converted is null ? (NameStamp)StampBox.SelectedIndex : NameStamp.None;

    private bool IsSelfExtracting => IsAdvanced && _format.Options.HasFlag(FormatOptions.SelfExtracting) && SelfExtractingBox.IsChecked == true;

    /// <summary>The end of the name that depends on the choices: the date and the extension.</summary>
    private string Ending => (Stamp == NameStamp.None ? string.Empty : " " + TextOf(Stamp)) + "." + (IsSelfExtracting ? SelfExtractor.Extension : _format.Extension);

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
        box.ItemsSource = values.Select(v => v is { } value ? format(value) : Tr.Get("dialogs.compress.values.automatic")).ToList();
        box.SelectedIndex = 0;
    }

    private MenuFlyout CreateVolumeSizes()
    {
        var menu = new MenuFlyout();
        foreach (string size in VolumeSize.Presets.Prepend(Tr.Get("dialogs.compress.split.none")))
        {
            var item = new MenuItem { Header = size == "4095 MB" ? Tr.Get("dialogs.compress.split.fat32") : size };
            item.Click += (_, _) => VolumeBox.Text = VolumeSize.Presets.Contains(size) ? size : string.Empty;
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

    /// <summary>Name of a method for display.</summary>
    internal static string NameOf(CompressionMethod method) => method switch
    {
        CompressionMethod.Automatic => Tr.Get("dialogs.compress.values.automatic"),
        CompressionMethod.Ppmd => "PPMd",
        CompressionMethod.Lzma or CompressionMethod.Lzma2 => method.ToString().ToUpperInvariant(),
        _ => method.ToString(),
    };

    private void ShowMethods()
    {
        _methods = _format.Methods;
        MethodBox.ItemsSource = _methods.Select(m => m == CompressionMethod.Ppmd ? Tr.Get("dialogs.compress.values.ppmd") : NameOf(m)).ToList();
        MethodBox.SelectedIndex = _methods.Count > 0 ? 0 : -1;
        ShowWordSizes();
    }

    private void ShowWordSizes()
    {
        _wordSizes = [null, .. _format.WordSizes(Method).Cast<int?>()];
        WordLabel.Text = Method == CompressionMethod.Ppmd ? Tr.Get("dialogs.compress.labels.modelOrder") : Tr.Get("dialogs.compress.labels.wordSize");
        Fill(WordBox, _wordSizes, n => n.ToString(CultureInfo.CurrentCulture));
    }

    /// <summary>Lists the format's own encryption, then those for the whole file. What the user picked stays if it can.</summary>
    private void ShowEncryptions()
    {
        _encryptions =
        [
            .. _format.Encryptions.Select(e => new EncryptionChoice(e.Name, e, null)),
            .. _outerEncryptions.Select(e => new EncryptionChoice(Tr.Get("dialogs.compress.values.wholeFile", e.Name), null, e)),
        ];
        EncryptionBox.ItemsSource = _encryptions.Select(e => e.Label).ToList();
        int picked = _pickedEncryption is null ? -1 : _encryptions.IndexOf(_pickedEncryption);
        EncryptionBox.SelectedIndex = _encryptions.Count > 0 ? Math.Max(0, picked) : -1;
    }

    private void OnLevelChanged()
    {
        if (_settings is not null && !_isForPreset)
        {
            _settings.Level = Level;
        }

        Update(() =>
        {
            ShowFormats();
            ShowPath();
        });
    }

    /// <summary>Shows the part of the choices that belongs to the chosen tab. The simplest level has no tabs.</summary>
    private void ShowPage()
    {
        Tabs.IsVisible = IsAdvanced;

        // About as high as the highest page, so that the buttons below stay where they are.
        Pages.MinHeight = Level switch { ControlLevel.Simple => 0, ControlLevel.Advanced => 208, _ => 174 };
        GeneralPage.IsVisible = !IsAdvanced || GeneralTab.IsChecked == true;
        ProtectionPage.IsVisible = !IsAdvanced || ProtectionTab.IsChecked == true;
        OptionsPage.IsVisible = IsAdvanced && OptionsTab.IsChecked == true;
        CommentPage.IsVisible = IsAdvanced && CommentTab.IsChecked == true;
    }

    private void OnFormatChanged() => Update(() => SetFormat(_formats[FormatBox.SelectedIndex]));

    private void SetFormat(IOutputFormat format)
    {
        _format = format;
        ShowMethods();
        ShowEncryptions();
        ShowPath();
    }

    /// <summary>Changes the name to fit the choices. What the user typed stays, also a ".v2" that looks like an extension.</summary>
    private void ShowPath()
    {
        string path = PathBox.Text ?? string.Empty;
        string suggested = SuggestPath();
        if (path != _shownPath && Ending != _shownEnding)
        {
            // Only the extension may be left of the ending, if the user removed the date.
            string old = path.EndsWith(_shownEnding, StringComparison.OrdinalIgnoreCase) ? _shownEnding : Path.GetExtension(_shownEnding);
            path = path.EndsWith(old, StringComparison.OrdinalIgnoreCase) ? path[..^old.Length] : path;
            // The name may have been typed for the format that is chosen now.
            path = path.EndsWith(Ending, StringComparison.OrdinalIgnoreCase) ? path : path + Ending;
        }
        else if (path == _shownPath)
        {
            path = suggested;
        }

        _shownPath = path == suggested ? suggested : string.Empty;
        _shownEnding = Ending;
        PathBox.Text = path;
    }

    /// <summary>
    /// The name for these choices. A converted archive gets a free one, but may take that of the old one if it goes to the trash.
    /// </summary>
    private string SuggestPath()
    {
        string path = BasePath(_format), result = path + Ending;
        for (int number = 2; _converted is not null && IsTaken(result); number++)
        {
            result = $"{path} ({number}){Ending}";
        }

        return result;
    }

    private bool IsTaken(string path) => !(TrashBox.IsChecked == true && IsOldArchive(path))
        && (Path.Exists(path) || File.Exists(SplitFile.PartPath(path, 1)));

    private bool IsOldArchive(string path) => _converted is [var only] && string.Equals(path, only, StringComparison.OrdinalIgnoreCase);

    private void ShowPresets()
    {
        IReadOnlyList<CompressPreset> presets = _settings?.Presets ?? [];
        var menu = new MenuFlyout();
        foreach (CompressPreset preset in presets)
        {
            // An underscore would mark the next letter as a shortcut key.
            var use = new MenuItem { Header = preset.Name.Replace("_", "__"), IsEnabled = _allFormats.Any(f => f.Id == preset.Format) };
            use.Click += (_, _) => Apply(preset);
            menu.Items.Add(use);
        }

        if (presets.Count > 0)
        {
            menu.Items.Add(new Separator());
        }

        var save = new MenuItem { Header = Tr.Get("dialogs.compress.presets.save") };
        save.Click += OnSavePreset;
        menu.Items.Add(save);
        var manage = new MenuItem { Header = Tr.Get("dialogs.compress.presets.manage") };
        manage.Click += OnManagePresets;
        menu.Items.Add(manage);
        PresetButton.Flyout = menu;
        ShowUsedPreset();
    }

    private async void OnSavePreset(object? sender, RoutedEventArgs e)
    {
        string? name = (await new RenameDialog(string.Empty, Tr.Get("dialogs.savePreset.title"), Tr.Get("common.actions.save")).ShowDialog<string?>(this))?.Trim();
        if (name is null)
        {
            return;
        }

        bool IsSame(CompressPreset preset) => preset.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase);
        if (_settings?.Presets.Any(IsSame) != true
            || await new ConfirmDialog(Tr.Get("dialogs.savePreset.title"), Tr.Get("dialogs.savePreset.replace", name), Tr.Get("common.actions.replace")).ShowDialog<bool>(this))
        {
            _used = CreatePreset(name);
            _settings?.StorePresets([.. _settings.Presets.Where(p => !IsSame(p)), _used]);
            ShowPresets();
        }
    }

    private async void OnManagePresets(object? sender, RoutedEventArgs e)
    {
        if (_settings is not null)
        {
            await new PresetsDialog(_settings, _extensions).ShowDialog(this);
            _used = _settings.Presets.FirstOrDefault(p => p == _used);
            ShowPresets();
        }
    }

    /// <summary>Says on the button which preset is in use, until a choice is changed.</summary>
    private void ShowUsedPreset()
    {
        bool isUsed = _used is { } used && CreatePreset(used.Name) with { Level = used.Level } == used;
        PresetButton.Content = isUsed ? Tr.Get("dialogs.compress.presets.current", _used!.Name) : Tr.Get("presets.title");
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
            TestAfterCreate = _format.CanOpen && TestBox.IsChecked == true,
            Stamp = Stamp,
            Existing = request.Existing,
            SelfExtracting = request.SelfExtracting,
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
            StampBox.SelectedIndex = (int)preset.Stamp;
            ExistingBox.SelectedIndex = (int)preset.Existing;
            SelfExtractingBox.IsChecked = preset.SelfExtracting;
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
        _used = preset;
        ShowUsedPreset();

        static void Choose(ComboBox box, int?[] values, int? value) => box.SelectedIndex = Math.Max(0, Array.IndexOf(values, value));
    }

    /// <summary>Formats that hold one file add their extension to its full name, as others would lose track of it: notes.txt.gz.</summary>
    private string BasePath(IOutputFormat format) => format.HoldsOneFile && _singleFile is not null ? _singleFile : _suggestedPath;

    private void Validate()
    {
        bool Has(FormatOptions option) => _format.Options.HasFlag(option);
        bool advanced = IsAdvanced;
        bool converts = _converted is not null;
        bool professional = Level == ControlLevel.Professional;
        LevelSwitch.Resize(this, Level);
        Fields.Columns = PasswordFields.Columns = PasswordOptions.Columns = OptionFields.Columns = LevelSwitch.Columns(Level);
        ShowPage();
        bool compresses = _format.Compresses && Strength != CompressionStrength.Store;

        StrengthBox.IsEnabled = _format.Compresses;
        MethodField.IsVisible = advanced && _methods.Count > 1;
        MethodBox.IsEnabled = compresses;
        DictionaryField.IsVisible = advanced && _methods.Prepend(CompressionMethod.Automatic).Any(_format.UsesDictionary);
        DictionaryBox.IsEnabled = compresses && _format.UsesDictionary(Method);
        WordField.IsVisible = professional && _methods.Prepend(CompressionMethod.Automatic).Any(m => _format.WordSizes(m).Count > 0);
        WordBox.IsEnabled = compresses && _wordSizes.Length > 1;
        // Those who see few controls have few choices to save, but may want to use what they saved before.
        PresetButton.IsVisible = _settings is not null && !_isForPreset && (advanced || _settings.Presets.Count > 0);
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
        EncryptNamesBox.IsEnabled = Password is not null || _isForPreset;
        EncryptionBox.IsEnabled = Password is not null || _isForPreset;
        PasswordPanel.IsVisible &= !_isForPreset || EncryptionField.IsVisible || EncryptNamesBox.IsVisible;
        TestBox.IsVisible = _format.CanOpen && !converts;

        // Parts, a program and an encryption around everything are written as a whole, so there is nothing to add to.
        SelfExtractingBox.IsVisible = advanced && Has(FormatOptions.SelfExtracting);
        NameFields.IsVisible = advanced && !converts;
        StampField.IsVisible = advanced && !converts;
        ExistingField.IsVisible = advanced && !converts && Has(FormatOptions.Update);
        ExistingBox.IsEnabled = !IsSelfExtracting && (OuterEncryption is null || (Password is null && !_isForPreset));
        VolumeField.IsEnabled = !IsSelfExtracting && Existing == ExistingArchive.Replace;

        // An older file on disk is not the one in the archive then, so it must not go.
        DoneFields.IsVisible = !_isForPreset;
        ShowBox.IsVisible = !converts;
        TrashBox.IsVisible = !_isForPreset && _format.CanOpen;
        TrashBox.IsEnabled = Existing != ExistingArchive.AddNewer;
        TestBox.IsEnabled = !IsTrashing;
        CommentTab.IsVisible = !_isForPreset && !converts;
        ProtectionTab.IsVisible = PasswordPanel.IsVisible;
        if (new[] { ProtectionTab, CommentTab }.Any(t => t is { IsVisible: false, IsChecked: true }))
        {
            GeneralTab.IsChecked = true;
        }

        CommentBox.IsEnabled = Has(FormatOptions.Comment);
        CommentNote.IsVisible = !CommentBox.IsEnabled;

        CompressRequest request = CreateRequest();
        MemoryEstimate? memory = professional ? _format.EstimateMemory(request) : null;
        MemoryText.IsVisible = memory is not null;
        MemoryText.Text = memory is null ? null
            : Tr.Get("dialogs.compress.hints.memory", FileSize.Format(memory.Compress), FileSize.Format(memory.Extract));

        bool several = _converted is { Count: > 1 };
        NameNote.IsVisible = several || request.OuterEncryption is not null;
        NameNote.Text = several ? Tr.Get("dialogs.convert.beside") : NameNote.IsVisible ? Tr.Get("dialogs.compress.hints.fileName", Path.GetFileName(FinalPath(request))) : null;

        string? problem = FindProblem(request);
        Problem.Text = problem;
        Problem.IsVisible = problem is not null;
        CreateButton.IsEnabled = problem is null;
        ShowUsedPreset();
    }

    private string? FindProblem(CompressRequest request)
    {
        if (_isForPreset)
        {
            string name = PresetNameBox.Text?.Trim() ?? string.Empty;
            return name.Length == 0 ? Tr.Get("dialogs.preset.errors.noName")
                : _settings!.FindPreset(name) is { } other && other != _used ? Tr.Get("dialogs.preset.errors.nameUsed", other.Name)
                : FindProblemWithChoices(request);
        }

        if (_converted is not { Count: > 1 } && FindProblemWithPath(request) is { } path)
        {
            return path;
        }

        if (FindProblemWithChoices(request) is { } choice)
        {
            return choice;
        }

        string? password = Password is null ? null
            : OuterEncryption is { } outer ? outer.CheckPassword(Password) : _format.CheckPassword(Password);
        if (PasswordPanel.IsVisible && (PasswordBox.Text ?? string.Empty) != (RepeatBox.Text ?? string.Empty))
        {
            return password ?? Tr.Get("dialogs.compress.errors.passwordsDiffer");
        }

        return password;
    }

    private string? FindProblemWithPath(CompressRequest request)
    {
        if (!Path.IsPathFullyQualified(request.Path) || Path.GetFileName(request.Path).Length == 0)
        {
            return Tr.Get("dialogs.compress.errors.path");
        }

        string final = FinalPath(request);
        if (Directory.Exists(final))
        {
            return Tr.Get("dialogs.compress.errors.isFolder");
        }

        if (_singleFile is not null && string.Equals(final, _singleFile, StringComparison.OrdinalIgnoreCase))
        {
            return Tr.Get("dialogs.compress.errors.isSource");
        }

        return _converted is not null && IsTaken(final)
            ? IsOldArchive(final) ? Tr.Get("dialogs.convert.isOld") : Tr.Get("dialogs.convert.exists")
            : null;
    }

    private string? FindProblemWithChoices(CompressRequest request)
    {
        if (VolumeField is { IsVisible: true, IsEnabled: true } && !VolumeSize.TryParse(VolumeBox.Text, out _))
        {
            return Tr.Get("dialogs.compress.errors.split");
        }

        if ((_isForPreset ? OuterEncryption?.Id : request.OuterEncryption) is not null && request.VolumeBytes is not null)
        {
            return Tr.Get("errors.create.cannotEncrypt.split");
        }

        return CreateOptions.CheckParameters(request.Parameters) ?? (request.Comment is null ? null : ZipComment.Check(request.Comment));
    }

    /// <summary>The file that will be written: an outer encryption adds its extension.</summary>
    private string FinalPath(CompressRequest request) =>
        request.OuterEncryption is not null && OuterEncryption is { } outer ? $"{request.Path}.{outer.Extension}" : request.Path;

    private ExistingArchive Existing => ExistingField.IsVisible && ExistingBox.IsEnabled ? (ExistingArchive)ExistingBox.SelectedIndex : ExistingArchive.Replace;

    private bool IsTrashing => TrashBox is { IsVisible: true, IsEnabled: true, IsChecked: true };

    /// <summary>The choices as they are now.</summary>
    internal CompressRequest CreateRequest()
    {
        static T? Chosen<T>(Control field, ComboBox box, T?[] values) where T : struct =>
            field.IsVisible && box.IsEnabled && box.SelectedIndex > 0 ? values[box.SelectedIndex] : null;

        long? volume = null;
        if (VolumeField is { IsVisible: true, IsEnabled: true })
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
            TestAfterCreate = _format.CanOpen && (TestBox.IsChecked == true || IsTrashing),
            Existing = Existing,
            DeleteOriginals = IsTrashing,
            AskAboutOriginals = _settings?.TrashOriginals == TrashMode.Ask && _converted is null && !IsTrashing && TrashBox is { IsVisible: true, IsEnabled: true },
            ShowWhenDone = ShowBox is { IsVisible: true, IsChecked: true },
            SelfExtracting = IsSelfExtracting,
            Comment = IsAdvanced && CommentTab.IsVisible && CommentBox.IsEnabled && !string.IsNullOrWhiteSpace(CommentBox.Text) ? CommentBox.Text : null,
        };
    }

    private async void OnBrowse(object? sender, RoutedEventArgs e)
    {
        IReadOnlyList<IStorageFolder> folders = await StorageProvider.OpenFolderPickerAsync(
            new FolderPickerOpenOptions { Title = Tr.Get("dialogs.pickers.saveIn"), AllowMultiple = false });
        if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } folder)
        {
            PathBox.Text = Path.Combine(folder, Path.GetFileName(PathBox.Text ?? string.Empty));
        }
    }

    private void OnCreate(object? sender, RoutedEventArgs e)
    {
        if (_isForPreset)
        {
            Close(CreatePreset(PresetNameBox.Text!.Trim()));
            return;
        }

        if (_settings is not null && _converted is null)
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