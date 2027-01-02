using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace PituZip.Engine.Interop;

/// <summary>Asks Windows about the signature of a program. Never connects, so it does not know if a certificate was withdrawn.</summary>
[SupportedOSPlatform("windows")]
internal static unsafe partial class WindowsSignature
{
    private const uint NoWindow = 2;
    private const uint ChoiceFile = 1;
    private const uint NoRevocationCheck = 0x10;
    private const uint OnlyFromCache = 0x1000;
    private const int NoSignature = unchecked((int)0x800B0100);
    private const int BadDigest = unchecked((int)0x80096010);

    // WINTRUST_ACTION_GENERIC_VERIFY_V2
    private static readonly Guid Action = new(0x00AAC56B, 0xCD44, 0x11D0, 0x8C, 0xC2, 0x00, 0xC0, 0x4F, 0xC2, 0x95, 0xEE);

    /// <summary>Checks a file that has a signature.</summary>
    public static (SignatureState State, string? Signer) Check(string path)
    {
        int result;
        fixed (char* name = path)
        {
            FileInfoData file = new() { Size = (uint)sizeof(FileInfoData), Path = name };
            TrustData data = new()
            {
                Size = (uint)sizeof(TrustData),
                UserInterface = NoWindow,
                Choice = ChoiceFile,
                File = &file,
                Flags = NoRevocationCheck | OnlyFromCache,
            };
            Guid action = Action;
            result = WinVerifyTrust(-1, &action, &data);
        }

        // The file says that it has a signature, so if Windows finds none, it is damaged.
        return result is NoSignature or BadDigest ? (SignatureState.Broken, null)
            : (result == 0 ? SignatureState.Valid : SignatureState.Untrusted, ReadSigner(path));
    }

    private static string? ReadSigner(string path)
    {
        try
        {
#pragma warning disable SYSLIB0057 // The new way to load certificates does not read them from programs.
            using var certificate = new X509Certificate2(X509Certificate.CreateFromSignedFile(path));
#pragma warning restore SYSLIB0057
            return certificate.GetNameInfo(X509NameType.SimpleName, forIssuer: false) is { Length: > 0 } name ? name : null;
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    [LibraryImport("wintrust.dll")]
    private static partial int WinVerifyTrust(nint window, Guid* action, TrustData* data);

    [StructLayout(LayoutKind.Sequential)]
    private struct FileInfoData
    {
        public uint Size;
        public char* Path;
        public nint Handle;
        public Guid* KnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TrustData
    {
        public uint Size;
        public nint PolicyCallbackData;
        public nint SipClientData;
        public uint UserInterface;
        public uint RevocationChecks;
        public uint Choice;
        public FileInfoData* File;
        public uint StateAction;
        public nint StateData;
        public char* UrlReference;
        public uint Flags;
        public uint UserInterfaceContext;
        public nint SignatureSettings;
    }
}