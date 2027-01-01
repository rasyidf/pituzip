using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PituZip.App.Services;

/// <summary>Moves files to the trash of the system, from where the user can bring them back.</summary>
internal static class Trash
{
    /// <summary>Moves files and folders, and stops at the first that does not work. Nothing is ever deleted instead.</summary>
    /// <param name="paths">Full paths.</param>
    /// <returns>What went wrong, or null.</returns>
    public static string? Move(IReadOnlyList<string> paths)
    {
        foreach (string path in paths)
        {
            string? problem = OperatingSystem.IsMacOS() ? Mac.Move(path) : OperatingSystem.IsWindows() ? Windows.Move(path) : MoveOnLinux(path);

            // Not every system says so if it did nothing.
            if (problem is null && Path.Exists(path))
            {
                problem = string.Empty;
            }

            if (problem is not null)
            {
                return Tr.Get("errors.trash.failed", Path.GetFileName(path), problem).Trim();
            }
        }

        return null;
    }

    /// <summary>With the program that comes with GNOME's libraries, which know the trash of each disk.</summary>
    private static string? MoveOnLinux(string path)
    {
        try
        {
            using Process process = Process.Start(new ProcessStartInfo("gio", ["trash", "--", path]) { RedirectStandardError = true })!;
            string error = process.StandardError.ReadToEnd();
            process.WaitForExit();
            return process.ExitCode == 0 ? null : error.Trim();
        }
        catch (Win32Exception)
        {
            return Tr.Get("errors.trash.noGio");
        }
    }

    private static class Windows
    {
        private const uint Delete = 3;

        // Silent, no confirmation, allow undo, no error window. The last one asks if a file would be deleted for good.
        private const ushort Flags = 0x0004 | 0x0010 | 0x0040 | 0x0400 | 0x4000;

        public static string? Move(string path)
        {
            // A list of names that ends with an empty one.
            nint from = Marshal.StringToHGlobalUni(path + "\0");
            try
            {
                var operation = new Operation { Function = Delete, From = from, Flags = Flags };
                int result = SHFileOperationW(ref operation);
                return result != 0 ? $"(0x{result:X})" : operation.Aborted != 0 ? string.Empty : null;
            }
            finally
            {
                Marshal.FreeHGlobal(from);
            }
        }

        [DllImport("shell32.dll", ExactSpelling = true)]
        private static extern int SHFileOperationW(ref Operation operation);

        // SHFILEOPSTRUCTW on 64-bit Windows.
        [StructLayout(LayoutKind.Sequential)]
        private struct Operation
        {
            public nint Window;
            public uint Function;
            public nint From;
            public nint To;
            public ushort Flags;
            public int Aborted;
            public nint NameMappings;
            public nint ProgressTitle;
        }
    }

    /// <summary>NSFileManager, through the Objective-C runtime.</summary>
    private static class Mac
    {
        private const string Runtime = "/usr/lib/libobjc.dylib";
        private const string Foundation = "/System/Library/Frameworks/Foundation.framework/Foundation";

        public static string? Move(string path)
        {
            NativeLibrary.Load(Foundation);
            nint pool = objc_autoreleasePoolPush();
            nint text = Marshal.StringToCoTaskMemUTF8(path);
            try
            {
                nint name = Send(objc_getClass("NSString"), sel_registerName("stringWithUTF8String:"), text);
                nint url = Send(objc_getClass("NSURL"), sel_registerName("fileURLWithPath:"), name);
                nint manager = Send(objc_getClass("NSFileManager"), sel_registerName("defaultManager"));
                if (TrashItem(manager, sel_registerName("trashItemAtURL:resultingItemURL:error:"), url, 0, out nint error) != 0)
                {
                    return null;
                }

                nint description = error == 0 ? 0 : Send(error, sel_registerName("localizedDescription"));
                return description == 0 ? string.Empty : Marshal.PtrToStringUTF8(Send(description, sel_registerName("UTF8String"))) ?? string.Empty;
            }
            finally
            {
                Marshal.FreeCoTaskMem(text);
                objc_autoreleasePoolPop(pool);
            }
        }

        [DllImport(Runtime)]
        private static extern nint objc_getClass([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

        [DllImport(Runtime)]
        private static extern nint sel_registerName([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

        [DllImport(Runtime)]
        private static extern nint objc_autoreleasePoolPush();

        [DllImport(Runtime)]
        private static extern void objc_autoreleasePoolPop(nint pool);

        [DllImport(Runtime, EntryPoint = "objc_msgSend")]
        private static extern nint Send(nint target, nint selector);

        [DllImport(Runtime, EntryPoint = "objc_msgSend")]
        private static extern nint Send(nint target, nint selector, nint argument);

        [DllImport(Runtime, EntryPoint = "objc_msgSend")]
        private static extern byte TrashItem(nint target, nint selector, nint url, nint resultingUrl, out nint error);
    }
}