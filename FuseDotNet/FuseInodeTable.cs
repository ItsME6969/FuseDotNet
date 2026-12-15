using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Runtime.Versioning;

namespace FuseDotNet;

/// <summary>Stable managed-path to inode mapping and cache invalidation facade.</summary>
[SupportedOSPlatform("linux")]
[SupportedOSPlatform("freebsd")]
public sealed class FuseInodeTable
{
    private readonly ConcurrentDictionary<string, ulong> paths = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<ulong, string> inodePaths = new();
    private long nextInode = 1;
    private Func<ulong, long, long, PosixResult>? invalidateInode;
    private Func<ulong, string, PosixResult>? invalidateEntry;
    private Func<ulong, ulong, string, PosixResult>? deleteEntry;

    internal void Attach(Func<ulong, long, long, PosixResult> inode, Func<ulong, string, PosixResult> entry, Func<ulong, ulong, string, PosixResult>? delete = null)
    {
        invalidateInode = inode;
        invalidateEntry = entry;
        deleteEntry = delete;
    }

    public ulong GetOrAdd(string managedPath)
    {
        var inode = paths.GetOrAdd(managedPath, _ => (ulong)Interlocked.Increment(ref nextInode));
        inodePaths[inode] = managedPath;
        return inode;
    }

    internal void Register(ulong inode, string managedPath)
    {
        paths[managedPath] = inode;
        inodePaths[inode] = managedPath;
    }

    internal bool TryGetPath(ulong inode, out string path) => inodePaths.TryGetValue(inode, out path!);

    public bool TryGet(string managedPath, out ulong inode) => paths.TryGetValue(managedPath, out inode);

    public PosixResult InvalidateInode(ulong inode, long offset = 0, long length = 0)
        => invalidateInode?.Invoke(inode, offset, length) ?? PosixResult.ENOSYS;

    public PosixResult InvalidateEntry(ulong parentInode, string name)
        => invalidateEntry?.Invoke(parentInode, name) ?? PosixResult.ENOSYS;

    public PosixResult DeleteEntry(ulong parentInode, ulong inode, string name)
        => deleteEntry?.Invoke(parentInode, inode, name) ?? InvalidateEntry(parentInode, name);

    internal void Detach()
    {
        invalidateInode = null;
        invalidateEntry = null;
        deleteEntry = null;
    }
}
