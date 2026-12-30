using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace SevenZip.App.Services.Secrets;

/// <summary>A file that Windows encrypts for the user account (DPAPI). The Credential Manager only takes 2.5 KB.</summary>
/// <param name="path">The file.</param>
[SupportedOSPlatform("windows")]
internal sealed class ProtectedFileStore(string path) : ISecretStore
{
    public string Name => "Windows data protection";

    public string? Read()
    {
        try
        {
            return File.Exists(path)
                ? Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser))
                : null;
        }
        catch (Exception e) when (e is CryptographicException or IOException or UnauthorizedAccessException)
        {
            throw new SecretStoreException("Windows could not decrypt the saved passwords. They only work for the user who saved them.", e);
        }
    }

    public void Write(string? secret)
    {
        try
        {
            if (secret is null)
            {
                File.Delete(path);
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temporary = $"{path}.{Environment.ProcessId}.tmp";
            File.WriteAllBytes(temporary, ProtectedData.Protect(Encoding.UTF8.GetBytes(secret), null, DataProtectionScope.CurrentUser));
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception e) when (e is CryptographicException or IOException or UnauthorizedAccessException)
        {
            throw new SecretStoreException("Windows could not save the passwords.", e);
        }
    }
}