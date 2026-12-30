using SevenZip.Engine;
using SevenZip.Plugins;

namespace SevenZip.Modules.Formats;

/// <summary>A format the 7-Zip engine writes directly.</summary>
/// <param name="engineName">The engine's name for it.</param>
/// <param name="extension">File extension, also used as id.</param>
/// <param name="name">Name for display.</param>
internal sealed class EngineFormat(string engineName, string extension, string name) : IOutputFormat
{
    private readonly FormatProfile _profile = FormatProfile.Find(engineName)
        ?? throw new ArgumentException(Tr.Get("errors.engine.formatNotWritable", engineName), nameof(engineName));

    public string Id => extension;

    public string Name => name;

    public string Extension => extension;

    public ControlLevel Level { get; init; }

    public bool HoldsOneFile => _profile.HoldsOneFile;

    public FormatOptions Options { get; init; }

    public bool Compresses => _profile.Compresses;

    public IReadOnlyList<CompressionMethod> Methods => _profile.Methods;

    public bool UsesDictionary(CompressionMethod method) => _profile.UsesDictionary(method);

    public IReadOnlyList<int> WordSizes(CompressionMethod method) => _profile.WordSizes(method);

    public IReadOnlyList<EncryptionMethod> Encryptions => _profile.Encryptions;

    public string? CheckPassword(string password) => _profile.CheckPassword(password);

    public MemoryEstimate? EstimateMemory(CompressionSettings settings) => MemoryEstimate.For(_profile, settings);

    public OperationSummary Create(OutputJob job)
    {
        ArchiveFormat format = job.Library.Formats.Single(f => f.Name == engineName);
        return job.Library.Create(job.Path, job.Items, new CreateOptions(format, job.Settings), job.Overwrite, job.Progress, job.CancellationToken);
    }
}