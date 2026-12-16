using FuseDotNet;
using FuseDotNet.Extensions;
using Microsoft.Win32.SafeHandles;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace AsyncMirrorFs;

[SupportedOSPlatform("linux")]
[SupportedOSPlatform("freebsd")]
internal sealed class AsyncMirrorOperations(string basePath) : IAsyncFuseOperations
{
    private readonly ConcurrentDictionary<AsyncFuseFileHandle, SafeFileHandle> handles = new();
    private readonly ConcurrentDictionary<string, ulong> inodes = new(StringComparer.Ordinal);
    private long nextInode = 1;

    public ValueTask<AsyncFuseEntry?> LookupAsync(ReadOnlyMemory<byte> path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var managedPath = Encoding.UTF8.GetString(path.Span);
        var backingPath = GetBackingPath(managedPath);
        if (!File.Exists(backingPath) && !Directory.Exists(backingPath))
            return new((AsyncFuseEntry?)null);

        return new(CreateEntry(managedPath, backingPath));
    }

    public unsafe ValueTask<AsyncFuseReadResult> GetAttrAsync(ReadOnlyMemory<byte> path, Memory<byte> statBuffer, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var managedPath = Encoding.UTF8.GetString(path.Span);
        try
        {
            var stat = GetStat(GetBackingPath(managedPath));
            using var pinned = statBuffer.Pin();
            stat.MarshalToNative((nint)pinned.Pointer);
            return new(AsyncFuseReadResult.Success(FuseFileStat.NativeStructSize));
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return new(AsyncFuseReadResult.Error(PosixResult.ENOENT));
        }
    }

    public ValueTask<PosixResult> OpenAsync(ReadOnlyMemory<byte> path, AsyncFuseFileHandle handle, FuseFileInfo fileInfo, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var managedPath = Encoding.UTF8.GetString(path.Span);
        try
        {
            var file = File.OpenHandle(GetBackingPath(managedPath), FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete, FileOptions.Asynchronous);
            if (!handles.TryAdd(handle, file))
            {
                file.Dispose();
                return new(PosixResult.EIO);
            }
            return new(PosixResult.Success);
        }
        catch (FileNotFoundException) { return new(PosixResult.ENOENT); }
        catch (DirectoryNotFoundException) { return new(PosixResult.ENOTDIR); }
        catch (UnauthorizedAccessException) { return new(PosixResult.EPERM); }
    }

    public async ValueTask<AsyncFuseReadResult> ReadAsync(ReadOnlyMemory<byte> path, AsyncFuseFileHandle handle, Memory<byte> buffer, long offset, FuseFileInfo fileInfo, CancellationToken cancellationToken)
    {
        if (!handles.TryGetValue(handle, out var file))
            return AsyncFuseReadResult.Error(PosixResult.EBADF);

        var count = await RandomAccess.ReadAsync(file, buffer, offset, cancellationToken).ConfigureAwait(false);
        return AsyncFuseReadResult.Success(count);
    }

    public ValueTask<IReadOnlyList<FuseDirEntry>> ReadDirAsync(ReadOnlyMemory<byte> path, AsyncFuseFileHandle handle, long offset, FuseReadDirFlags flags, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var entries = new List<FuseDirEntry>
        {
            new(".", 0, 0, new() { st_mode = PosixFileMode.Directory }),
            new("..", 0, 0, new() { st_mode = PosixFileMode.Directory })
        };
        foreach (var entry in new DirectoryInfo(GetBackingPath(Encoding.UTF8.GetString(path.Span))).EnumerateFileSystemInfos())
        {
            var mode = entry.Attributes.HasFlag(FileAttributes.Directory)
                ? PosixFileMode.Directory
                : PosixFileMode.Regular;
            entries.Add(new FuseDirEntry(entry.Name, 0, 0, new() { st_mode = mode }));
        }
        return new(entries);
    }

    public ValueTask<PosixResult> ReleaseAsync(ReadOnlyMemory<byte> path, AsyncFuseFileHandle handle, FuseFileInfo fileInfo, CancellationToken cancellationToken)
    {
        if (handles.TryRemove(handle, out var file))
            file.Dispose();
        return new(PosixResult.Success);
    }

    public ValueTask<AsyncFuseCreateResult> CreateAsync(ReadOnlyMemory<byte> path, int mode, AsyncFuseFileHandle handle, FuseFileInfo fileInfo, CancellationToken cancellationToken)
        => new(new AsyncFuseCreateResult(PosixResult.ENOSYS));
    public ValueTask<AsyncFuseCreateResult> MkDirAsync(ReadOnlyMemory<byte> path, int mode, CancellationToken cancellationToken)
        => new(new AsyncFuseCreateResult(PosixResult.ENOSYS));
    public ValueTask<AsyncFuseReadResult> WriteAsync(ReadOnlyMemory<byte> path, AsyncFuseFileHandle handle, ReadOnlyMemory<byte> buffer, long offset, FuseFileInfo fileInfo, CancellationToken cancellationToken)
        => new(AsyncFuseReadResult.Error(PosixResult.EROFS));
    public ValueTask<PosixResult> UnlinkAsync(ReadOnlyMemory<byte> path, CancellationToken cancellationToken) => new(PosixResult.EROFS);
    public ValueTask<PosixResult> RenameAsync(ReadOnlyMemory<byte> path, ReadOnlyMemory<byte> newPath, FuseRenameFlags flags, CancellationToken cancellationToken) => new(PosixResult.EROFS);
    public ValueTask<PosixResult> TruncateAsync(ReadOnlyMemory<byte> path, long size, CancellationToken cancellationToken) => new(PosixResult.EROFS);

    public void Dispose()
    {
        foreach (var pair in handles)
            pair.Value.Dispose();
        handles.Clear();
    }

    private string GetBackingPath(string path)
        => path == "/" ? basePath : Path.Combine(basePath, path.TrimStart('/'));

    private AsyncFuseEntry CreateEntry(string path, string backingPath)
    {
        var inode = inodes.GetOrAdd(path, _ => (ulong)Interlocked.Increment(ref nextInode));
        return new()
        {
            Inode = inode,
            Stat = GetStat(backingPath),
            AttributeTimeout = 1,
            EntryTimeout = 1
        };
    }

    private static FuseFileStat GetStat(string path)
    {
        if (File.Exists(path))
        {
            var info = new FileInfo(path);
            return new()
            {
                st_size = info.Length,
                st_birthtim = info.CreationTimeUtc,
                st_mtim = info.LastWriteTimeUtc,
                st_ctim = info.LastWriteTimeUtc,
                st_atim = info.LastAccessTimeUtc,
                st_mode = info.Attributes.ToPosixFileMode()
            };
        }

        var directory = new DirectoryInfo(path);
        if (!directory.Exists)
            throw new DirectoryNotFoundException(path);
        return new()
        {
            st_birthtim = directory.CreationTimeUtc,
            st_mtim = directory.LastWriteTimeUtc,
            st_ctim = directory.LastWriteTimeUtc,
            st_atim = directory.LastAccessTimeUtc,
            st_mode = directory.Attributes.ToPosixFileMode()
        };
    }
}

[SupportedOSPlatform("linux")]
[SupportedOSPlatform("freebsd")]
internal static class Program
{
    public static void Main(string[] args)
    {
        if (args.Length < 2)
            throw new ArgumentException("Usage: AsyncMirrorFs <backing-directory> <fuse-arguments...>");

        var backing = args[0];
        var fuseArguments = new[] { "AsyncMirrorFs", "-omax_read=1048576" }.Concat(args.Skip(1)).ToArray();
        using var operations = new AsyncMirrorOperations(backing);
        using var session = new FuseAsyncSession(
            operations,
            fuseArguments,
            new FuseAsyncOptions
            {
                MaxRead = 1024 * 1024,
                MaxReadahead = 1024 * 1024,
                MaxBackground = 64,
                CongestionThreshold = 48,
                AsyncRead = true,
                ParallelDirectoryOperations = true,
                UseBufferVectors = true
            });
        session.Start();
        session.WaitForExit();
    }
}
