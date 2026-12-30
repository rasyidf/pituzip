using Avalonia.Platform;

namespace SevenZip.App.Services;

/// <summary>Shows the icon of the app in the macOS Dock while it runs without a bundle, as with "dotnet run".</summary>
internal static class DockIcon
{
    private static readonly Uri Icon = new("avares://SevenZip.App/Assets/AppIcon.icns");

    /// <summary>Sets the icon if this is needed and the build has it. Call it on the main thread, after the app has started.</summary>
    /// <returns>True if the icon was set.</returns>
    public static bool Apply()
    {
        if (!OperatingSystem.IsMacOS() || AppContext.BaseDirectory.Contains(".app/Contents/", StringComparison.Ordinal) || !AssetLoader.Exists(Icon))
        {
            return false;
        }

        using Stream stream = AssetLoader.Open(Icon);
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);

        // The data is copied, and the app keeps the image.
        nint data = ObjectiveC.Send(ObjectiveC.GetClass("NSData"), ObjectiveC.Selector("dataWithBytes:length:"), bytes, bytes.Length);
        nint image = ObjectiveC.Send(ObjectiveC.Send(ObjectiveC.GetClass("NSImage"), ObjectiveC.Selector("alloc")), ObjectiveC.Selector("initWithData:"), data);
        if (image == 0)
        {
            return false;
        }

        ObjectiveC.Send(ObjectiveC.Send(ObjectiveC.GetClass("NSApplication"), ObjectiveC.Selector("sharedApplication")), ObjectiveC.Selector("setApplicationIconImage:"), image);
        ObjectiveC.Send(image, ObjectiveC.Selector("release"));
        return true;
    }
}