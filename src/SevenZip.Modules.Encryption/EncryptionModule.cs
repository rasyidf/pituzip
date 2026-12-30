using SevenZip.Plugins;

namespace SevenZip.Modules.Encryption;

/// <summary>The ways to encrypt a whole archive that come with the app.</summary>
public sealed class EncryptionModule : IPituZipPlugin
{
    /// <inheritdoc />
    public void Initialize(IPluginContext context) => context.AddEncryption(new AgeEncryption());
}