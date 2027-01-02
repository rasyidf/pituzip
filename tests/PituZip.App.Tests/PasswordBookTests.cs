using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;

using PituZip.App.Models;
using PituZip.App.Plugins;
using PituZip.App.Services;
using PituZip.App.Services.Secrets;
using PituZip.App.ViewModels;
using PituZip.App.Views;
using PituZip.Engine;

namespace PituZip.App.Tests;

public sealed class PasswordBookTests : AppTestBase
{
    private readonly FakeStore _store = new();
    private readonly PasswordBook _book;
    private readonly MainWindowViewModel _app;

    public PasswordBookTests()
    {
        Settings.SavePasswords = true;
        _book = new PasswordBook(Settings, _store);
        _app = new MainWindowViewModel(Dialogs, new Lazy<SevenZipLibrary>(() => SevenZipLibrary.Load()), CreateStartPage(), Settings, passwords: _book);
    }

    public override void Dispose()
    {
        _app.Dispose();
        base.Dispose();
    }

    [AvaloniaTheory]
    [InlineData(true, false, "No saved passwords yet")]
    [InlineData(false, false, "Saving is off, and no passwords are saved")]
    [InlineData(true, true, null)]
    [InlineData(false, true, null)]
    public async Task The_page_says_why_there_are_no_passwords(bool isSaving, bool hasOne, string? reason)
    {
        if (hasOne)
        {
            await _book.AddAsync(new SavedPassword("a.zip", "one"));
        }

        Settings.SavePasswords = isSaving;
        var dialog = new SettingsDialog(Settings, PluginHost.Load(Path.Combine(Root, "data")), Dialogs, SettingsPage.Passwords, _book);
        dialog.Show();
        PasswordsPage page = dialog.FindControl<PasswordsPage>("PasswordView")!;
        await page.Loading;
        Assert.Equal(reason is not null, page.FindControl<Control>("EmptyPanel")!.IsVisible);
        Assert.StartsWith(reason ?? "", page.FindControl<TextBlock>("EmptyText")!.Text ?? "");
        Assert.Equal(hasOne && !isSaving, page.FindControl<Control>("NotUsedText")!.IsVisible);
        dialog.Close();
    }

    [Theory]
    [InlineData("backup-*.7z", "backup-2026.7z", true)]
    [InlineData("backup-*.7z", "BACKUP-2026.7Z", true)]
    [InlineData("backup-*.7z", "backup-2026.zip", false)]
    [InlineData("a.zip; b?.zip", "b1.zip", true)]
    [InlineData("a.zip; b?.zip", "b12.zip", false)]
    [InlineData("cafe\u0301.zip", "caf\u00e9.zip", true)]
    [InlineData(" ; ", "a.zip", false)]
    public void Patterns_fit_names(string pattern, string name, bool fits) => Assert.Equal(fits, new SavedPassword(pattern, "x").Fits(name));

    [Fact]
    public async Task Keeps_passwords_in_the_store()
    {
        await _book.AddAsync(new SavedPassword("*.7z", "old-secret"));
        await _book.AddAsync(new SavedPassword("a.*", "new"));
        Assert.Equal(["new", "old-secret"], await _book.FindAsync("a.7z"));
        Assert.Equal(["new"], await _book.FindAsync("a.zip"));
        Assert.Equal(["new", "old-secret"], await new PasswordBook(Settings, _store).FindAsync("a.7z"));
        Assert.DoesNotContain("old-secret", await File.ReadAllTextAsync(SettingsPath, TestContext.Current.CancellationToken));

        await _book.RemoveAsync(new SavedPassword("a.*", "new"));
        await _book.RemoveAsync(new SavedPassword("*.7z", "old-secret"));
        Assert.Null(_store.Secret);
    }

    [Fact]
    public async Task Uses_nothing_while_it_is_off()
    {
        await _book.AddAsync(new SavedPassword("*", Password));
        Settings.SavePasswords = false;
        _store.Reads = 0;
        Assert.Empty(await _book.FindAsync("a.7z"));
        Assert.Equal(0, _store.Reads);
        Assert.False(new AppSettings(Path.Combine(Root, "none.json")).SavePasswords);
    }

    [Fact]
    public async Task A_store_that_cannot_be_read_is_asked_once_and_never_overwritten()
    {
        _store.Secret = "secret of others";
        _store.IsLocked = true;
        Assert.Empty(await _book.FindAsync("a.7z"));
        Assert.Empty(await _book.FindAsync("b.7z"));
        Assert.Equal(1, _store.Reads);
        await Assert.ThrowsAsync<SecretStoreException>(() => _book.AddAsync(new SavedPassword("*", "x")));

        // Neither is content that is damaged.
        _store.IsLocked = false;
        await Assert.ThrowsAsync<SecretStoreException>(() => _book.AddAsync(new SavedPassword("*", "x")));
        Assert.Equal("secret of others", _store.Secret);
    }

    [Theory]
    [InlineData("encrypted-names.7z")]
    [InlineData("encrypted.7z")]
    [InlineData("encrypted.zip")]
    public async Task Tries_the_ones_that_fit_without_asking(string fixture)
    {
        await _book.AddAsync(new SavedPassword("encrypted*", Password));
        await _book.AddAsync(new SavedPassword("*", "wrong"));
        await _book.AddAsync(new SavedPassword("other.7z", "never tried"));
        await _app.OpenPathAsync(Fixture(fixture));
        Dialogs.Extract = new ExtractRequest(Output, OverwriteMode.Skip);
        await _app.ExtractCommand.ExecuteAsync(null);
        Assert.Empty(Dialogs.PasswordPrompts);
        Assert.Empty(Dialogs.Messages);
        Assert.Equal(4, OutputFiles().Length);
    }

    [Fact]
    public async Task Asks_when_the_saved_ones_do_not_work()
    {
        await _book.AddAsync(new SavedPassword("*", "wrong"));
        await _app.OpenPathAsync(Fixture("encrypted.7z"));
        Dialogs.Passwords.Enqueue("also wrong");
        Dialogs.Passwords.Enqueue(Password);
        await _app.TestCommand.ExecuteAsync(null);

        // Only a password from the user can be called wrong.
        Assert.Equal([false, true], Dialogs.PasswordPrompts);
        Assert.StartsWith("Tested 6 items", _app.Status);
    }

    [Fact]
    public async Task Cancelling_after_the_saved_ones_reports_no_problems()
    {
        await _book.AddAsync(new SavedPassword("*", "wrong"));
        await _app.OpenPathAsync(Fixture("encrypted.7z"));
        Dialogs.Passwords.Enqueue(null);
        await _app.TestCommand.ExecuteAsync(null);
        Assert.Empty(Dialogs.Messages);
        Assert.Equal("Cancelled", _app.Status);
    }

    [Theory]
    [InlineData("encrypted-names.7z")]
    [InlineData("encrypted.zip")]
    public async Task Saves_only_a_password_that_worked(string fixture)
    {
        Dialogs.RememberFor = "encrypted*";
        Dialogs.Passwords.Enqueue("wrong");
        Dialogs.Passwords.Enqueue(Password);
        await _app.OpenPathAsync(Fixture(fixture));
        await _app.TestCommand.ExecuteAsync(null);
        Assert.True(Dialogs.OfferedToRemember);
        Assert.Equal([new SavedPassword("encrypted*", Password)], await _book.ListAsync());
    }

    [Fact]
    public async Task Says_when_a_password_was_not_saved()
    {
        _store.IsLocked = true;
        Dialogs.RememberFor = "*";
        Dialogs.Passwords.Enqueue(Password);
        await _app.OpenPathAsync(Fixture("encrypted-names.7z"));
        Assert.True(_app.HasArchive);
        Assert.Equal("locked", Assert.Single(Dialogs.Messages));
    }

    [Fact]
    public async Task Does_not_offer_to_save_while_it_is_off()
    {
        Settings.SavePasswords = false;
        Dialogs.Passwords.Enqueue(Password);
        await _app.OpenPathAsync(Fixture("encrypted-names.7z"));
        Assert.False(Dialogs.OfferedToRemember);
    }

    [Fact]
    public async Task A_wrong_password_does_not_repeat_questions_about_files()
    {
        await _app.OpenPathAsync(Fixture("encrypted.7z"));
        Dialogs.Extract = new ExtractRequest(Output, OverwriteMode.Skip);
        Dialogs.Passwords.Enqueue(Password);
        await _app.ExtractCommand.ExecuteAsync(null);
        await _app.OpenPathAsync(Fixture("encrypted.7z"));
        await _book.AddAsync(new SavedPassword("*", Password));
        await _book.AddAsync(new SavedPassword("*", "wrong"));

        // One answer for each file. Another question would find the queue empty and fail.
        Array.ForEach(OutputFiles(), _ => Dialogs.OverwriteAnswers.Enqueue(new OverwriteAnswer(OverwriteMode.Overwrite, false)));
        Dialogs.Extract = new ExtractRequest(Output, OverwriteMode.Ask);
        await _app.ExtractCommand.ExecuteAsync(null);
        Assert.Empty(Dialogs.OverwriteAnswers);
        Assert.StartsWith("Extracted 6 items", _app.Status);
    }

    [AvaloniaFact]
    public async Task The_dialog_offers_to_save()
    {
        var owner = new Window();
        owner.Show();
        var dialog = new PasswordDialog("backup-1.7z", previousWasWrong: false, canRemember: true);
        Task<PasswordAnswer?> result = dialog.ShowDialog<PasswordAnswer?>(owner);
        Button ok = dialog.FindControl<Button>("OkButton")!;
        TextBox pattern = dialog.FindControl<TextBox>("PatternBox")!;
        dialog.KeyTextInput("secret");
        Assert.Equal("backup-1.7z", pattern.Text);
        Assert.False(pattern.IsEffectivelyEnabled);
        dialog.FindControl<CheckBox>("RememberBox")!.IsChecked = true;
        pattern.Text = " ";
        Dispatcher.UIThread.RunJobs();
        Assert.False(ok.IsEnabled);
        pattern.Text = "backup-*.7z";
        Dispatcher.UIThread.RunJobs();
        dialog.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Assert.Equal(new PasswordAnswer("secret", "backup-*.7z"), await result);
        owner.Close();
    }

    [AvaloniaFact]
    public async Task The_settings_page_lists_and_adds_passwords()
    {
        await _book.AddAsync(new SavedPassword("a.zip", "one"));
        _store.Reads = 0;
        var dialog = new SettingsDialog(Settings, PluginHost.Load(Path.Combine(Root, "data")), Dialogs, SettingsPage.General, new PasswordBook(Settings, _store));
        dialog.Show();
        Assert.Equal(0, _store.Reads);

        dialog.FindControl<ListBox>("PageList")!.SelectedIndex = (int)SettingsPage.Passwords;
        PasswordsPage page = dialog.FindControl<PasswordsPage>("PasswordView")!;
        await page.Loading;
        PasswordRow row = Assert.Single(Rows());
        Assert.DoesNotContain("one", row.Text);
        row.IsRevealed = true;
        Assert.Equal("one", row.Text);

        page.FindControl<TextBox>("PatternBox")!.Text = "b.zip";
        Button add = page.FindControl<Button>("AddButton")!;
        Assert.False(add.IsEnabled);
        page.FindControl<TextBox>("PasswordBox")!.Text = "two";
        add.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await page.Loading;
        Assert.Equal(["b.zip", "a.zip"], Rows().Select(r => r.Saved.Pattern));
        dialog.Close();

        IEnumerable<PasswordRow> Rows() => page.FindControl<ItemsControl>("PasswordList")!.ItemsSource!.Cast<PasswordRow>();
    }

    [Fact]
    public void Windows_encrypts_the_file()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Needs Windows.");
        if (OperatingSystem.IsWindows())
        {
            string path = Path.Combine(Root, "passwords.dat");
            CheckStore(new ProtectedFileStore(path), () => Assert.DoesNotContain("påssword", File.ReadAllText(path)));
        }
    }

    /// <summary>Uses the real store of the user who runs the tests, so it only runs on request.</summary>
    [Fact]
    public void The_system_store_works()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("PITUZIP_TEST_SECRETS") == "1", "Set PITUZIP_TEST_SECRETS=1 to use the real store.");
        string name = $"PituZip test {Guid.NewGuid():N}";
        if (OperatingSystem.IsMacOS())
        {
            CheckStore(new KeychainStore(name), () => { });
        }
        else if (OperatingSystem.IsLinux())
        {
            CheckStore(new SecretServiceStore(name), () => { });
        }
    }

    private static void CheckStore(ISecretStore store, Action whileStored)
    {
        try
        {
            Assert.Null(store.Read());
            store.Write("first");
            store.Write("påssword " + new string('x', 10_000));
            whileStored();
            Assert.Equal("påssword " + new string('x', 10_000), store.Read());
        }
        finally
        {
            store.Write(null);
        }

        Assert.Null(store.Read());
        store.Write(null);
    }

    private sealed class FakeStore : ISecretStore
    {
        public string Name => "Test";

        public string? Secret { get; set; }

        public bool IsLocked { get; set; }

        public int Reads { get; set; }

        public string? Read()
        {
            Reads++;
            return IsLocked ? throw new SecretStoreException("locked") : Secret;
        }

        public void Write(string? secret) => Secret = IsLocked ? throw new SecretStoreException("locked") : secret;
    }
}