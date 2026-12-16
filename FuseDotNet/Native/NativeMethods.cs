using System.Runtime.InteropServices;
using System.Runtime.Versioning;

#pragma warning disable IDE0079 // Remove unnecessary suppression
#pragma warning disable CA2101 // Specify marshaling for P/Invoke string arguments
#pragma warning disable SYSLIB1054 // Use 'LibraryImportAttribute' instead of 'DllImportAttribute' to generate P/Invoke marshalling code at compile time

namespace FuseDotNet.Native;

/// <summary>
/// Native API to the kernel Fuse driver.
/// </summary>
#if NET5_0_OR_GREATER
[SupportedOSPlatform("linux")]
[SupportedOSPlatform("freebsd")]
#endif
internal static class NativeMethods
{
#if NETSTANDARD2_1_OR_GREATER || NETCOREAPP
    public const UnmanagedType UnmanagedStringType = UnmanagedType.LPUTF8Str;
#else
    public const UnmanagedType UnmanagedStringType = UnmanagedType.LPStr;
#endif

#if NET5_0_OR_GREATER
    // NativeFuseLibrary resolves this logical name to a validated .so.4 or
    // .so.3 runtime target before the first P/Invoke is executed.
    private const string LIB_FUSE = "libfuse3";
#else
    private const string LIB_FUSE = "libfuse3.so.3";
#endif

    private const string LIB_C = "libc";

    [StructLayout(LayoutKind.Sequential)]
    internal struct FuseArgs
    {
        public int argc;
        public nint argv;
        public int allocated;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct FuseLoopConfig
    {
        public int clone_fd;
        public uint max_idle_threads;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct FuseIovec
    {
        public nint Base;
        public nuint Length;
    }

    [DllImport(LIB_FUSE, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    internal static extern nint fuse_session_new(ref FuseArgs args, FuseLowLevelOperations operations, nint operationsSize, nint userdata);

    [DllImport(LIB_FUSE, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true, CharSet = CharSet.Ansi)]
    internal static extern int fuse_session_mount(nint session, [MarshalAs(UnmanagedStringType)] string mountpoint);

    [DllImport(LIB_FUSE, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    internal static extern int fuse_session_loop_mt(nint session, nint config);

    [DllImport(LIB_FUSE, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    internal static extern void fuse_session_exit(nint session);

    [DllImport(LIB_FUSE, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    internal static extern void fuse_session_unmount(nint session);

    [DllImport(LIB_FUSE, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    internal static extern void fuse_session_destroy(nint session);

    [DllImport(LIB_FUSE, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    internal static extern int fuse_reply_err(nint request, int error);

    [DllImport(LIB_FUSE, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    internal static extern int fuse_reply_open(nint request, nint fileInfo);

    [DllImport(LIB_FUSE, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    internal static extern int fuse_reply_entry(nint request, nint entry);

    [DllImport(LIB_FUSE, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    internal static extern int fuse_reply_create(nint request, nint entry, nint fileInfo);

    [DllImport(LIB_FUSE, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    internal static extern int fuse_reply_write(nint request, nuint count);

    [DllImport(LIB_FUSE, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    internal static extern int fuse_reply_attr(nint request, nint stat, double timeout);

    [DllImport(LIB_FUSE, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    internal static extern int fuse_reply_buf(nint request, nint buffer, nuint size);

    [DllImport(LIB_FUSE, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    internal static extern int fuse_reply_iov(nint request, nint iov, int count);

    [DllImport(LIB_FUSE, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    internal static extern int fuse_passthrough_open(nint request, int fileDescriptor);

    [DllImport(LIB_FUSE, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    internal static extern int fuse_passthrough_close(nint request, int backingId);

    [DllImport(LIB_FUSE, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    internal static extern void fuse_reply_none(nint request);

    [DllImport(LIB_FUSE, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    internal static extern nuint fuse_add_direntry(nint request, nint buffer, nuint bufferSize, nint name, nint stat, long offset);

    /// <summary>
    /// Mount a new Fuse Volume.
    /// This function block until the device is unmounted.
    /// If the mount fails, it will directly return an error.
    /// </summary>
    /// <param name="argc"></param>
    /// <param name="argv">Array of pointers to UTF8 encoded arguments that describe the mount.</param>
    /// <param name="operations">Instance of <see cref="FuseOperations"/> that will be called for each request made by the kernel.</param>
    /// <param name="operationsSize"></param>
    /// <param name="userData"></param>
    /// <returns><see cref="PosixResult"/></returns>
    [DllImport(LIB_FUSE, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    internal static extern PosixResult fuse_main_real(int argc,
        [In, MarshalAs(UnmanagedType.LPArray)] nint[] argv,
        [In] FuseOperations? operations, nint operationsSize, nint userData);

    [DllImport(LIB_FUSE, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    internal static extern nint fuse_get_context();

    [DllImport(LIB_FUSE, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    internal static extern int fuse_notify_inval_inode(nint fuse, ulong inode, long offset, long length);

    [DllImport(LIB_FUSE, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true, SetLastError = true)]
    internal static extern int fuse_notify_inval_entry(nint fuse, ulong parent, [MarshalAs(UnmanagedStringType)] string name);

    [DllImport(LIB_FUSE, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true, SetLastError = true)]
    internal static extern int fuse_lowlevel_notify_inval_inode(nint session, ulong inode, long offset, long length);

    [DllImport(LIB_FUSE, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true, SetLastError = true)]
    internal static extern int fuse_lowlevel_notify_inval_entry(nint session, ulong parent, [MarshalAs(UnmanagedStringType)] string name);

    [DllImport(LIB_FUSE, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true, SetLastError = true)]
    internal static extern int fuse_lowlevel_notify_delete(nint session, ulong parent, ulong inode, [MarshalAs(UnmanagedStringType)] string name);

    [DllImport(LIB_C, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true, SetLastError = true)]
    internal static extern int unmount([In, MarshalAs(UnmanagedStringType)] string dir, int flags);

    [DllImport(LIB_C, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true, SetLastError = true)]
    internal static extern int umount2([In, MarshalAs(UnmanagedStringType)] string dir, int flags);

    [DllImport(LIB_C, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true, SetLastError = true)]
    internal static extern int umount([In, MarshalAs(UnmanagedStringType)] string dir);

    [DllImport(LIB_C, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true, SetLastError = true)]
    internal static extern nint strlen(nint ptr);

    [DllImport(LIB_C, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true, SetLastError = true)]
    internal static extern TimeSpec time(out TimeSpec timespec);

    [DllImport(LIB_C, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true, SetLastError = true)]
    internal static extern nint strerror(int errno);

    static NativeMethods() => NativeFuseLibrary.EnsureLoaded();
}
