using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace SevenZip.App.Services.Secrets;

/// <summary>An item in the login keychain of macOS.</summary>
/// <param name="service">Name of the item. The user sees it in Keychain Access.</param>
[SupportedOSPlatform("macos")]
internal sealed class KeychainStore(string service) : ISecretStore
{
    private const string Security = "/System/Library/Frameworks/Security.framework/Security";
    private const string Foundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const uint Utf8 = 0x08000100;
    private const int Success = 0;
    private const int NotFound = -25300;
    private const int Cancelled = -128;
    private const int Denied = -25293;

    private static readonly nint SecurityLibrary = NativeLibrary.Load(Security);
    private static readonly nint FoundationLibrary = NativeLibrary.Load(Foundation);

    public string Name => Tr.Get("passwords.stores.keychain");

    public string? Read()
    {
        using var item = new Values();
        Describe(item);
        item.Add("kSecReturnData", Constant(FoundationLibrary, "kCFBooleanTrue"));
        item.Add("kSecMatchLimit", Constant(SecurityLibrary, "kSecMatchLimitOne"));
        int status = SecItemCopyMatching(item.ToDictionary(), out nint data);
        if (status == NotFound)
        {
            return null;
        }

        Check(status);
        try
        {
            var bytes = new byte[CFDataGetLength(data)];
            Marshal.Copy(CFDataGetBytePtr(data), bytes, 0, bytes.Length);
            return Encoding.UTF8.GetString(bytes);
        }
        finally
        {
            CFRelease(data);
        }
    }

    public void Write(string? secret)
    {
        using var item = new Values();
        Describe(item);
        if (secret is null)
        {
            int deleted = SecItemDelete(item.ToDictionary());
            Check(deleted == NotFound ? Success : deleted);
            return;
        }

        byte[] bytes = Encoding.UTF8.GetBytes(secret);
        using var change = new Values();
        change.Add("kSecValueData", change.Own(CFDataCreate(0, bytes, bytes.Length)));
        int status = SecItemUpdate(item.ToDictionary(), change.ToDictionary());
        if (status == NotFound)
        {
            item.Add("kSecValueData", item.Own(CFDataCreate(0, bytes, bytes.Length)));
            status = SecItemAdd(item.ToDictionary(), 0);
        }

        Check(status);
    }

    private void Describe(Values item)
    {
        item.Add("kSecClass", Constant(SecurityLibrary, "kSecClassGenericPassword"));
        item.Add("kSecAttrService", item.Own(CFStringCreateWithCString(0, service, Utf8)));
        item.Add("kSecAttrAccount", item.Own(CFStringCreateWithCString(0, "Archive passwords", Utf8)));
    }

    private static void Check(int status)
    {
        if (status != Success)
        {
            throw new SecretStoreException(status is Cancelled or Denied
                ? Tr.Get("passwords.errors.keychainDenied")
                : Tr.Get("passwords.errors.keychain", status));
        }
    }

    private static nint Constant(nint library, string name) => Marshal.ReadIntPtr(NativeLibrary.GetExport(library, name));

    [DllImport(Security)]
    private static extern int SecItemCopyMatching(nint query, out nint result);

    [DllImport(Security)]
    private static extern int SecItemAdd(nint attributes, nint result);

    [DllImport(Security)]
    private static extern int SecItemUpdate(nint query, nint attributes);

    [DllImport(Security)]
    private static extern int SecItemDelete(nint query);

    [DllImport(Foundation)]
    private static extern nint CFStringCreateWithCString(nint allocator, [MarshalAs(UnmanagedType.LPUTF8Str)] string text, uint encoding);

    [DllImport(Foundation)]
    private static extern nint CFDataCreate(nint allocator, byte[] bytes, nint length);

    [DllImport(Foundation)]
    private static extern nint CFDataGetLength(nint data);

    [DllImport(Foundation)]
    private static extern nint CFDataGetBytePtr(nint data);

    [DllImport(Foundation)]
    private static extern nint CFDictionaryCreate(nint allocator, nint[] keys, nint[] values, nint count, nint keyCallbacks, nint valueCallbacks);

    [DllImport(Foundation)]
    private static extern void CFRelease(nint value);

    /// <summary>Collects the parts of a dictionary for the Keychain, and releases them.</summary>
    private sealed class Values : IDisposable
    {
        private readonly List<nint> _keys = [];
        private readonly List<nint> _values = [];
        private readonly List<nint> _owned = [];

        public void Add(string key, nint value)
        {
            _keys.Add(Constant(SecurityLibrary, key));
            _values.Add(value);
        }

        public nint Own(nint value)
        {
            _owned.Add(value);
            return value;
        }

        public nint ToDictionary() => Own(CFDictionaryCreate(0, [.. _keys], [.. _values], _keys.Count,
            NativeLibrary.GetExport(FoundationLibrary, "kCFTypeDictionaryKeyCallBacks"),
            NativeLibrary.GetExport(FoundationLibrary, "kCFTypeDictionaryValueCallBacks")));

        public void Dispose() => _owned.ForEach(CFRelease);
    }
}