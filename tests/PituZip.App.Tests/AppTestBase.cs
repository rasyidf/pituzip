using System.IO.Compression;

using PituZip.App.Models;
using PituZip.App.Services;
using PituZip.App.ViewModels;
using PituZip.Engine;

namespace PituZip.App.Tests;

/// <summary>Answers dialogs from the test and records what was shown.</summary>
public sealed class FakeDialogs : IDialogService
{
    public string? ArchiveToPick { get; set; }

    public ExtractRequest? Extract { get; set; }

    public Queue<string?> Passwords { get; } = new();

    public List<bool> PasswordPrompts { get; } = [];

    public List<string> Messages { get; } = [];

    public IReadOnlyList<string> LastDetails { get; private set; } = [];

    public string? SuggestedDestination { get; private set; }

    public Task<string?> PickArchiveAsync() => Task.FromResult(ArchiveToPick);

    public string[] PathsToPick { get; set; } = [];

    public CompressRequest? Compress { get; set; }

    public string? SuggestedArchive { get; private set; }

    public string? NewName { get; set; }

    public bool Confirm { get; set; } = true;

    public List<string> Confirmations { get; } = [];

    public Task<IReadOnlyList<string>> PickFilesAsync() => Task.FromResult<IReadOnlyList<string>>(PathsToPick);

    public Task<IReadOnlyList<string>> PickFoldersAsync() => Task.FromResult<IReadOnlyList<string>>(PathsToPick);

    public Task<CompressRequest?> AskCompressAsync(string suggestedPath, string itemsText, string? singleFile, CompressPreset? preset = null)
    {
        SuggestedArchive = suggestedPath;
        UsedPreset = preset;
        return Task.FromResult(Compress);
    }

    public CompressPreset? UsedPreset { get; private set; }

    /// <summary>The answer to the convert dialog, for the suggested path without an extension.</summary>
    public Func<string, CompressRequest?>? Convert { get; set; }

    public IReadOnlyList<string> OfferedToConvert { get; private set; } = [];

    public Task<CompressRequest?> AskConvertAsync(IReadOnlyList<string> archives, string suggestedPath)
    {
        OfferedToConvert = archives;
        return Task.FromResult(Convert?.Invoke(suggestedPath));
    }

    public string? Comment { get; set; }

    public string? OldComment { get; private set; }

    public Task<string?> AskCommentAsync(string current)
    {
        OldComment = current;
        return Task.FromResult(Comment);
    }

    /// <summary>What is wrong with the trash, or null if it works.</summary>
    public string? TrashProblem { get; set; }

    public List<string> Trashed { get; } = [];

    /// <summary>Deletes the files, so that their names are free as with a real trash.</summary>
    public Task<string?> MoveToTrashAsync(IReadOnlyList<string> paths)
    {
        if (TrashProblem is not null)
        {
            return Task.FromResult<string?>(TrashProblem);
        }

        foreach (string path in paths)
        {
            Trashed.Add(path);
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
            else
            {
                File.Delete(path);
            }
        }

        return Task.FromResult<string?>(null);
    }

    public List<string> Revealed { get; } = [];

    public string? Copied { get; private set; }

    public Task RevealAsync(string path) => OpenFolderAsync(path);

    public Task OpenFolderAsync(string path)
    {
        Revealed.Add(path);
        return Task.CompletedTask;
    }

    public List<string> OpenedFiles { get; } = [];

    public Task OpenFileAsync(string path)
    {
        OpenedFiles.Add(path);
        return Task.CompletedTask;
    }

    public Task CopyTextAsync(string text)
    {
        Copied = text;
        return Task.CompletedTask;
    }

    public IReadOnlyList<string> CopiedFiles { get; set; } = [];

    public Task CopyFilesAsync(IReadOnlyList<string> paths)
    {
        CopiedFiles = paths;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<string>> GetCopiedFilesAsync() => Task.FromResult(CopiedFiles);

    public FilePreview? Preview { get; private set; }

    /// <summary>Whether the user goes on to the usual app from the preview.</summary>
    public bool OpenFromPreview { get; set; }

    public ItemProperties? Properties { get; private set; }

    public Task ShowPropertiesAsync(ItemProperties properties)
    {
        Properties = properties;
        return Task.CompletedTask;
    }

    public ChecksumTable? Checksums { get; private set; }

    public Task ShowChecksumsAsync(string title, ChecksumTable checksums)
    {
        Checksums = checksums;
        return Task.CompletedTask;
    }

    /// <summary>What the user does in the preview, before the window closes.</summary>
    public Func<PreviewSession, Task<PreviewAnswer?>>? UsePreview { get; set; }

    public Task<PreviewAnswer?> ShowPreviewAsync(PreviewSession session)
    {
        Preview = session.First;
        return UsePreview?.Invoke(session) ?? Task.FromResult(OpenFromPreview ? new PreviewAnswer(session.Index, UseDefaultApp: true) : null);
    }

    public List<(string Path, SystemApp? App)> OpenedWith { get; } = [];

    public Task OpenFileWithAsync(string path, SystemApp? app)
    {
        OpenedWith.Add((path, app));
        return Task.CompletedTask;
    }

    public SizeAnalysis? Analysis { get; private set; }

    public Task ShowAnalysisAsync(SizeAnalysis analysis)
    {
        Analysis = analysis;
        return Task.CompletedTask;
    }

    public string? Link { get; set; }

    public Task<string?> AskLinkAsync() => Task.FromResult(Link);

    public Task<string?> AskNameAsync(string currentName) => Task.FromResult(NewName);

    public Task<bool> ConfirmAsync(string title, string message, string action, bool isDestructive = false)
    {
        Confirmations.Add(message);
        return Task.FromResult(Confirm);
    }

    public Task<ExtractRequest?> AskExtractAsync(string suggestedDestination, string itemsText, bool needsPassword, bool fromLink = false)
    {
        OfferedPassword = needsPassword;
        ExtractedFromLink = fromLink;
        SuggestedDestination = suggestedDestination;
        return Task.FromResult(Extract);
    }

    public bool OfferedPassword { get; private set; }

    public bool ExtractedFromLink { get; private set; }

    public Queue<OverwriteAnswer?> OverwriteAnswers { get; } = new();

    public Task<OverwriteAnswer?> AskOverwriteAsync(OverwriteQuestion question) => Task.FromResult(OverwriteAnswers.Dequeue());

    public SettingsPage? ShownSettings { get; private set; }

    public Task ShowSettingsAsync(SettingsPage page)
    {
        ShownSettings = page;
        return Task.CompletedTask;
    }

    public string? RememberFor { get; set; }

    public bool OfferedToRemember { get; private set; }

    public Task<PasswordAnswer?> AskPasswordAsync(string archiveName, bool previousWasWrong, bool canRemember)
    {
        PasswordPrompts.Add(previousWasWrong);
        OfferedToRemember = canRemember;
        return Task.FromResult(Passwords.Dequeue() is { } password ? new PasswordAnswer(password, RememberFor) : null);
    }

    /// <summary>The answer when the whole files of a damaged archive can be saved.</summary>
    public bool Rescue { get; set; }

    public int RescueOffers { get; private set; }

    public Task<bool> ShowDamageAsync(string title, string message, IReadOnlyList<string> details)
    {
        RescueOffers++;
        ShowMessageAsync(title, message, details);
        return Task.FromResult(Rescue);
    }

    public Task ShowMessageAsync(string title, string message, IReadOnlyList<string>? details = null)
    {
        Messages.Add(message);
        LastDetails = details ?? [];
        return Task.CompletedTask;
    }
}

/// <summary>Gives each test a temporary folder and a view model with fake dialogs.</summary>
public abstract class AppTestBase : IDisposable
{
    protected const string Password = "test-password";

    protected static readonly Lazy<SevenZipLibrary> Library = new(() => SevenZipLibrary.Load());

    protected AppTestBase()
    {
        Home = Directory.CreateDirectory(Path.Combine(Root, "home")).FullName;
        Settings = new AppSettings(SettingsPath);
        Start = CreateStartPage();
        ViewModel = new MainWindowViewModel(Dialogs, Library, Start, Settings);
    }

    protected string Home { get; }

    protected StartPageViewModel Start { get; }

    protected AppSettings Settings { get; }

    protected string SettingsPath => Path.Combine(Root, "settings", "settings.json");

    protected string RecentPath => Path.Combine(Root, "settings", "recent.json");

    protected StartPageViewModel CreateStartPage() => new(new RecentFiles(RecentPath), Settings, Home);

    protected string Root { get; } = Directory.CreateTempSubdirectory("sevenzip-app-tests-").FullName;

    protected string Output => Path.Combine(Root, "out");

    protected FakeDialogs Dialogs { get; } = new();

    protected MainWindowViewModel ViewModel { get; }

    protected static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    protected string CreateZip(string name, params (string Path, byte[] Content)[] items)
    {
        string path = Path.Combine(Root, name);
        using ZipArchive zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach ((string itemPath, byte[] content) in items)
        {
            using Stream stream = zip.CreateEntry(itemPath, CompressionLevel.NoCompression).Open();
            stream.Write(content);
        }

        return path;
    }

    protected string[] OutputFiles() => Directory.Exists(Output)
        ? [.. Directory.EnumerateFiles(Output, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(Output, f).Replace('\\', '/')).Order(StringComparer.Ordinal)]
        : [];

    public virtual void Dispose()
    {
        ViewModel.Dispose();
        Directory.Delete(Root, recursive: true);
        GC.SuppressFinalize(this);
    }
}