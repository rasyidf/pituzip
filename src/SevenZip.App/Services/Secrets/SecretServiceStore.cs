using System.Runtime.InteropServices;

namespace SevenZip.App.Services.Secrets;

/// <summary>An item in the keyring of the Linux desktop, through libsecret. GNOME Keyring and KWallet understand it.</summary>
/// <param name="application">Identifies the item.</param>
internal sealed class SecretServiceStore(string application) : ISecretStore
{
    private const string Secret = "libsecret-1.so.0";
    private const string Glib = "libglib-2.0.so.0";

    // SecretSchema: a name, flags, 32 attributes of a name and a type, and reserved fields.
    private const int SchemaSize = 16 + 32 * 16 + 8 + 7 * 8;
    private const int FirstAttribute = 16;

    public string Name => "Keyring";

    public string? Read() => Run((schema, attributes) =>
    {
        nint found = secret_password_lookupv_sync(schema, attributes, 0, out nint error);
        Check(error);
        if (found == 0)
        {
            return null;
        }

        string? text = Marshal.PtrToStringUTF8(found);
        secret_password_free(found);
        return text;
    });

    public void Write(string? secret) => Run((schema, attributes) =>
    {
        nint error;
        if (secret is null)
        {
            secret_password_clearv_sync(schema, attributes, 0, out error);
        }
        else
        {
            secret_password_storev_sync(schema, attributes, null, "PituZip archive passwords", secret, 0, out error);
        }

        Check(error);
        return null;
    });

    /// <summary>Calls libsecret with what identifies the item.</summary>
    private string? Run(Func<nint, nint, string?> call)
    {
        nint schema = 0;
        nint table = 0;
        nint name = Marshal.StringToCoTaskMemUTF8("dev.rasyid.pituzip");
        nint key = Marshal.StringToCoTaskMemUTF8("application");
        nint value = Marshal.StringToCoTaskMemUTF8(application);
        try
        {
            nint glib = NativeLibrary.Load(Glib);
            table = g_hash_table_new(NativeLibrary.GetExport(glib, "g_str_hash"), NativeLibrary.GetExport(glib, "g_str_equal"));
            g_hash_table_insert(table, key, value);
            schema = Marshal.AllocHGlobal(SchemaSize);
            Marshal.Copy(new byte[SchemaSize], 0, schema, SchemaSize);
            Marshal.WriteIntPtr(schema, name);
            Marshal.WriteIntPtr(schema, FirstAttribute, key);
            return call(schema, table);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            throw new SecretStoreException("Saving passwords needs libsecret and a keyring, such as GNOME Keyring or KWallet.", e);
        }
        finally
        {
            if (table != 0)
            {
                g_hash_table_unref(table);
            }

            Marshal.FreeHGlobal(schema);
            Marshal.FreeCoTaskMem(name);
            Marshal.FreeCoTaskMem(key);
            Marshal.FreeCoTaskMem(value);
        }
    }

    private static void Check(nint error)
    {
        if (error != 0)
        {
            // GError: two numbers of 4 bytes, then the message.
            string? message = Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(error, 8));
            g_error_free(error);
            throw new SecretStoreException($"The keyring cannot be used: {message}");
        }
    }

    [DllImport(Secret)]
    private static extern nint secret_password_lookupv_sync(nint schema, nint attributes, nint cancellable, out nint error);

    [DllImport(Secret)]
    private static extern int secret_password_clearv_sync(nint schema, nint attributes, nint cancellable, out nint error);

    [DllImport(Secret)]
    private static extern int secret_password_storev_sync(nint schema, nint attributes, [MarshalAs(UnmanagedType.LPUTF8Str)] string? collection,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string label, [MarshalAs(UnmanagedType.LPUTF8Str)] string password, nint cancellable, out nint error);

    [DllImport(Secret)]
    private static extern void secret_password_free(nint password);

    [DllImport(Glib)]
    private static extern nint g_hash_table_new(nint hash, nint equal);

    [DllImport(Glib)]
    private static extern void g_hash_table_insert(nint table, nint key, nint value);

    [DllImport(Glib)]
    private static extern void g_hash_table_unref(nint table);

    [DllImport(Glib)]
    private static extern void g_error_free(nint error);
}