using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace SevenZip.App.Services.Integration;

/// <summary>Chooses apps for file types with Launch Services.</summary>
[SupportedOSPlatform("macos")]
internal sealed class MacIntegration : ISystemIntegration
{
    private const string CoreServices = "/System/Library/Frameworks/CoreServices.framework/CoreServices";
    private const uint AllRoles = 0xFFFFFFFF;

    /// <inheritdoc />
    public string? Obstacle => AppContext.BaseDirectory.Contains(".app/Contents/", StringComparison.Ordinal)
        ? null : Tr.Get("integration.obstacles.notInstalled");

    /// <inheritdoc />
    public bool CanSetApps => true;

    /// <inheritdoc />
    public bool HasContextMenu => false;

    /// <inheritdoc />
    public bool IsInContextMenu { get => false; set { } }

    /// <inheritdoc />
    public string OwnId => "dev.rasyid.pituzip";

    /// <inheritdoc />
    public string? UsualId => "com.apple.archiveutility";

    /// <inheritdoc />
    public Task<IReadOnlyList<TypeState>> ReadAsync()
    {
        ObjectiveC.Load("AppKit");
        var states = new List<TypeState>();
        nint workspace = ObjectiveC.Send(ObjectiveC.GetClass("NSWorkspace"), ObjectiveC.Selector("sharedWorkspace"));
        foreach (ArchiveType type in ArchiveType.All)
        {
            nint contentType = FindType(type);
            if (contentType == 0)
            {
                continue;
            }

            nint url = ObjectiveC.Send(workspace, ObjectiveC.Selector("URLForApplicationToOpenContentType:"), contentType);
            string? path = url == 0 ? null : ObjectiveC.FromString(ObjectiveC.Send(url, ObjectiveC.Selector("path")));
            nint bundle = url == 0 ? 0 : ObjectiveC.Send(ObjectiveC.GetClass("NSBundle"), ObjectiveC.Selector("bundleWithURL:"), url);
            string? id = bundle == 0 ? null : ObjectiveC.FromString(ObjectiveC.Send(bundle, ObjectiveC.Selector("bundleIdentifier")));
            states.Add(new TypeState(type, Path.GetFileNameWithoutExtension(path), id, string.Equals(id, OwnId, StringComparison.OrdinalIgnoreCase)));
        }

        return Task.FromResult<IReadOnlyList<TypeState>>(states);
    }

    /// <inheritdoc />
    public Task<bool> SetAppAsync(ArchiveType type, string id)
    {
        nint contentType = FindType(type);
        return Task.FromResult(contentType != 0 && LSSetDefaultRoleHandlerForContentType(
            ObjectiveC.Send(contentType, ObjectiveC.Selector("identifier")), AllRoles, ObjectiveC.ToString(id)) == 0);
    }

    /// <inheritdoc />
    public void OpenSystemSettings() { }

    /// <summary>The type the system has for an extension, or 0. It makes up one for those it does not know.</summary>
    private static nint FindType(ArchiveType type)
    {
        ObjectiveC.Load("UniformTypeIdentifiers");
        nint found = ObjectiveC.Send(ObjectiveC.GetClass("UTType"), ObjectiveC.Selector("typeWithFilenameExtension:"), ObjectiveC.ToString(type.Extension));
        return found == 0 || ObjectiveC.FromString(ObjectiveC.Send(found, ObjectiveC.Selector("identifier")))?.StartsWith("dyn.", StringComparison.Ordinal) != false
            ? 0 : found;
    }

    [DllImport(CoreServices)]
    private static extern int LSSetDefaultRoleHandlerForContentType(nint contentType, uint role, nint handler);
}