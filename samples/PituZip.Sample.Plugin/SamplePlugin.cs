using System.Security.Cryptography;

using Avalonia.Controls;

using SevenZip.Engine;
using SevenZip.Plugins;

namespace PituZip.Sample.Plugin;

/// <summary>Registers one of everything a plugin can add.</summary>
public sealed class SamplePlugin : IPituZipPlugin
{
    /// <inheritdoc />
    public void Initialize(IPluginContext context)
    {
        context.AddFormat(new ListingFormat());
        context.AddColumn(new ListColumn("pituzip.sample.path-length", "Path length", i => i.FullPath.Length.ToString())
        {
            SortKey = i => i.FullPath.Length,
            Width = 100,
        });
        context.AddView(new ItemsView("pituzip.sample.large", "Large Files", folder => folder.Descendants().Where(i => i.Size >= 1 << 20)));
        context.AddPanel(new SidePanel("pituzip.sample.count", "Selection", CreatePanel));
        context.AddChecksum(new ChecksumAlgorithm("pituzip.sample.sha384", "SHA-384", SHA384.Create));
    }

    private static TextBlock CreatePanel(IPanelContext context)
    {
        var text = new TextBlock();
        void Update() => text.Text = context.Selection.Count == 0 ? "Nothing selected" : $"{context.Selection.Count} selected";
        context.Changed += (_, _) => Update();
        Update();
        return text;
    }
}

/// <summary>Writes a text file with the names and sizes of the chosen files instead of an archive.</summary>
public sealed class ListingFormat : IOutputFormat
{
    /// <inheritdoc />
    public string Id => "pituzip.sample.listing";

    /// <inheritdoc />
    public string Name => "File list (text)";

    /// <inheritdoc />
    public string Extension => "txt";

    /// <inheritdoc />
    public ControlLevel Level => ControlLevel.Advanced;

    /// <inheritdoc />
    public bool CanOpen => false;

    /// <inheritdoc />
    public OperationSummary Create(OutputJob job)
    {
        using var writer = new StreamWriter(new FileStream(job.Path, job.Overwrite ? FileMode.Create : FileMode.CreateNew));
        foreach (SourceItem item in job.Items)
        {
            job.CancellationToken.ThrowIfCancellationRequested();
            writer.WriteLine($"{item.ArchivePath}\t{item.Size}");
        }

        return new OperationSummary(job.Items.Count, []);
    }
}