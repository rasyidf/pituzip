using System.ComponentModel;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

using CommunityToolkit.Mvvm.ComponentModel;

using PituZip.App.Services;
using PituZip.App.Services.Secrets;

namespace PituZip.App.Views;

/// <summary>A line of the passwords page.</summary>
/// <param name="saved">The password.</param>
public sealed partial class PasswordRow(SavedPassword saved) : ObservableObject
{
    /// <summary>The password.</summary>
    public SavedPassword Saved => saved;

    /// <summary>True while the password can be read.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Text), nameof(Action))]
    public partial bool IsRevealed { get; set; }

    /// <summary>The password, or dots that do not tell how long it is.</summary>
    public string Text => IsRevealed ? saved.Password : "••••••••";

    /// <summary>Label of the button that shows the password.</summary>
    public string Action => IsRevealed ? Tr.Get("settings.passwords.buttons.hide") : Tr.Get("settings.passwords.buttons.show");
}

/// <summary>The settings page for saved passwords.</summary>
public sealed partial class PasswordsPage : UserControl
{
    private PasswordBook? _book;
    private IDialogService? _dialogs;
    private Task _loading = Task.CompletedTask;
    private AppSettings? _settings;
    private int? _count;

    /// <summary>Creates an empty page. <see cref="Show"/> fills it.</summary>
    public PasswordsPage()
    {
        InitializeComponent();
        PatternBox.TextChanged += (_, _) => UpdateAdd();
        PasswordBox.TextChanged += (_, _) => UpdateAdd();
    }

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Connect(DataContext as AppSettings);
        UpdateState();
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        // The settings live longer than the dialog.
        Connect(null);
        base.OnDetachedFromVisualTree(e);
    }

    private void Connect(AppSettings? settings)
    {
        _settings?.PropertyChanged -= OnSettingsChanged;
        _settings = settings;
        _settings?.PropertyChanged += OnSettingsChanged;
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppSettings.SavePasswords))
        {
            UpdateState();
        }
    }

    /// <summary>Says why the list is empty, or that its passwords are not used. Nothing is said before the passwords are read.</summary>
    private void UpdateState()
    {
        bool isOn = _settings?.SavePasswords == true;
        EmptyPanel.IsVisible = _count == 0;
        EmptyText.Text = isOn ? Tr.Get("settings.passwords.none.on") : Tr.Get("settings.passwords.none.off");
        NotUsedText.IsVisible = _count > 0 && !isOn;
    }

    /// <summary>Finishes when the list shows the last change.</summary>
    internal Task Loading => _loading;

    /// <summary>Sets what the page works on. The passwords are only read once the user opens it.</summary>
    /// <param name="book">The saved passwords.</param>
    /// <param name="dialogs">Asks before a password is removed.</param>
    internal void Show(PasswordBook book, IDialogService dialogs)
    {
        _book = book;
        _dialogs = dialogs;
        SaveRow.Description = Tr.Get("settings.passwords.save.description", book.StoreName);
    }

    /// <summary>Reads the passwords. The system may ask the user first.</summary>
    internal void Load() => _loading = RunAsync(null);

    private void UpdateAdd() => AddButton.IsEnabled = !string.IsNullOrWhiteSpace(PatternBox.Text) && !string.IsNullOrEmpty(PasswordBox.Text);

    private async Task RunAsync(Func<PasswordBook, Task>? change)
    {
        if (_book is not { } book)
        {
            return;
        }

        try
        {
            if (change is not null)
            {
                await change(book);
            }

            IReadOnlyList<SavedPassword> saved = await book.ListAsync();
            PasswordList.ItemsSource = saved.Select(p => new PasswordRow(p)).ToList();
            _count = saved.Count;
            ErrorPanel.IsVisible = false;
        }
        catch (SecretStoreException e)
        {
            ErrorText.Text = e.Message;
            ErrorPanel.IsVisible = true;
            _count = null;
        }

        UpdateState();
    }

    private void OnTryAgain(object? sender, RoutedEventArgs e) => Load();

    private void OnAdd(object? sender, RoutedEventArgs e)
    {
        var password = new SavedPassword(PatternBox.Text!.Trim(), PasswordBox.Text!);
        _loading = RunAsync(async book =>
        {
            await book.AddAsync(password);
            PatternBox.Text = string.Empty;
            PasswordBox.Text = string.Empty;
        });
    }

    private void OnReveal(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is PasswordRow row)
        {
            row.IsRevealed = !row.IsRevealed;
        }
    }

    private void OnRemove(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is PasswordRow { Saved: var saved })
        {
            _loading = RemoveAsync(saved);
        }
    }

    private async Task RemoveAsync(SavedPassword saved)
    {
        if (await _dialogs!.ConfirmAsync(Tr.Get("dialogs.removePassword.title"), Tr.Get("dialogs.removePassword.message", saved.Pattern), Tr.Get("common.actions.remove"), isDestructive: true))
        {
            await RunAsync(book => book.RemoveAsync(saved));
        }
    }
}