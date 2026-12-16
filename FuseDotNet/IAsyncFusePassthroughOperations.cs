using System;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;

namespace FuseDotNet;

/// <summary>Optional backing-file provider for libfuse passthrough.</summary>
/// <remarks>
/// The returned descriptor must be open for the requested file and remain valid
/// until this method returns. libfuse imports the descriptor into the FUSE
/// connection; the implementation remains responsible for its descriptor after
/// the call and should close it when its managed handle is released.
/// </remarks>
#if NET5_0_OR_GREATER
[SupportedOSPlatform("linux")]
[SupportedOSPlatform("freebsd")]
#endif
public interface IAsyncFusePassthroughOperations
{
    ValueTask<int> OpenBackingFileAsync(
        ReadOnlyMemory<byte> path,
        AsyncFuseFileHandle handle,
        FuseFileInfo fileInfo,
        CancellationToken cancellationToken);
}
