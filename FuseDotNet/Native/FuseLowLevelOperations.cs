using System;
using System.Runtime.InteropServices;

namespace FuseDotNet.Native;

/// <summary>ABI layout of libfuse3's fuse_lowlevel_ops.</summary>
[StructLayout(LayoutKind.Sequential)]
internal sealed class FuseLowLevelOperations
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void Init(nint userdata, nint conn);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void Destroy(nint userdata);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void Lookup(nint request, ulong parent, nint name);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void GetAttr(nint request, ulong inode, nint fileInfo);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void SetAttr(nint request, ulong inode, nint attr, int toSet, nint fileInfo);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void Open(nint request, ulong inode, nint fileInfo);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void Read(nint request, ulong inode, nuint size, long offset, nint fileInfo);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void Release(nint request, ulong inode, nint fileInfo);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void ReadDir(nint request, ulong inode, nuint size, long offset, nint fileInfo);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void OpenDir(nint request, ulong inode, nint fileInfo);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void ReleaseDir(nint request, ulong inode, nint fileInfo);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void Create(nint request, ulong parent, nint name, uint mode, nint fileInfo);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void MkDir(nint request, ulong parent, nint name, uint mode);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void Unlink(nint request, ulong parent, nint name);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void Rename(nint request, ulong parent, nint name, ulong newParent, nint newName, uint flags);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void Truncate(nint request, ulong inode, long size, nint fileInfo);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void Write(nint request, ulong inode, nint buffer, nuint size, long offset, nint fileInfo);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void TmpFile(nint request, ulong parent, uint mode, nint fileInfo);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void StatX(nint request, ulong inode, int flags, int mask, nint fileInfo);

    public Init? init;
    public Destroy? destroy;
    public Lookup? lookup;
    public nint forget;
    public GetAttr? getattr;
    public SetAttr? setattr;
    public nint readlink;
    public nint mknod;
    public MkDir? mkdir;
    public Unlink? unlink;
    public nint rmdir;
    public nint symlink;
    public Rename? rename;
    public nint link;
    public Open? open;
    public Read? read;
    public Write? write;
    public nint flush;
    public Release? release;
    public nint fsync;
    public OpenDir? opendir;
    public ReadDir? readdir;
    public ReleaseDir? releasedir;
    public nint fsyncdir;
    public nint statfs;
    public nint setxattr;
    public nint getxattr;
    public nint listxattr;
    public nint removexattr;
    public nint access;
    public Create? create;
    public nint getlk;
    public nint setlk;
    public nint bmap;
    public nint ioctl;
    public nint poll;
    public nint write_buf;
    public nint retrieve_reply;
    public nint forget_multi;
    public nint flock;
    public nint fallocate;
    public nint readdirplus;
    public nint copy_file_range;
    public nint lseek;
    // Appended by libfuse 3.17 and present in the .so.4 ABI. These remain
    // null because FuseDotNet does not expose tmpfile/statx yet.
    public TmpFile? tmpfile;
    public StatX? statx;

    internal static int LegacySize => (int)Marshal.OffsetOf<FuseLowLevelOperations>(nameof(tmpfile));
}
