using System;
using System.Threading;

namespace FuseDotNet;

/// <summary>Persistent state associated with one kernel open file handle.</summary>
public sealed class AsyncFuseFileHandle : IDisposable
{
    private readonly CancellationTokenSource cancellation = new();
    private readonly CancellationToken token;
    private int released;

    internal int PassthroughBackingId { get; set; }

    public AsyncFuseFileHandle(object? state = null)
    {
        State = state;
        token = cancellation.Token;
    }

    public object? State { get; }
    public CancellationToken CancellationToken => token;
    public bool IsReleased => Volatile.Read(ref released) != 0;

    internal void Release()
    {
        if (Interlocked.Exchange(ref released, 1) == 0)
            cancellation.Cancel();
    }

    public void Dispose()
    {
        Release();
        cancellation.Dispose();
    }
}
