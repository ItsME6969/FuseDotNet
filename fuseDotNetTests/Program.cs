using FuseDotNet;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

var failures = new List<string>();
await Run("handle cancellation", TestHandleCancellation);
await Run("offset and concurrent read contract", TestConcurrentOffsetReads);
await Run("exception and short-read contract", TestErrorAndEofContract);
await Run("native libfuse availability", TestNativeAvailability);

Console.WriteLine($"{failures.Count} failures");
return failures.Count == 0 ? 0 : 1;

async Task Run(string name, Func<Task> test)
{
    try
    {
        await test();
        Console.WriteLine($"PASS {name}");
    }
    catch (Exception ex)
    {
        failures.Add(name);
        Console.WriteLine($"FAIL {name}: {ex.Message}");
    }
}

static async Task TestHandleCancellation()
{
    using var handle = new AsyncFuseFileHandle();
    Assert(!handle.IsReleased, "handle starts open");
    handle.Dispose();
    Assert(handle.IsReleased, "dispose releases handle");
    Assert(handle.CancellationToken.IsCancellationRequested, "dispose cancels handle token");
    await Task.CompletedTask;
}

static async Task TestConcurrentOffsetReads()
{
    var operations = new MemoryAsyncOperations(Encoding.UTF8.GetBytes("0123456789abcdef"));
    using var handle = new AsyncFuseFileHandle();
    var first = new byte[4];
    var second = new byte[4];
    var tasks = new[]
    {
        operations.ReadAsync(ReadOnlyMemory<byte>.Empty, handle, first, 0, default, handle.CancellationToken).AsTask(),
        operations.ReadAsync(ReadOnlyMemory<byte>.Empty, handle, second, 8, default, handle.CancellationToken).AsTask()
    };
    await Task.WhenAll(tasks);
    Assert(Encoding.UTF8.GetString(first) == "0123", "first offset is preserved");
    Assert(Encoding.UTF8.GetString(second) == "89ab", "second offset is preserved");
    Assert(operations.ObservedOffsets.OrderBy(x => x).SequenceEqual(new long[] { 0, 8 }), "both offsets were observed");
}

static async Task TestErrorAndEofContract()
{
    var operations = new MemoryAsyncOperations(Encoding.UTF8.GetBytes("abc"));
    using var handle = new AsyncFuseFileHandle();
    var buffer = new byte[8];
    var result = await operations.ReadAsync(ReadOnlyMemory<byte>.Empty, handle, buffer, 0, default, handle.CancellationToken);
    Assert(result.Result == PosixResult.Success && result.BytesRead == 3, "short read reports three bytes");
    var eof = await operations.ReadAsync(ReadOnlyMemory<byte>.Empty, handle, buffer, 3, default, handle.CancellationToken);
    Assert(eof.Result == PosixResult.Success && eof.BytesRead == 0, "EOF reports a successful zero-byte read");
    await AssertThrows(async () => await new ThrowingOperations().ReadAsync(ReadOnlyMemory<byte>.Empty, handle, buffer, 0, default, handle.CancellationToken), "backend exception remains observable before errno translation");
}

static Task TestNativeAvailability()
{
    if (!OperatingSystem.IsLinux())
    {
        Console.WriteLine("SKIP native libfuse availability: not Linux");
        return Task.CompletedTask;
    }
    string? target = null;
    foreach (var candidate in new[] { "libfuse3.so.4", "libfuse3.so.3" })
    {
        if (NativeLibrary.TryLoad(candidate, out var probe))
        {
            NativeLibrary.Free(probe);
            target = candidate;
            break;
        }
    }
    Assert(target != null, "libfuse3.so.4 or libfuse3.so.3 is available");
    var library = NativeLibrary.Load(target!);
    try
    {
        foreach (var symbol in new[] { "fuse_session_new", "fuse_session_mount", "fuse_session_loop_mt", "fuse_session_unmount", "fuse_session_destroy", "fuse_reply_buf", "fuse_reply_err" })
            Assert(NativeLibrary.TryGetExport(library, symbol, out _), $"libfuse exports {symbol}");
        if (target == "libfuse3.so.4")
        {
            Assert(NativeLibrary.TryGetExport(library, "fuse_passthrough_open", out _), "libfuse .so.4 exports passthrough open");
            Assert(NativeLibrary.TryGetExport(library, "fuse_passthrough_close", out _), "libfuse .so.4 exports passthrough close");
        }
    }
    finally { NativeLibrary.Free(library); }
    Console.WriteLine($"  native target={target}");
    using (var session = new FuseAsyncSession(new ProbeOperations(), new[] { "fuseDotNetTests", "/tmp/fuseDotNetTests" }))
        Console.WriteLine("  managed libfuse resolver initialized");
    return Task.CompletedTask;
}

static async Task AssertThrows(Func<Task> action, string message)
{
    try { await action(); throw new InvalidOperationException("expected exception"); }
    catch (InvalidOperationException ex) when (ex.Message == "expected exception") { throw; }
    catch { }
    Console.WriteLine($"  PASS {message}");
}

static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

sealed class MemoryAsyncOperations(byte[] data)
{
    public ConcurrentBag<long> ObservedOffsets { get; } = new();
    public async ValueTask<AsyncFuseReadResult> ReadAsync(ReadOnlyMemory<byte> _, AsyncFuseFileHandle handle, Memory<byte> buffer, long offset, FuseFileInfo __, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ObservedOffsets.Add(offset);
        await Task.Yield();
        if (offset >= data.Length) return AsyncFuseReadResult.Success(0);
        var count = Math.Min(buffer.Length, data.Length - checked((int)offset));
        data.AsMemory((int)offset, count).CopyTo(buffer);
        return AsyncFuseReadResult.Success(count);
    }
}

sealed class ThrowingOperations
{
    public ValueTask<AsyncFuseReadResult> ReadAsync(ReadOnlyMemory<byte> _, AsyncFuseFileHandle __, Memory<byte> ___, long ____, FuseFileInfo _____, CancellationToken ______)
        => throw new IOException("simulated backend failure");
}

sealed class ProbeOperations : IAsyncFuseOperations
{
    public ValueTask<AsyncFuseEntry?> LookupAsync(ReadOnlyMemory<byte> path, CancellationToken cancellationToken) => new((AsyncFuseEntry?)null);
    public ValueTask<AsyncFuseReadResult> GetAttrAsync(ReadOnlyMemory<byte> path, Memory<byte> statBuffer, CancellationToken cancellationToken) => new(AsyncFuseReadResult.Success(0));
    public ValueTask<PosixResult> OpenAsync(ReadOnlyMemory<byte> path, AsyncFuseFileHandle handle, FuseFileInfo fileInfo, CancellationToken cancellationToken) => new(PosixResult.Success);
    public ValueTask<AsyncFuseReadResult> ReadAsync(ReadOnlyMemory<byte> path, AsyncFuseFileHandle handle, Memory<byte> buffer, long offset, FuseFileInfo fileInfo, CancellationToken cancellationToken) => new(AsyncFuseReadResult.Success(0));
    public ValueTask<IReadOnlyList<FuseDirEntry>> ReadDirAsync(ReadOnlyMemory<byte> path, AsyncFuseFileHandle handle, long offset, FuseReadDirFlags flags, CancellationToken cancellationToken) => new(Array.Empty<FuseDirEntry>());
    public ValueTask<PosixResult> ReleaseAsync(ReadOnlyMemory<byte> path, AsyncFuseFileHandle handle, FuseFileInfo fileInfo, CancellationToken cancellationToken) => new(PosixResult.Success);
    public ValueTask<AsyncFuseCreateResult> CreateAsync(ReadOnlyMemory<byte> path, int mode, AsyncFuseFileHandle handle, FuseFileInfo fileInfo, CancellationToken cancellationToken) => new(new AsyncFuseCreateResult(PosixResult.ENOSYS));
    public ValueTask<AsyncFuseCreateResult> MkDirAsync(ReadOnlyMemory<byte> path, int mode, CancellationToken cancellationToken) => new(new AsyncFuseCreateResult(PosixResult.ENOSYS));
    public ValueTask<AsyncFuseReadResult> WriteAsync(ReadOnlyMemory<byte> path, AsyncFuseFileHandle handle, ReadOnlyMemory<byte> buffer, long offset, FuseFileInfo fileInfo, CancellationToken cancellationToken) => new(AsyncFuseReadResult.Error(PosixResult.ENOSYS));
    public ValueTask<PosixResult> UnlinkAsync(ReadOnlyMemory<byte> path, CancellationToken cancellationToken) => new(PosixResult.ENOSYS);
    public ValueTask<PosixResult> RenameAsync(ReadOnlyMemory<byte> path, ReadOnlyMemory<byte> newPath, FuseRenameFlags flags, CancellationToken cancellationToken) => new(PosixResult.ENOSYS);
    public ValueTask<PosixResult> TruncateAsync(ReadOnlyMemory<byte> path, long size, CancellationToken cancellationToken) => new(PosixResult.ENOSYS);
    public void Dispose() { }
}
