using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace SevenZip.Engine.Interop;

// Mirrors IStream.h, IProgress.h, IPassword.h and Archive/IArchive.h of 7-Zip 26.06.
// Method order is the native vtable order: never reorder or remove members.

internal static class HResult
{
    public const int Ok = 0;
    public const int False = 1;
    public const int Abort = unchecked((int)0x80004004);
    public const int Fail = unchecked((int)0x80004005);
}

[GeneratedComInterface, Guid("23170F69-40C1-278A-0000-000300010000")]
internal unsafe partial interface ISequentialInStream
{
    [PreserveSig] int Read(byte* data, uint size, uint* processedSize);
}

[GeneratedComInterface, Guid("23170F69-40C1-278A-0000-000300020000")]
internal unsafe partial interface ISequentialOutStream
{
    [PreserveSig] int Write(byte* data, uint size, uint* processedSize);
}

[GeneratedComInterface, Guid("23170F69-40C1-278A-0000-000300030000")]
internal unsafe partial interface IInStream : ISequentialInStream
{
    [PreserveSig] int Seek(long offset, uint seekOrigin, ulong* newPosition);
}

[GeneratedComInterface, Guid("23170F69-40C1-278A-0000-000300040000")]
internal unsafe partial interface IOutStream : ISequentialOutStream
{
    [PreserveSig] int Seek(long offset, uint seekOrigin, ulong* newPosition);
    [PreserveSig] int SetSize(ulong newSize);
}

[GeneratedComInterface, Guid("23170F69-40C1-278A-0000-000000050000")]
internal unsafe partial interface INativeProgress
{
    [PreserveSig] int SetTotal(ulong total);
    [PreserveSig] int SetCompleted(ulong* completeValue);
}

[GeneratedComInterface, Guid("23170F69-40C1-278A-0000-000500100000")]
internal unsafe partial interface ICryptoGetTextPassword
{
    [PreserveSig] int CryptoGetTextPassword(nint* password);
}

[GeneratedComInterface, Guid("23170F69-40C1-278A-0000-000500110000")]
internal unsafe partial interface ICryptoGetTextPassword2
{
    [PreserveSig] int CryptoGetTextPassword2(int* passwordIsDefined, nint* password);
}

[GeneratedComInterface, Guid("23170F69-40C1-278A-0000-000600100000")]
internal unsafe partial interface IArchiveOpenCallback
{
    [PreserveSig] int SetTotal(ulong* files, ulong* bytes);
    [PreserveSig] int SetCompleted(ulong* files, ulong* bytes);
}

[GeneratedComInterface, Guid("23170F69-40C1-278A-0000-000600300000")]
internal unsafe partial interface IArchiveOpenVolumeCallback
{
    [PreserveSig] int GetProperty(PropId propId, PropVariant* value);
    [PreserveSig] int GetStream(nint name, out IInStream? inStream);
}

[GeneratedComInterface, Guid("23170F69-40C1-278A-0000-000600200000")]
internal unsafe partial interface IArchiveExtractCallback : INativeProgress
{
    [PreserveSig] int GetStream(uint index, out ISequentialOutStream? outStream, int askExtractMode);
    [PreserveSig] int PrepareOperation(int askExtractMode);
    [PreserveSig] int SetOperationResult(int operationResult);
}

[GeneratedComInterface, Guid("23170F69-40C1-278A-0000-000600600000")]
internal unsafe partial interface IInArchive
{
    [PreserveSig] int Open(IInStream stream, ulong* maxCheckStartPosition, IArchiveOpenCallback? openCallback);
    [PreserveSig] int Close();
    [PreserveSig] int GetNumberOfItems(uint* numItems);
    [PreserveSig] int GetProperty(uint index, PropId propId, PropVariant* value);
    [PreserveSig] int Extract(uint* indices, uint numItems, int testMode, IArchiveExtractCallback callback);
    [PreserveSig] int GetArchiveProperty(PropId propId, PropVariant* value);
}
[GeneratedComInterface, Guid("23170F69-40C1-278A-0000-000600030000")]
internal unsafe partial interface ISetProperties
{
    [PreserveSig] int SetProperties(nint* names, byte* values, uint numProps);
}

[GeneratedComInterface, Guid("23170F69-40C1-278A-0000-000600800000")]
internal unsafe partial interface IArchiveUpdateCallback : INativeProgress
{
    [PreserveSig] int GetUpdateItemInfo(uint index, int* newData, int* newProps, uint* indexInArchive);
    [PreserveSig] int GetProperty(uint index, PropId propId, PropVariant* value);
    [PreserveSig] int GetStream(uint index, out ISequentialInStream? inStream);
    [PreserveSig] int SetOperationResult(int operationResult);
}

[GeneratedComInterface, Guid("23170F69-40C1-278A-0000-000600A00000")]
internal unsafe partial interface IOutArchive
{
    [PreserveSig] int UpdateItems(ISequentialOutStream outStream, uint numItems, IArchiveUpdateCallback callback);
    [PreserveSig] int GetFileTimeType(uint* type);
}