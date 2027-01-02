using PituZip.Engine;

namespace PituZip.CommandLine;

/// <summary>Says what is known about the program in a self-extracting file. Never that it is safe.</summary>
public static class ProgramText
{
    /// <summary>Which program it is.</summary>
    public static string OfProgram(ProgramFacts facts) => facts.KnownAs is { } name ? Tr.Get("program.known", name) : Tr.Get("program.unknown");

    /// <summary>What is between the program and the archive, or null if there is nothing.</summary>
    public static string? OfDataBetween(ProgramFacts facts) => facts.Instructions is not null ? Tr.Get("program.instructions")
        : facts.HasOtherData ? Tr.Get("program.otherData") : null;

    /// <summary>What the signature says.</summary>
    public static string OfSignature(ProgramFacts facts) => facts.Signature switch
    {
        SignatureState.None => Tr.Get("program.notSigned"),
        SignatureState.Valid => Tr.Get("program.signed", facts.Signer ?? Tr.Get("program.someone")),
        SignatureState.Untrusted => Tr.Get("program.untrusted", facts.Signer ?? Tr.Get("program.someone")),
        SignatureState.Broken => Tr.Get("program.broken"),
        _ => Tr.Get("program.unchecked"),
    };
}