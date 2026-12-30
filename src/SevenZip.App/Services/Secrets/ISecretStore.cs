namespace SevenZip.App.Services.Secrets;

/// <summary>Keeps one secret text where the system protects it. All methods can wait for the user to allow it.</summary>
public interface ISecretStore
{
    /// <summary>What users call it, such as "Keychain".</summary>
    string Name { get; }

    /// <summary>Returns the text, or null if there is none.</summary>
    /// <exception cref="SecretStoreException">It is not available, or the user did not allow it.</exception>
    string? Read();

    /// <summary>Stores a text in place of the last one.</summary>
    /// <param name="secret">The text, or null to delete it.</param>
    /// <exception cref="SecretStoreException">It is not available, or the user did not allow it.</exception>
    void Write(string? secret);
}

/// <summary>The password store of the system cannot be used.</summary>
/// <param name="message">What went wrong, for the user.</param>
/// <param name="inner">The cause.</param>
public sealed class SecretStoreException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Finds the password store of the system.</summary>
public static class SystemSecretStore
{
    /// <summary>Creates the one for this system.</summary>
    /// <param name="folder">The app's own folder, for systems that only protect files.</param>
    public static ISecretStore Create(string folder)
    {
        if (OperatingSystem.IsMacOS())
        {
            return new KeychainStore("PituZip");
        }

        return OperatingSystem.IsWindows() ? new ProtectedFileStore(Path.Combine(folder, "passwords.dat")) : new SecretServiceStore("PituZip");
    }
}