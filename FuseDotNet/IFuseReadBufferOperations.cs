using LTRData.Extensions.Native.Memory;
using System.Runtime.Versioning;

namespace FuseDotNet;

/// <summary>Optional high-level provider for descriptor-backed zero-copy reads.</summary>
/// <remarks>
/// When implemented, the high-level mount registers libfuse's <c>read_buf</c>
/// callback. The returned descriptor must remain valid for the duration of the
/// callback and must support positional reads. The wrapper supplies the requested
/// offset to libfuse.
/// </remarks>
#if NET5_0_OR_GREATER
[SupportedOSPlatform("linux")]
[SupportedOSPlatform("freebsd")]
#endif
public interface IFuseReadBufferOperations
{
    PosixResult GetReadBufferDescriptor(
        ReadOnlyNativeMemory<byte> fileNamePtr,
        out int fileDescriptor,
        ref FuseFileInfo fileInfo);
}
