using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace SevenZip.App.Services;

/// <summary>Calls to the system frameworks of macOS. Use it on the main thread, which releases temporary objects by itself.</summary>
[SupportedOSPlatform("macos")]
internal static class ObjectiveC
{
    private const string Library = "/usr/lib/libobjc.dylib";

    /// <summary>Loads a framework, so that its classes can be found.</summary>
    public static void Load(string framework) => NativeLibrary.Load($"/System/Library/Frameworks/{framework}.framework/{framework}");

    /// <summary>Creates a string that the system releases later.</summary>
    public static nint ToString(string text) => Send(GetClass("NSString"), Selector("stringWithUTF8String:"), text);

    /// <summary>Reads a string, or null if there is none.</summary>
    public static string? FromString(nint text) => text == 0 ? null : Marshal.PtrToStringUTF8(Send(text, Selector("UTF8String")));

    /// <summary>Reads the items of an array.</summary>
    public static IEnumerable<nint> Items(nint array)
    {
        nint count = array == 0 ? 0 : Send(array, Selector("count"));
        for (nint i = 0; i < count; i++)
        {
            yield return Send(array, Selector("objectAtIndex:"), i);
        }
    }

    [DllImport(Library, EntryPoint = "objc_getClass")]
    public static extern nint GetClass([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(Library, EntryPoint = "sel_registerName")]
    public static extern nint Selector([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(Library, EntryPoint = "objc_msgSend")]
    public static extern nint Send(nint target, nint selector);

    [DllImport(Library, EntryPoint = "objc_msgSend")]
    public static extern nint Send(nint target, nint selector, nint argument);

    [DllImport(Library, EntryPoint = "objc_msgSend")]
    public static extern nint Send(nint target, nint selector, nint first, nint second);

    [DllImport(Library, EntryPoint = "objc_msgSend")]
    private static extern nint Send(nint target, nint selector, [MarshalAs(UnmanagedType.LPUTF8Str)] string text);

    [DllImport(Library, EntryPoint = "objc_msgSend")]
    public static extern nint Send(nint target, nint selector, byte[] bytes, nint length);
}