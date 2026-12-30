using AgeSharp;

using SevenZip.Engine;

namespace SevenZip.Modules.Encryption;

/// <summary>
/// The only code that uses AgeSharp, which is still a release candidate. Its errors leave here as the app's own; errors
/// of the streams, such as cancelling or a full disk, come out of the library unchanged.
/// </summary>
internal static class AgeLibrary
{
    public static void Encrypt(Stream input, Stream output, string password, int? workFactor)
    {
        try
        {
            using Passphrase passphrase = workFactor is { } factor ? new Passphrase(password, factor) : new Passphrase(password);
            new Recipients(passphrase).Encrypt(input, output);
        }
        catch (AgeException e)
        {
            throw Invalid(e);
        }
    }

    public static void Decrypt(Stream input, Stream output, string password)
    {
        try
        {
            using var passphrase = new Passphrase(password);
            new Identities(passphrase).Decrypt(input, output);
        }
        catch (NoIdentityMatchException e) when (e.IsIncorrectPassphrase)
        {
            throw new ArchivePasswordException(wasProvided: true);
        }
        catch (AgeException e)
        {
            throw Invalid(e);
        }
    }

    private static InvalidDataException Invalid(AgeException inner) => new("The age data is not valid.", inner);
}