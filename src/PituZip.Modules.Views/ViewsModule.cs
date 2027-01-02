using System.Globalization;
using System.Security.Cryptography;

using PituZip.Engine;
using PituZip.Plugins;

namespace PituZip.Modules.Views;

/// <summary>The list columns, list views and checksums that come with the app.</summary>
public sealed class ViewsModule : IPituZipPlugin
{
    /// <inheritdoc />
    public void Initialize(IPluginContext context)
    {
        AddColumns(context);
        context.AddView(new ItemsView("folders", Tr.Get("views.folders"), folder => folder.Items) { HasSeveralFolders = false });
        context.AddView(new ItemsView("flat", Tr.Get("views.allFiles"), folder => folder.Descendants().Where(i => !i.IsDirectory)));

        context.AddChecksum(new ChecksumAlgorithm("crc32", "CRC-32", () => new Crc32()));
        context.AddChecksum(new ChecksumAlgorithm("md5", "MD5", MD5.Create));
        context.AddChecksum(new ChecksumAlgorithm("sha1", "SHA-1", SHA1.Create));
        context.AddChecksum(new ChecksumAlgorithm("sha256", "SHA-256", SHA256.Create));
        context.AddChecksum(new ChecksumAlgorithm("sha512", "SHA-512", SHA512.Create));
    }

    private static void AddColumns(IPluginContext context)
    {
        context.AddColumn(new ListColumn("size", Tr.Get("common.labels.size"), i => FileSize.Format(i.Size)) { SortKey = i => i.Size, Width = 90, IsNumber = true, IsDefault = true });
        context.AddColumn(new ListColumn("packed", Tr.Get("columns.packed"), i => i.IsDirectory ? "" : FileSize.Format(i.Entry?.PackedSize))
        {
            SortKey = i => i.Entry?.PackedSize,
            IsNumber = true,
            Width = 110,
        });
        context.AddColumn(new ListColumn("modified", Tr.Get("common.labels.modified"), i => i.ModifiedUtc?.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) ?? "")
        {
            SortKey = i => i.ModifiedUtc,
            Width = 150,
            IsDefault = true,
        });
        context.AddColumn(new ListColumn("kind", Tr.Get("columns.kind"), i => i.KindText) { IsDefault = true });
        context.AddColumn(new ListColumn("crc", "CRC-32", i => i.IsDirectory ? "" : i.Entry?.Crc?.ToString("X8", CultureInfo.InvariantCulture) ?? "")
        {
            Width = 110,
        });
        context.AddColumn(new ListColumn("method", Tr.Get("common.labels.method"), i => i.IsDirectory ? "" : i.Entry?.Method ?? "") { Width = 130 });
        context.AddColumn(new ListColumn("encrypted", Tr.Get("common.states.encrypted"), i => i.Entry?.IsEncrypted == true ? Tr.Get("common.values.yes") : "") { Width = 110 });
        context.AddColumn(new ListColumn("permissions", Tr.Get("common.labels.permissions"), i => i.Entry?.UnixMode is { } mode ? UnixPermissions.Format(mode) : "") { Width = 120 });
        context.AddColumn(new ListColumn("folder", Tr.Get("columns.folder"), i => i.FolderText) { Width = 180, ShowForSeveralFolders = true });
    }
}