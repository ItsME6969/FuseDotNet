using System;
using System.Runtime.Versioning;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace FuseDotNet;

/// <summary>Asynchronous filesystem callbacks used by the low-level FUSE3 session API.</summary>
/// <remarks>
/// Buffers passed to callbacks are valid for the duration of the callback only. The
/// session owns the native request and sends the reply after the returned ValueTask
/// completes; implementations must not retain the supplied path or buffer.
/// </remarks>
[SupportedOSPlatform("linux")]
[SupportedOSPlatform("freebsd")]
public interface IAsyncFuseOperations : IDisposable
{
    ValueTask<AsyncFuseEntry?> LookupAsync(ReadOnlyMemory<byte> path, CancellationToken cancellationToken);
    ValueTask<AsyncFuseReadResult> GetAttrAsync(ReadOnlyMemory<byte> path, Memory<byte> statBuffer, CancellationToken cancellationToken);
    ValueTask<PosixResult> OpenAsync(ReadOnlyMemory<byte> path, AsyncFuseFileHandle handle, FuseFileInfo fileInfo, CancellationToken cancellationToken);
    ValueTask<AsyncFuseReadResult> ReadAsync(ReadOnlyMemory<byte> path, AsyncFuseFileHandle handle, Memory<byte> buffer, long offset, FuseFileInfo fileInfo, CancellationToken cancellationToken);
    ValueTask<IReadOnlyList<FuseDirEntry>> ReadDirAsync(ReadOnlyMemory<byte> path, AsyncFuseFileHandle handle, long offset, FuseReadDirFlags flags, CancellationToken cancellationToken);
    ValueTask<PosixResult> ReleaseAsync(ReadOnlyMemory<byte> path, AsyncFuseFileHandle handle, FuseFileInfo fileInfo, CancellationToken cancellationToken);
    ValueTask<AsyncFuseCreateResult> CreateAsync(ReadOnlyMemory<byte> path, int mode, AsyncFuseFileHandle handle, FuseFileInfo fileInfo, CancellationToken cancellationToken);
    ValueTask<AsyncFuseCreateResult> MkDirAsync(ReadOnlyMemory<byte> path, int mode, CancellationToken cancellationToken);
    ValueTask<AsyncFuseReadResult> WriteAsync(ReadOnlyMemory<byte> path, AsyncFuseFileHandle handle, ReadOnlyMemory<byte> buffer, long offset, FuseFileInfo fileInfo, CancellationToken cancellationToken);
    ValueTask<PosixResult> UnlinkAsync(ReadOnlyMemory<byte> path, CancellationToken cancellationToken);
    ValueTask<PosixResult> RenameAsync(ReadOnlyMemory<byte> path, ReadOnlyMemory<byte> newPath, FuseRenameFlags flags, CancellationToken cancellationToken);
    ValueTask<PosixResult> TruncateAsync(ReadOnlyMemory<byte> path, long size, CancellationToken cancellationToken);
}

/// <summary>Metadata returned by a low-level lookup.</summary>
public sealed class AsyncFuseEntry
{
    public ulong Inode { get; set; }
    public FuseFileStat Stat { get; set; }
    public double EntryTimeout { get; set; }
    public double AttributeTimeout { get; set; }
}

public readonly struct AsyncFuseCreateResult
{
    public AsyncFuseCreateResult(PosixResult result, AsyncFuseEntry? entry = null) { Result = result; Entry = entry; }
    public PosixResult Result { get; }
    public AsyncFuseEntry? Entry { get; }
}

/// <summary>The result of an asynchronous read. A short read is valid and represents EOF when no more bytes are available.</summary>
[SupportedOSPlatform("linux")]
[SupportedOSPlatform("freebsd")]
public readonly struct AsyncFuseReadResult
{
    public AsyncFuseReadResult(PosixResult result, int bytesRead)
    {
        Result = result;
        BytesRead = bytesRead;
    }

    public PosixResult Result { get; }
    public int BytesRead { get; }
    public static AsyncFuseReadResult Success(int bytesRead) => new(PosixResult.Success, bytesRead);
    public static AsyncFuseReadResult Error(PosixResult result) => new(result, 0);
}
