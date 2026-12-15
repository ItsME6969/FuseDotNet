using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace FuseDotNet;

/// <summary>Kernel cache invalidation notifications for a mounted FuseDotNet filesystem.</summary>
public static class FuseNotifications
{
    private static nint fuse;
    private static int mounted;

    internal static void AttachFromCallback()
    {
        var context = Native.NativeMethods.fuse_get_context();
        var handle = context == 0 ? 0 : Marshal.ReadIntPtr(context);
        Interlocked.Exchange(ref fuse, handle);
        Volatile.Write(ref mounted, handle == 0 ? 0 : 1);
    }

    internal static void Detach() { Volatile.Write(ref mounted, 0); Interlocked.Exchange(ref fuse, 0); }

    public static bool IsMounted => Volatile.Read(ref mounted) != 0;

    public static bool InvalidateInode(ulong inode, long offset = 0, long length = 0)
    {
        var handle = Volatile.Read(ref fuse);
        return handle != 0 && Native.NativeMethods.fuse_notify_inval_inode(handle, inode, offset, length) == 0;
    }

    public static bool InvalidateEntry(ulong parentInode, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var handle = Volatile.Read(ref fuse);
        return handle != 0 && Native.NativeMethods.fuse_notify_inval_entry(handle, parentInode, name) == 0;
    }
}
