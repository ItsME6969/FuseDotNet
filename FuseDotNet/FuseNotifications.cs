using System;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;

namespace FuseDotNet;

/// <summary>Kernel cache invalidation notifications for a mounted FuseDotNet filesystem.</summary>
[SupportedOSPlatform("linux")]
[SupportedOSPlatform("freebsd")]
public static class FuseNotifications
{
    private static IntPtr fuse;
    private static int mounted;
    private static int lowLevel;

    internal static void AttachFromCallback()
    {
        var context = Native.NativeMethods.fuse_get_context();
        var handle = context == IntPtr.Zero ? IntPtr.Zero : Marshal.ReadIntPtr(context);
        Volatile.Write(ref lowLevel, 0);
        Interlocked.Exchange(ref fuse, handle);
        Volatile.Write(ref mounted, handle == IntPtr.Zero ? 0 : 1);
    }

    internal static void Detach() { Volatile.Write(ref mounted, 0); Volatile.Write(ref lowLevel, 0); Interlocked.Exchange(ref fuse, IntPtr.Zero); }

    internal static void Attach(nint session) { Interlocked.Exchange(ref fuse, session); Volatile.Write(ref lowLevel, 1); Volatile.Write(ref mounted, session == IntPtr.Zero ? 0 : 1); }

    public static bool IsMounted => Volatile.Read(ref mounted) != 0;

    public static bool InvalidateInode(ulong inode, long offset = 0, long length = 0)
    {
        var handle = Volatile.Read(ref fuse);
        return handle != IntPtr.Zero && (Volatile.Read(ref lowLevel) != 0
            ? Native.NativeMethods.fuse_lowlevel_notify_inval_inode(handle, inode, offset, length)
            : Native.NativeMethods.fuse_notify_inval_inode(handle, inode, offset, length)) == 0;
    }

    public static bool InvalidateEntry(ulong parentInode, string name)
    {
        if (name == null) throw new ArgumentNullException(nameof(name));
        var handle = Volatile.Read(ref fuse);
        return handle != IntPtr.Zero && (Volatile.Read(ref lowLevel) != 0
            ? Native.NativeMethods.fuse_lowlevel_notify_inval_entry(handle, parentInode, name)
            : Native.NativeMethods.fuse_notify_inval_entry(handle, parentInode, name)) == 0;
    }

    public static bool DeleteEntry(ulong parentInode, ulong inode, string name)
    {
        if (name == null) throw new ArgumentNullException(nameof(name));
        var handle = Volatile.Read(ref fuse);
        return handle != IntPtr.Zero && Volatile.Read(ref lowLevel) != 0 && Native.NativeMethods.fuse_lowlevel_notify_delete(handle, parentInode, inode, name) == 0;
    }
}
