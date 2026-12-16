using System;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;

namespace FuseDotNet;

/// <summary>Optional backing-file provider for libfuse passthrough.</summary>
/// <remarks>
/// Return a non-negative open descriptor for the requested local file when
/// passthrough is available. Return a negative value when the file is remote or
/// otherwise has no local descriptor; the wrapper then uses its managed async
/// read path instead of failing the open. The descriptor must remain valid until
/// this method returns. libfuse imports the descriptor into the FUSE connection;
/// the implementation remains responsible for its descriptor after the call and
/// should close it when its managed handle is released.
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
