using SevenZip.Engine;
using SevenZip.Plugins;

namespace SevenZip.Modules.Formats;

/// <summary>A tar archive in a compressed file, such as tar.gz. Written in two steps, with a temporary tar beside the result.</summary>
/// <param name="outer">The format that compresses it. Its name is used for both.</param>
internal sealed class CompressedTarFormat(EngineFormat outer) : IOutputFormat
{
    public string Id => Extension;

    public string Name => outer.Name;

    public string Extension => "tar." + outer.Extension;

    public ControlLevel Level => outer.Level;

    public FormatOptions Options => outer.Options;

    public bool Compresses => true;

    public IReadOnlyList<CompressionMethod> Methods => outer.Methods;

    public bool UsesDictionary(CompressionMethod method) => outer.UsesDictionary(method);

    public IReadOnlyList<int> WordSizes(CompressionMethod method) => outer.WordSizes(method);

    public MemoryEstimate? EstimateMemory(CompressionSettings settings) => outer.EstimateMemory(settings);

    public OperationSummary Create(OutputJob job)
    {
        string temporary = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(job.Path))!, $".{Guid.NewGuid():N}.7zpart.tar");
        try
        {
            ArchiveFormat tar = job.Library.Formats.Single(f => f.Name == "tar");
            OperationSummary packed = job.Library.Create(temporary, job.Items, new CreateOptions(tar), progress: Half(job.Progress, second: false),
                cancellationToken: job.CancellationToken);

            string name = Path.GetFileName(job.Path);
            string inner = name.EndsWith("." + Extension, StringComparison.OrdinalIgnoreCase) ? name[..^(outer.Extension.Length + 1)] : name + ".tar";
            var file = new FileInfo(temporary);
            var item = new SourceItem(inner, temporary, IsDirectory: false, file.Length, file.LastWriteTimeUtc, FileAttributes.Normal, null);
            outer.Create(job with { Items = [item], Progress = Half(job.Progress, second: true) });
            return packed;
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static HalfProgress? Half(IProgress<OperationProgress>? progress, bool second) => progress is null ? null : new HalfProgress(progress, second);

    /// <summary>Shows two steps as one, each taking half of the bar.</summary>
    private sealed class HalfProgress(IProgress<OperationProgress> progress, bool second) : IProgress<OperationProgress>
    {
        public void Report(OperationProgress value) => progress.Report(value.Total == 0
            ? value
            : value with { Completed = Math.Min(value.Completed, value.Total) + (second ? value.Total : 0), Total = value.Total * 2 });
    }
}