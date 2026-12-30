using SevenZip.Engine;
using SevenZip.Plugins;

namespace SevenZip.Modules.Formats;

/// <summary>The output formats that come with the app.</summary>
public sealed class FormatsModule : IPituZipPlugin
{
    private const FormatOptions Common = FormatOptions.Volumes | FormatOptions.Parameters;

    /// <inheritdoc />
    public void Initialize(IPluginContext context)
    {
        context.AddFormat(new EngineFormat("7z", "7z", "7z (smallest)")
        {
            Options = Common | FormatOptions.EncryptNames | FormatOptions.Solid | FormatOptions.Threads,
        });
        context.AddFormat(new EngineFormat("zip", "zip", "zip (opens everywhere)")
        {
            Options = Common | FormatOptions.Threads,
        });
        context.AddFormat(new EngineFormat("tar", "tar", "tar (no compression)") { Options = Common });
        context.AddFormat(new CompressedTarFormat(new EngineFormat("gzip", "gz", "tar.gz (common on Linux)") { Options = Common }));
        context.AddFormat(new CompressedTarFormat(new EngineFormat("xz", "xz", "tar.xz (small, for Linux)")
        {
            Options = Common | FormatOptions.Threads,
            Level = ControlLevel.Advanced,
        }));
        context.AddFormat(new CompressedTarFormat(new EngineFormat("bzip2", "bz2", "tar.bz2")
        {
            Options = Common | FormatOptions.Threads,
            Level = ControlLevel.Advanced,
        }));
        context.AddFormat(new EngineFormat("gzip", "gz", "gz (one file)") { Options = Common, Level = ControlLevel.Advanced });
        context.AddFormat(new EngineFormat("xz", "xz", "xz (one file)") { Options = Common | FormatOptions.Threads, Level = ControlLevel.Advanced });
        context.AddFormat(new EngineFormat("bzip2", "bz2", "bz2 (one file)") { Options = Common | FormatOptions.Threads, Level = ControlLevel.Advanced });
        context.AddFormat(new EngineFormat("wim", "wim", "wim (Windows images)") { Options = Common, Level = ControlLevel.Professional });
    }
}