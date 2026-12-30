using System.Globalization;

using SevenZip.App.Models;

namespace SevenZip.App.ViewModels;

// The status bar: a message on the left, facts about what is shown on the right.
public sealed partial class MainWindowViewModel
{
    /// <summary>The last message, or what the shown folder on disk has.</summary>
    public string StatusText => Status.Length > 0 || !IsDiskShown ? Status : $"{Count(Start.Items.Count, "item")}";

    /// <summary>Selection and size of what is shown, and for an archive its format, compression rate and limits.</summary>
    public IReadOnlyList<string> StatusFacts => IsBusy || !IsExplorer ? [] : [.. FindStatusFacts().OfType<string>()];

    private IEnumerable<string?> FindStatusFacts()
    {
        if (_archive is not { } archive || CurrentFolder is null || !HasArchive)
        {
            IReadOnlyList<DiskItem> selected = Start.SelectedItems;
            long size = selected.Sum(i => i.Size ?? 0);
            yield return selected.Count == 0 ? null
                : $"{selected.Count} selected{(selected.All(i => i.IsDirectory) ? "" : $", {ArchiveNode.FormatSize(size)}")}";
            yield break;
        }

        yield return SelectedItems.Count == 0 ? null
            : $"{SelectedItems.Count} selected, {ArchiveNode.FormatSize(SelectedItems.Sum(n => n.Size ?? 0))}";
        yield return archive.Format.Name;
        long unpacked = CurrentFolder.PathFromRoot()[0].Size ?? 0;
        yield return unpacked > 0 && archive.FileSize <= unpacked
            ? $"{((double)archive.FileSize / unpacked).ToString("P0", CultureInfo.CurrentCulture)} of the original size" : null;
        yield return EncryptionName is not null || archive.IsEncrypted ? "Encrypted" : null;
        yield return IsEditable ? null : archive.HasErrors ? "Damaged" : "Read-only";
    }

    private void UpdateStatusFacts()
    {
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(StatusFacts));
    }
}