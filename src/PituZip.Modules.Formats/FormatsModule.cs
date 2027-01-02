using PituZip.Engine;
using PituZip.Plugins;

namespace PituZip.Modules.Formats;

/// <summary>The output formats that come with the app.</summary>
public sealed class FormatsModule : IPituZipPlugin
{
    private const FormatOptions Common = FormatOptions.Volumes | FormatOptions.Parameters;

    /// <inheritdoc />
    public void Initialize(IPluginContext context)
    {
        // Only if this copy of the app came with the program for it.
        FormatOptions selfExtracting = SelfExtractor.ModulePath is null ? FormatOptions.None : FormatOptions.SelfExtracting;
        context.AddFormat(new EngineFormat("7z", "7z", Tr.Get("formats.sevenZip"))
        {
            Options = Common | FormatOptions.EncryptNames | FormatOptions.Solid | FormatOptions.Threads | FormatOptions.Update | selfExtracting,
        });
        context.AddFormat(new EngineFormat("zip", "zip", Tr.Get("formats.zip"))
        {
            Options = Common | FormatOptions.Threads | FormatOptions.Update | FormatOptions.Comment,
        });
        context.AddFormat(new EngineFormat("tar", "tar", Tr.Get("formats.tar")) { Options = Common | FormatOptions.Update });
        context.AddFormat(new CompressedTarFormat(new EngineFormat("gzip", "gz", Tr.Get("formats.tarGz")) { Options = Common }));
        context.AddFormat(new CompressedTarFormat(new EngineFormat("xz", "xz", Tr.Get("formats.tarXz"))
        {
            Options = Common | FormatOptions.Threads,
            Level = ControlLevel.Advanced,
        }));
        context.AddFormat(new CompressedTarFormat(new EngineFormat("bzip2", "bz2", "tar.bz2")
        {
            Options = Common | FormatOptions.Threads,
            Level = ControlLevel.Advanced,
        }));
        context.AddFormat(new CompressedTarFormat(new ZstdFormat(Tr.Get("formats.tarZst"))));
        context.AddFormat(new EngineFormat("gzip", "gz", Tr.Get("formats.gz")) { Options = Common, Level = ControlLevel.Advanced });
        context.AddFormat(new EngineFormat("xz", "xz", Tr.Get("formats.xz")) { Options = Common | FormatOptions.Threads, Level = ControlLevel.Advanced });
        context.AddFormat(new ZstdFormat(Tr.Get("formats.zst")));
        context.AddFormat(new EngineFormat("bzip2", "bz2", Tr.Get("formats.bz2")) { Options = Common | FormatOptions.Threads, Level = ControlLevel.Advanced });
        context.AddFormat(new EngineFormat("wim", "wim", Tr.Get("formats.wim")) { Options = Common, Level = ControlLevel.Professional });
    }
}