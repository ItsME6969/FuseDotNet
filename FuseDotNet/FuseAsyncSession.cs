using FuseDotNet.Extensions;
using FuseDotNet.Logging;
using FuseDotNet.Native;
using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace FuseDotNet;

/// <summary>A low-level libfuse3 session whose managed callbacks may complete asynchronously.</summary>
/// <remarks>The native request callbacks return immediately; replies are sent when the corresponding managed <see cref="ValueTask"/> completes.</remarks>
[SupportedOSPlatform("linux")]
[SupportedOSPlatform("freebsd")]
public sealed class FuseAsyncSession : IDisposable
{
    private readonly IAsyncFuseOperations operations;
    private readonly FuseAsyncOptions options;
    private readonly ILogger logger;
    private readonly FuseLowLevelOperations nativeOperations;
    private readonly string[] arguments;
    private readonly nint userdata;
    private readonly FuseInodeTable inodes = new();
    private nint session;
    private Task? loopTask;
    private int disposed;

    public FuseAsyncSession(IAsyncFuseOperations operations, IEnumerable<string> arguments, FuseAsyncOptions? options = null, ILogger? logger = null)
    {
        this.operations = operations ?? throw new ArgumentNullException(nameof(operations));
        this.options = options ?? new FuseAsyncOptions();
        this.logger = logger ?? new NullLogger();
        this.arguments = arguments?.ToArray() ?? throw new ArgumentNullException(nameof(arguments));
        if (this.arguments.Length == 0)
            throw new ArgumentException("At least a program name and mount point are required.", nameof(arguments));

        NativeFuseLibrary.EnsureLoaded();

        nativeOperations = new FuseLowLevelOperations
        {
            init = Init,
            destroy = Destroy,
            lookup = Lookup,
            getattr = GetAttr,
            setattr = SetAttr,
            mkdir = MkDir,
            unlink = Unlink,
            rename = Rename,
            open = Open,
            read = Read,
            write = Write,
            create = Create,
            readdir = ReadDir,
            opendir = OpenDir,
            releasedir = ReleaseDir,
            release = Release
        };
        inodes.Register(1, "/", true);
        userdata = GCHandle.ToIntPtr(GCHandle.Alloc(this));
        Inodes.Attach((inode, offset, length) => NotifyInode(inode, offset, length), NotifyEntry, NotifyDelete);
    }

    public FuseInodeTable Inodes => inodes;
    public string MountPoint => arguments[arguments.Length - 1];
    public bool Running => loopTask is { IsCompleted: false };
    public Task? LoopTask => loopTask;

    public void Start()
    {
        if (Volatile.Read(ref disposed) != 0) throw new ObjectDisposedException(GetType().Name);
        if (loopTask != null)
            throw new InvalidOperationException("The session has already been started.");

        loopTask = Task.Factory.StartNew(Run, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    public void WaitForExit() => loopTask?.GetAwaiter().GetResult();
    public ValueTask WaitForExitAsync() => loopTask == null ? default : new ValueTask(loopTask);

    /// <summary>Requests that the mounted session leave its libfuse loop.</summary>
    public void Stop()
    {
        // Only ask the loop to exit here. Unmounting or destroying the
        // session while fuse_session_loop_mt is still running races the
        // native loop and can crash the host during an in-process remount.
        // Run() owns unmount/destroy and performs both after the loop exits.
        var current = Volatile.Read(ref session);
        if (current != IntPtr.Zero)
            NativeMethods.fuse_session_exit(current);
    }

    private void Run()
    {
        var argv = new List<string>(arguments);
        // fuse_session_new parses options; fuse_session_mount receives the mountpoint separately.
        // Passing the mountpoint in both places makes libfuse interpret it as an option value.
        argv.RemoveAt(argv.Count - 1);
        if (options.AllowOther && !argv.Any(static x => x == "allow_other" || x == "-oallow_other"))
        {
            argv.Add("-oallow_other");
        }
        if (options.EnableIoUring)
        {
            if (!NativeFuseLibrary.UsesExtendedAbi)
                throw new PlatformNotSupportedException("io_uring transport requires validated libfuse3.so.4.");
            if (!argv.Any(static x => x == "io_uring" || x == "-oio_uring"))
                argv.Add("-oio_uring");
            if (options.IoUringQueueDepth.HasValue)
                argv.Add($"-oio_uring_q_depth={options.IoUringQueueDepth.Value}");
            if (options.IoUringBufferPool)
                argv.Add("-oio_uring_bufpool");
        }

        nint[] strings = argv.Select(Fuse.StringToCoTaskMemUTF8).ToArray();
        nint vector = Marshal.AllocHGlobal(IntPtr.Size * strings.Length);
        try
        {
            Marshal.Copy(strings, 0, vector, strings.Length);
            var args = new NativeMethods.FuseArgs { argc = strings.Length, argv = vector, allocated = 0 };
            var operationsSize = NativeFuseLibrary.UsesExtendedAbi
                ? Marshal.SizeOf<FuseLowLevelOperations>()
                : FuseLowLevelOperations.LegacySize;
            session = NativeMethods.fuse_session_new(ref args, nativeOperations, operationsSize, userdata);
            if (session == IntPtr.Zero)
            {
                var error = Marshal.GetLastWin32Error();
                throw new PosixException(error == 0 ? PosixResult.EIO : (PosixResult)error);
            }

            var mountResult = NativeMethods.fuse_session_mount(session, MountPoint);
            if (mountResult != 0)
            {
                var error = Marshal.GetLastWin32Error();
                throw new PosixException(error == 0 ? PosixResult.EIO : (PosixResult)error);
            }

            FuseNotifications.Attach(session);

            logger.Info($"{NativeFuseLibrary.Target} low-level session mounted at '{MountPoint}' (async_read={options.AsyncRead}, readdirplus={options.ReaddirPlus}, direct_io={options.DirectIo}, allow_other={options.AllowOther})");
            var loopConfig = Marshal.AllocHGlobal(Marshal.SizeOf<NativeMethods.FuseLoopConfig>());
            try
            {
                Marshal.StructureToPtr(new NativeMethods.FuseLoopConfig { clone_fd = 0, max_idle_threads = 10 }, loopConfig, false);
                var result = NativeMethods.fuse_session_loop_mt(session, loopConfig);
                if (result != 0)
                    throw new PosixException((PosixResult)Math.Abs(result));
            }
            finally { Marshal.FreeHGlobal(loopConfig); }
        }
        finally
        {
            if (session != IntPtr.Zero)
            {
                NativeMethods.fuse_session_unmount(session);
                NativeMethods.fuse_session_destroy(session);
                session = 0;
            }

            foreach (var pointer in strings)
                Fuse.FreeCoTaskMemUTF8(pointer);
            Marshal.FreeHGlobal(vector);
        }
    }

    private void Init(nint _, nint connectionPointer)
    {
        if (NativeFuseLibrary.UsesExtendedAbi)
        {
            var connection = Marshal.PtrToStructure<FuseConnInfoV4>(connectionPointer);
            Negotiate(ref connection);
            Marshal.StructureToPtr(connection, connectionPointer, false);
            if (options.EnablePassthrough && connection.capable.HasFlag(FuseCapabilities.Passthrough))
                connection.want |= FuseCapabilities.Passthrough;
            if (options.EnableIoUring && ((FuseExtendedCapabilities)connection.capable_ext).HasFlag(FuseExtendedCapabilities.OverIoUring))
                connection.want_ext |= (ulong)FuseExtendedCapabilities.OverIoUring;
            Marshal.StructureToPtr(connection, connectionPointer, false);
            LogNegotiated(connection.max_read, connection.max_readahead, connection.max_background, connection.congestion_threshold, connection.want, connection.want_ext);
            return;
        }

        var legacyConnection = Marshal.PtrToStructure<FuseConnInfo>(connectionPointer);
        if (options.MaxRead.HasValue) legacyConnection.max_read = Negotiate(legacyConnection.max_read, options.MaxRead.Value);
        if (options.MaxReadahead.HasValue) legacyConnection.max_readahead = Negotiate(legacyConnection.max_readahead, options.MaxReadahead.Value);
        if (options.MaxBackground.HasValue) legacyConnection.max_background = Negotiate(legacyConnection.max_background, options.MaxBackground.Value);
        if (options.CongestionThreshold.HasValue) legacyConnection.congestion_threshold = Negotiate(legacyConnection.congestion_threshold, options.CongestionThreshold.Value);
        if (!options.AsyncRead) legacyConnection.want &= ~FuseCapabilities.AsyncRead;
        if (options.ReaddirPlus) legacyConnection.want |= FuseCapabilities.ReadDirPlus;
        if (options.ParallelDirectoryOperations) legacyConnection.want |= FuseCapabilities.ParallelDirOps;
        Marshal.StructureToPtr(legacyConnection, connectionPointer, false);
        // libfuse validates max_read against the value supplied while parsing
        // fuse_session_new(). Write the ABI field explicitly as well; this
        // avoids a platform-specific marshaller/layout discrepancy here.
        if (options.MaxRead.HasValue)
            Marshal.WriteInt32(connectionPointer, 12, unchecked((int)legacyConnection.max_read));
        LogNegotiated(legacyConnection.max_read, legacyConnection.max_readahead, legacyConnection.max_background, legacyConnection.congestion_threshold, legacyConnection.want, 0);
    }

    private void Negotiate(ref FuseConnInfoV4 connection)
    {
        if (options.MaxRead.HasValue) connection.max_read = Negotiate(connection.max_read, options.MaxRead.Value);
        if (options.MaxReadahead.HasValue) connection.max_readahead = Negotiate(connection.max_readahead, options.MaxReadahead.Value);
        if (options.MaxBackground.HasValue) connection.max_background = Negotiate(connection.max_background, options.MaxBackground.Value);
        if (options.CongestionThreshold.HasValue) connection.congestion_threshold = Negotiate(connection.congestion_threshold, options.CongestionThreshold.Value);
        if (!options.AsyncRead) connection.want &= ~FuseCapabilities.AsyncRead;
        if (options.ReaddirPlus) connection.want |= FuseCapabilities.ReadDirPlus;
        if (options.ParallelDirectoryOperations) connection.want |= FuseCapabilities.ParallelDirOps;
    }

    private void LogNegotiated(uint maxRead, uint maxReadahead, uint maxBackground, uint congestionThreshold, FuseCapabilities want, ulong wantExt)
        => logger.Info($"{NativeFuseLibrary.Target} negotiated: max_read={maxRead}, max_readahead={maxReadahead}, max_background={maxBackground}, congestion_threshold={congestionThreshold}, async_read={want.HasFlag(FuseCapabilities.AsyncRead)}, readdirplus={want.HasFlag(FuseCapabilities.ReadDirPlus)}, parallel_dir_ops={want.HasFlag(FuseCapabilities.ParallelDirOps)}, passthrough={want.HasFlag(FuseCapabilities.Passthrough)}, io_uring={((FuseExtendedCapabilities)wantExt).HasFlag(FuseExtendedCapabilities.OverIoUring)}");

    private static uint Negotiate(uint kernelValue, uint requested) => kernelValue == 0 ? requested : Math.Min(kernelValue, requested);

    private void Destroy(nint _) => FuseNotifications.Detach();

    private void Lookup(nint request, ulong parent, nint namePointer)
    {
        if (!inodes.TryGetPath(parent, out var parentPath))
        {
            NativeMethods.fuse_reply_err(request, PosixResult.ENOENT);
            return;
        }
        var name = FuseDotNet.Extensions.FuseHelper.GetString(FuseDotNet.Extensions.FuseHelper.SpanFromIntPtr(namePointer));
        var path = parentPath == "/" ? "/" + name : parentPath + "/" + name;
        _ = CompleteLookupAsync(request, path);
    }

    private async Task CompleteLookupAsync(nint request, string path)
    {
        try
        {
            var entry = await operations.LookupAsync(Encoding.UTF8.GetBytes(path), CancellationToken.None).ConfigureAwait(false);
            if (entry == null) { NativeMethods.fuse_reply_err(request, PosixResult.ENOENT); return; }
            inodes.Register(entry.Inode, path, entry.Stat.st_mode.HasFlag(PosixFileMode.Directory));
            var memory = Marshal.AllocHGlobal(16 + FuseFileStat.NativeStructSize + 16);
            try
            {
                Marshal.WriteInt64(memory, 0, (long)entry.Inode);
                Marshal.WriteInt64(memory, 8, 0);
                entry.Stat.MarshalToNative(memory + 16);
                Marshal.WriteInt64(memory, 16 + FuseFileStat.NativeStructSize, BitConverter.DoubleToInt64Bits(entry.AttributeTimeout));
                Marshal.WriteInt64(memory, 24 + FuseFileStat.NativeStructSize, BitConverter.DoubleToInt64Bits(entry.EntryTimeout));
                NativeMethods.fuse_reply_entry(request, memory);
            }
            finally { Marshal.FreeHGlobal(memory); }
        }
        catch (Exception ex) { ReplyException(request, ex, "lookup"); }
    }

    private void GetAttr(nint request, ulong inode, nint fileInfoPointer)
    {
        if (!inodes.TryGetPath(inode, out var path)) { NativeMethods.fuse_reply_err(request, PosixResult.ENOENT); return; }
        _ = CompleteGetAttrAsync(request, path);
    }

    private string ChildPath(ulong parent, nint namePointer)
    {
        if (!inodes.TryGetPath(parent, out var parentPath)) throw new FileNotFoundException();
        var name = FuseHelper.GetString(FuseHelper.SpanFromIntPtr(namePointer));
        return parentPath == "/" ? "/" + name : parentPath + "/" + name;
    }

    private void Create(nint request, ulong parent, nint namePointer, uint mode, nint fileInfoPointer)
    {
        var path = ChildPath(parent, namePointer);
        var info = Marshal.PtrToStructure<FuseFileInfo>(fileInfoPointer);
        var handle = new AsyncFuseFileHandle(path);
        info.Context = handle;
        _ = CompleteCreateAsync(request, path, (int)mode, handle, info, fileInfoPointer);
    }

    private async Task CompleteCreateAsync(nint request, string path, int mode, AsyncFuseFileHandle handle, FuseFileInfo info, nint infoPointer)
    {
        try
        {
            var result = await operations.CreateAsync(Encoding.UTF8.GetBytes(path), mode, handle, info, handle.CancellationToken).ConfigureAwait(false);
            if (result.Result != PosixResult.Success || result.Entry == null)
            {
                handle.Dispose();
                NativeMethods.fuse_reply_err(request, result.Result == PosixResult.Success ? PosixResult.EIO : result.Result);
                return;
            }
            await TryEnablePassthroughAsync(request, path, handle, info, infoPointer).ConfigureAwait(false);
            inodes.Register(result.Entry.Inode, path, result.Entry.Stat.st_mode.HasFlag(PosixFileMode.Directory));
            Marshal.StructureToPtr(info, infoPointer, false);
            var entry = AllocateEntry(result.Entry);
            try { NativeMethods.fuse_reply_create(request, entry, infoPointer); }
            finally { Marshal.FreeHGlobal(entry); }
        }
        catch (Exception ex) { handle.Dispose(); ReplyException(request, ex, "create"); }
    }

    private void MkDir(nint request, ulong parent, nint namePointer, uint mode)
        => _ = CompleteMkDirAsync(request, ChildPath(parent, namePointer), (int)mode);

    private async Task CompleteMkDirAsync(nint request, string path, int mode)
    {
        try
        {
            var result = await operations.MkDirAsync(Encoding.UTF8.GetBytes(path), mode, CancellationToken.None).ConfigureAwait(false);
            if (result.Result != PosixResult.Success || result.Entry == null) { NativeMethods.fuse_reply_err(request, result.Result == PosixResult.Success ? PosixResult.EIO : result.Result); return; }
            inodes.Register(result.Entry.Inode, path, result.Entry.Stat.st_mode.HasFlag(PosixFileMode.Directory));
            var entry = AllocateEntry(result.Entry);
            try { NativeMethods.fuse_reply_entry(request, entry); }
            finally { Marshal.FreeHGlobal(entry); }
        }
        catch (Exception ex) { ReplyException(request, ex, "mkdir"); }
    }

    private void Unlink(nint request, ulong parent, nint namePointer)
        => _ = CompletePathMutationAsync(request, ChildPath(parent, namePointer), operations.UnlinkAsync, "unlink");

    private void Rename(nint request, ulong parent, nint namePointer, ulong newParent, nint newNamePointer, uint flags)
    {
        var path = ChildPath(parent, namePointer);
        var newPath = ChildPath(newParent, newNamePointer);
        _ = CompleteRenameAsync(request, path, newPath, (FuseRenameFlags)flags);
    }

    private async Task CompleteRenameAsync(nint request, string path, string newPath, FuseRenameFlags flags)
    {
        try { NativeMethods.fuse_reply_err(request, await operations.RenameAsync(Encoding.UTF8.GetBytes(path), Encoding.UTF8.GetBytes(newPath), flags, CancellationToken.None).ConfigureAwait(false)); }
        catch (Exception ex) { ReplyException(request, ex, "rename"); }
    }

    private async Task CompletePathMutationAsync(nint request, string path, Func<ReadOnlyMemory<byte>, CancellationToken, ValueTask<PosixResult>> mutation, string name)
    {
        try { NativeMethods.fuse_reply_err(request, await mutation(Encoding.UTF8.GetBytes(path), CancellationToken.None).ConfigureAwait(false)); }
        catch (Exception ex) { ReplyException(request, ex, name); }
    }

    private void Write(nint request, ulong inode, nint bufferPointer, nuint size, long offset, nint fileInfoPointer)
    {
        if (!inodes.TryGetPath(inode, out var path)) { NativeMethods.fuse_reply_err(request, PosixResult.ENOENT); return; }
        var info = Marshal.PtrToStructure<FuseFileInfo>(fileInfoPointer);
        if (info.Context is not AsyncFuseFileHandle handle) { NativeMethods.fuse_reply_err(request, PosixResult.EBADF); return; }
        var count = checked((int)Math.Min(size, int.MaxValue));
        var data = new byte[count];
        Marshal.Copy(bufferPointer, data, 0, count);
        _ = CompleteWriteAsync(request, path, data, offset, info, handle);
    }

    private async Task CompleteWriteAsync(nint request, string path, byte[] data, long offset, FuseFileInfo info, AsyncFuseFileHandle handle)
    {
        try
        {
            var result = await operations.WriteAsync(Encoding.UTF8.GetBytes(path), handle, data, offset, info, handle.CancellationToken).ConfigureAwait(false);
            if (result.Result == PosixResult.Success) NativeMethods.fuse_reply_write(request, (nuint)Math.Max(0, result.BytesRead));
            else NativeMethods.fuse_reply_err(request, result.Result);
        }
        catch (Exception ex) { ReplyException(request, ex, "write"); }
    }

    private void SetAttr(nint request, ulong inode, nint attrPointer, int toSet, nint fileInfoPointer)
    {
        if (!inodes.TryGetPath(inode, out var path)) { NativeMethods.fuse_reply_err(request, PosixResult.ENOENT); return; }
        if ((toSet & (1 << 3)) == 0) { _ = CompleteGetAttrAsync(request, path); return; }
        _ = CompleteTruncateAsync(request, path, Marshal.ReadInt64(attrPointer, 48));
    }

    private async Task CompleteTruncateAsync(nint request, string path, long size)
    {
        try
        {
            var result = await operations.TruncateAsync(Encoding.UTF8.GetBytes(path), size, CancellationToken.None).ConfigureAwait(false);
            if (result != PosixResult.Success) { NativeMethods.fuse_reply_err(request, result); return; }
            await CompleteGetAttrAsync(request, path).ConfigureAwait(false);
        }
        catch (Exception ex) { ReplyException(request, ex, "truncate"); }
    }

    private async Task CompleteGetAttrAsync(nint request, string path)
    {
        var memory = Marshal.AllocHGlobal(FuseFileStat.NativeStructSize);
        try
        {
            var buffer = new byte[FuseFileStat.NativeStructSize];
            var result = await operations.GetAttrAsync(Encoding.UTF8.GetBytes(path), buffer, CancellationToken.None).ConfigureAwait(false);
            if (result.Result != PosixResult.Success) { NativeMethods.fuse_reply_err(request, result.Result); return; }
            Marshal.Copy(buffer, 0, memory, Math.Min(result.BytesRead, FuseFileStat.NativeStructSize));
            NativeMethods.fuse_reply_attr(request, memory, 1.0);
        }
        catch (Exception ex) { ReplyException(request, ex, "getattr"); }
        finally { Marshal.FreeHGlobal(memory); }
    }

    private void Open(nint request, ulong inode, nint fileInfoPointer)
    {
        var fileInfo = Marshal.PtrToStructure<FuseFileInfo>(fileInfoPointer);
        var path = inodes.TryGetPath(inode, out var managedPath) ? managedPath : string.Empty;
        var handle = new AsyncFuseFileHandle(path);
        fileInfo.Context = handle;
        _ = CompleteOpenAsync(request, fileInfoPointer, fileInfo, handle, path);
    }

    private async Task CompleteOpenAsync(nint request, nint fileInfoPointer, FuseFileInfo fileInfo, AsyncFuseFileHandle handle, string path)
    {
        try
        {
            var result = await operations.OpenAsync(Encoding.UTF8.GetBytes(path), handle, fileInfo, handle.CancellationToken).ConfigureAwait(false);
            if (result != PosixResult.Success)
            {
                handle.Dispose();
                NativeMethods.fuse_reply_err(request, result);
                return;
            }

            if (options.DirectIo)
                fileInfo.options |= FuseFileInfoOptions.direct_io;
            if (options.KeepCache)
                fileInfo.options |= FuseFileInfoOptions.keep_cache;
            Marshal.StructureToPtr(fileInfo, fileInfoPointer, false);
            await TryEnablePassthroughAsync(request, path, handle, fileInfo, fileInfoPointer).ConfigureAwait(false);
            NativeMethods.fuse_reply_open(request, fileInfoPointer);
        }
        catch (Exception ex)
        {
            handle.Dispose();
            ReplyException(request, ex, "open");
        }
    }

    private void Read(nint request, ulong inode, nuint size, long offset, nint fileInfoPointer)
    {
        var fileInfo = Marshal.PtrToStructure<FuseFileInfo>(fileInfoPointer);
        if (fileInfo.Context is not AsyncFuseFileHandle handle || handle.IsReleased)
        {
            NativeMethods.fuse_reply_err(request, PosixResult.EBADF);
            return;
        }
        var path = handle.State as string ?? string.Empty;
        _ = CompleteReadAsync(request, size, offset, fileInfo, handle, path);
    }

    private async Task CompleteReadAsync(nint request, nuint requested, long offset, FuseFileInfo fileInfo, AsyncFuseFileHandle handle, string path)
    {
        var requestedLength = requested > int.MaxValue ? int.MaxValue : (int)requested;
        byte[] buffer = ArrayPool<byte>.Shared.Rent(requestedLength);
        try
        {
            var result = await operations.ReadAsync(Encoding.UTF8.GetBytes(path), handle, buffer.AsMemory(0, requestedLength), offset, fileInfo, handle.CancellationToken).ConfigureAwait(false);
            if (result.Result != PosixResult.Success)
            {
                NativeMethods.fuse_reply_err(request, result.Result);
                return;
            }
            if (result.BytesRead < 0 || result.BytesRead > buffer.Length)
            {
                NativeMethods.fuse_reply_err(request, PosixResult.EIO);
                return;
            }
            var pinned = GCHandle.Alloc(buffer, GCHandleType.Pinned);
            try { ReplyBuffer(request, buffer, result.BytesRead, pinned.AddrOfPinnedObject()); }
            finally { pinned.Free(); }
        }
        catch (OperationCanceledException) { NativeMethods.fuse_reply_err(request, PosixResult.EINTR); }
        catch (Exception ex) { ReplyException(request, ex, "read"); }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
    }

    private void ReadDir(nint request, ulong inode, nuint size, long offset, nint fileInfoPointer)
        => _ = CompleteReadDirAsync(request, inode, size, offset, fileInfoPointer);

    private void OpenDir(nint request, ulong inode, nint fileInfoPointer)
    {
        if (!inodes.TryGetPath(inode, out _))
        {
            NativeMethods.fuse_reply_err(request, PosixResult.ENOENT);
            return;
        }

        var fileInfo = Marshal.PtrToStructure<FuseFileInfo>(fileInfoPointer);
        fileInfo.Context = 0;
        NativeMethods.fuse_reply_open(request, fileInfoPointer);
    }

    private void ReleaseDir(nint request, ulong _, nint __)
        => NativeMethods.fuse_reply_err(request, PosixResult.Success);

    private async Task CompleteReadDirAsync(nint request, ulong inode, nuint size, long offset, nint fileInfoPointer)
    {
        var handle = new AsyncFuseFileHandle();
        var requestedLength = size > int.MaxValue ? int.MaxValue : (int)size;
        byte[] buffer = ArrayPool<byte>.Shared.Rent(requestedLength);
        try
        {
            if (!inodes.TryGetPath(inode, out var path)) { NativeMethods.fuse_reply_err(request, PosixResult.ENOENT); return; }
            var entries = await operations.ReadDirAsync(Encoding.UTF8.GetBytes(path), handle, offset, 0, handle.CancellationToken).ConfigureAwait(false);
            var used = 0;
            var pinnedBuffer = GCHandle.Alloc(buffer, GCHandleType.Pinned);
            try
            {
                foreach (var entry in entries)
                {
                    var name = Fuse.StringToCoTaskMemUTF8(entry.Name);
                    try
                    {
                        var stat = Marshal.AllocHGlobal(FuseFileStat.NativeStructSize);
                        try
                        {
                            entry.Stat.MarshalToNative(stat);
                            var needed = NativeMethods.fuse_add_direntry(request, pinnedBuffer.AddrOfPinnedObject() + used, (nuint)(buffer.Length - used), name, stat, entry.Offset);
                            if (needed > (nuint)(buffer.Length - used)) break;
                            used += (int)needed;
                        }
                        finally { Marshal.FreeHGlobal(stat); }
                    }
                    finally { Fuse.FreeCoTaskMemUTF8(name); }
                }
            }
            finally { pinnedBuffer.Free(); }
            logger.Info($"FUSE readdir reply inode={inode} requested={size} entries={entries.Count} bytes={used}");
            var pinned = GCHandle.Alloc(buffer, GCHandleType.Pinned);
            try { ReplyBuffer(request, buffer, used, pinned.AddrOfPinnedObject()); }
            finally { pinned.Free(); }
        }
        catch (Exception ex) { ReplyException(request, ex, "readdir"); }
        finally { handle.Dispose(); ArrayPool<byte>.Shared.Return(buffer); }
    }

    private void Release(nint request, ulong inode, nint fileInfoPointer)
    {
        var fileInfo = Marshal.PtrToStructure<FuseFileInfo>(fileInfoPointer);
        if (fileInfo.Context is not AsyncFuseFileHandle handle)
        {
            NativeMethods.fuse_reply_err(request, 0);
            return;
        }
        handle.Release();
        var path = handle.State as string ?? string.Empty;
        _ = CompleteReleaseAsync(request, fileInfo, handle, path);
    }

    private async Task CompleteReleaseAsync(nint request, FuseFileInfo fileInfo, AsyncFuseFileHandle handle, string path)
    {
        try
        {
            var result = await operations.ReleaseAsync(Encoding.UTF8.GetBytes(path), handle, fileInfo, CancellationToken.None).ConfigureAwait(false);
            if (handle.PassthroughBackingId != 0 && NativeMethods.fuse_passthrough_close(request, handle.PassthroughBackingId) < 0)
                result = PosixResult.EIO;
            NativeMethods.fuse_reply_err(request, result);
        }
        catch (Exception ex) { ReplyException(request, ex, "release"); }
        finally { handle.Dispose(); }
    }

    private async ValueTask TryEnablePassthroughAsync(nint request, string path, AsyncFuseFileHandle handle, FuseFileInfo fileInfo, nint fileInfoPointer)
    {
        if (!options.EnablePassthrough)
            return;
        if (!NativeFuseLibrary.UsesExtendedAbi || !NativeFuseLibrary.HasExport("fuse_passthrough_open") || !NativeFuseLibrary.HasExport("fuse_passthrough_close"))
        {
            logger.Debug($"Passthrough unavailable for '{path}'; using managed async reads.");
            return;
        }
        if (operations is not IAsyncFusePassthroughOperations passthrough)
        {
            logger.Debug($"Passthrough provider unavailable for '{path}'; using managed async reads.");
            return;
        }

        var fileDescriptor = await passthrough.OpenBackingFileAsync(Encoding.UTF8.GetBytes(path), handle, fileInfo, handle.CancellationToken).ConfigureAwait(false);
        if (fileDescriptor < 0)
        {
            logger.Debug($"No local passthrough descriptor for '{path}'; using managed async reads.");
            return;
        }

        var backingId = NativeMethods.fuse_passthrough_open(request, fileDescriptor);
        if (backingId <= 0)
        {
            logger.Debug($"Passthrough import unavailable for '{path}'; using managed async reads.");
            return;
        }

        handle.PassthroughBackingId = backingId;
        // libfuse 3.17+ places backing_id at offset 36. The stable managed
        // prefix remains 40 bytes, so write the ABI tail through the callback view.
        Marshal.WriteInt32(fileInfoPointer, 36, backingId);
    }

    private void ReplyBuffer(nint request, byte[] buffer, int length, nint address)
    {
        if (!options.UseBufferVectors)
        {
            NativeMethods.fuse_reply_buf(request, address, (nuint)length);
            return;
        }

        var vector = Marshal.AllocHGlobal(Marshal.SizeOf<NativeMethods.FuseIovec>());
        try
        {
            Marshal.StructureToPtr(new NativeMethods.FuseIovec { Base = address, Length = (nuint)length }, vector, false);
            NativeMethods.fuse_reply_iov(request, vector, 1);
        }
        finally { Marshal.FreeHGlobal(vector); }
    }

    private static nint AllocateEntry(AsyncFuseEntry entry)
    {
        var memory = Marshal.AllocHGlobal(16 + FuseFileStat.NativeStructSize + 16);
        Marshal.WriteInt64(memory, 0, (long)entry.Inode);
        Marshal.WriteInt64(memory, 8, 0);
        entry.Stat.MarshalToNative(memory + 16);
        Marshal.WriteInt64(memory, 16 + FuseFileStat.NativeStructSize, BitConverter.DoubleToInt64Bits(entry.AttributeTimeout));
        Marshal.WriteInt64(memory, 24 + FuseFileStat.NativeStructSize, BitConverter.DoubleToInt64Bits(entry.EntryTimeout));
        return memory;
    }

    private void ReplyException(nint request, Exception exception, string operation)
    {
        logger.Error($"{operation}(): {exception}");
        NativeMethods.fuse_reply_err(request, exception.ToPosixResult());
    }

    private PosixResult NotifyInode(ulong inode, long offset, long length) => FuseNotifications.InvalidateInode(inode, offset, length) ? PosixResult.Success : PosixResult.EIO;
    private PosixResult NotifyEntry(ulong parent, string name) => FuseNotifications.InvalidateEntry(parent, name) ? PosixResult.Success : PosixResult.EIO;
    private PosixResult NotifyDelete(ulong parent, ulong inode, string name) => FuseNotifications.DeleteEntry(parent, inode, name) ? PosixResult.Success : PosixResult.EIO;

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        if (session != IntPtr.Zero)
        {
            // fuse_session_exit alone does not wake every libfuse 3.10 loop;
            // unmount first so blocked workers receive the connection shutdown.
            Stop();
        }
        FuseNotifications.Detach();
        inodes.Detach();
        operations.Dispose();
        if (userdata != 0) GCHandle.FromIntPtr(userdata).Free();
    }
}
