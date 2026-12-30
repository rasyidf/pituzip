using System.Runtime.InteropServices;

using Avalonia.Platform;

namespace SevenZip.App.Services;

/// <summary>Shows the icon of the app in the macOS Dock while it runs without a bundle, as with "dotnet run".</summary>
internal static class DockIcon
{
    private const string ObjectiveC = "/usr/lib/libobjc.dylib";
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
        nint data = Send(GetClass("NSData"), Selector("dataWithBytes:length:"), bytes, bytes.Length);
        nint image = Send(Send(GetClass("NSImage"), Selector("alloc")), Selector("initWithData:"), data);
        if (image == 0)
        {
            return false;
        }

        Send(Send(GetClass("NSApplication"), Selector("sharedApplication")), Selector("setApplicationIconImage:"), image);
        Send(image, Selector("release"));
        return true;
    }

    [DllImport(ObjectiveC, EntryPoint = "objc_getClass")]
    private static extern nint GetClass([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(ObjectiveC, EntryPoint = "sel_registerName")]
    private static extern nint Selector([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern nint Send(nint target, nint selector);

    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern nint Send(nint target, nint selector, nint argument);

    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern nint Send(nint target, nint selector, byte[] bytes, nint length);
}