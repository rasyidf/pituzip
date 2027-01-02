using CommunityToolkit.Mvvm.Input;

using PituZip.CommandLine;
using PituZip.Engine;

namespace PituZip.App.ViewModels;

// What is known about the program in a self-extracting file. It is never started.
public sealed partial class MainWindowViewModel
{
    private CancellationTokenSource? _inspection;
    private ProgramFacts? _program;

    // The archive that was tested as a whole, with the number of problems.
    private (SevenZipArchive Archive, int Problems)? _tested;

    /// <summary>True if the shown archive is behind a Windows program.</summary>
    public bool IsProgramShown => IsArchiveShown && _archive is { IsBehindProgram: true };

    /// <summary>Which program it is.</summary>
    public string ProgramName => _program is { } facts ? ProgramText.OfProgram(facts) : Tr.Get("program.checking");

    /// <summary>What is between the program and the archive, or null if there is nothing.</summary>
    public string? ProgramBetween => _program is { } facts ? ProgramText.OfDataBetween(facts) : null;

    /// <summary>True if there are instructions for the program that can be read.</summary>
    public bool HasInstructions => _program is { Instructions: not null };

    /// <summary>What the signature says.</summary>
    public string ProgramPublisher => _program is { } facts ? ProgramText.OfSignature(facts) : Tr.Get("program.checking");

    /// <summary>True if the signature does not fit the file.</summary>
    public bool IsSignatureBroken => _program is { Signature: SignatureState.Broken };

    /// <summary>What a test of the whole archive found.</summary>
    public string ProgramArchive => _tested is not { } tested || tested.Archive != _archive ? Tr.Get("program.notTested")
        : tested.Problems == 0 ? Tr.Get("program.passed") : Tr.Count("common.count.problems", tested.Problems);

    /// <summary>True if that test found problems.</summary>
    public bool HasFailedTest => _tested is { Problems: > 0 } tested && tested.Archive == _archive;

    [RelayCommand(CanExecute = nameof(CanWorkOnArchive))]
    private Task TestProgramAsync() => TestAsync(_archive!, [.. _archive!.Entries]);

    [RelayCommand]
    private Task ShowInstructionsAsync() => _program is { Instructions: { } text }
        ? _dialogs.ShowMessageAsync(Tr.Get("program.instructionsTitle"), Tr.Get("program.instructions"),
            text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        : Task.CompletedTask;

    private async Task<bool> TestAsync(SevenZipArchive archive, ArchiveEntry[] entries)
    {
        int problems = 0;
        bool finished = await ProcessAsync(archive, entries, n => Tr.Get("status.busy.testing", n), n => Tr.Get("status.done.tested", n),
            (batch, progress, token) =>
            {
                OperationSummary summary = archive.Test(batch, progress, token);

                // Items with a wrong password are tried again, and only the last time counts.
                problems += summary.Issues.Count(i => i.Status != EntryStatus.WrongPassword);
                return summary;
            },
            n => Tr.Get("status.done.testedOk", n));
        if (finished && entries.Length == archive.Entries.Count && archive.IsBehindProgram)
        {
            // Without the right password, nothing was found out about those items.
            _tested = archive.IsEncrypted && archive.Password is null ? null : (archive, problems + (archive.HasErrors ? 1 : 0));
            OnProgramChanged();
        }

        return finished;
    }

    /// <summary>Finds out about the program of a newly opened archive. That can take a while, as Windows reads the whole file.</summary>
    private async Task InspectProgramAsync(SevenZipArchive archive)
    {
        StopInspecting();
        _program = null;
        OnProgramChanged();
        if (!archive.IsBehindProgram || _batch is not null)
        {
            return;
        }

        try
        {
            CancellationToken token = (_inspection = new CancellationTokenSource()).Token;
            ProgramFacts? facts = await Task.Run(() => archive.InspectProgram(token));
            if (_archive == archive)
            {
                _program = facts;
                OnProgramChanged();
            }
        }
        catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or IOException or UnauthorizedAccessException)
        {
            // It was closed in the meantime, or cannot be read any more, which the next command will say.
        }
    }

    /// <summary>An archive cannot be closed while it is read, and a server can take long.</summary>
    private void StopInspecting()
    {
        _inspection?.Cancel();
        _inspection = null;
    }

    private void OnProgramChanged()
    {
        OnPropertyChanged(nameof(IsProgramShown));
        OnPropertyChanged(nameof(ProgramName));
        OnPropertyChanged(nameof(ProgramBetween));
        OnPropertyChanged(nameof(HasInstructions));
        OnPropertyChanged(nameof(ProgramPublisher));
        OnPropertyChanged(nameof(IsSignatureBroken));
        OnPropertyChanged(nameof(ProgramArchive));
        OnPropertyChanged(nameof(HasFailedTest));
    }
}