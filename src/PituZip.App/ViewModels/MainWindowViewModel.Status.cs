using System.Globalization;

using PituZip.App.Models;

namespace PituZip.App.ViewModels;

// The status bar: a message on the left, facts about what is shown on the right.
public sealed partial class MainWindowViewModel
{
    /// <summary>The last message, or what the shown folder on disk has.</summary>
    public string StatusText => Status.Length > 0 || !IsDiskShown ? Status : CountItems(Start.Items.Count);

    /// <summary>Selection and size of what is shown, and for an archive its format, compression rate and limits.</summary>
    public IReadOnlyList<string> StatusFacts => IsBusy || !IsExplorer ? [] : [.. FindStatusFacts().OfType<string>()];

    private IEnumerable<string?> FindStatusFacts()
    {
        if (_archive is not { } archive || CurrentFolder is null || !HasArchive)
        {
            IReadOnlyList<DiskItem> selected = Start.SelectedItems;
            long size = selected.Sum(i => i.Size ?? 0);
            yield return selected.Count == 0 ? null
                : selected.All(i => i.IsDirectory) ? Tr.Get("status.facts.selected", selected.Count)
                : Tr.Get("status.facts.selectedWithSize", selected.Count, ArchiveNode.FormatSize(size));
            yield break;
        }

        yield return SelectedItems.Count == 0 ? null
            : Tr.Get("status.facts.selectedWithSize", SelectedItems.Count, ArchiveNode.FormatSize(SelectedItems.Sum(n => n.Size ?? 0)));
        yield return archive.IsStream && !archive.IsSolid && SelectedItems.Sum(n => n.CollectEntries().Sum(x => x.PackedSize ?? 0)) is > 0 and var packed
            ? Tr.Get("status.facts.toFetch", ArchiveNode.FormatSize(packed)) : null;
        yield return archive.Format.Name;
        long unpacked = CurrentFolder.PathFromRoot()[0].Size ?? 0;
        yield return unpacked > 0 && archive.FileSize <= unpacked
            ? Tr.Get("status.facts.ofOriginalSize", ((double)archive.FileSize / unpacked).ToString("P0", CultureInfo.CurrentCulture)) : null;
        yield return EncryptionName is not null || archive.IsEncrypted ? Tr.Get("common.states.encrypted") : null;
        yield return IsEditable ? null : archive.HasErrors ? Tr.Get("common.states.damaged") : Tr.Get("common.states.readOnly");
    }

    private void UpdateStatusFacts()
    {
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(StatusFacts));
    }
}