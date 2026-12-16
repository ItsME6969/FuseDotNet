using System.Runtime.InteropServices;

namespace FuseDotNet.Native;

internal static class FuseBufferFlags
{
    internal const int IsFileDescriptor = 1 << 1;
    internal const int FileDescriptorSeek = 1 << 2;
}

// Mirrors the native definitions. libfuse .so.3 has size, flags, mem, fd and
// pos; newer .so.4 headers add mem_size at the end. The fd is not a union with
// mem in the supported headers, so the ABI-specific layouts must remain apart.
[StructLayout(LayoutKind.Sequential)]
internal struct FuseBufferV3
{
    public nuint Size;
    public int Flags;
    public nint Memory;
    public int FileDescriptor;
    public long Position;
}

[StructLayout(LayoutKind.Sequential)]
internal struct FuseBufferVectorV3
{
    public nuint Count;
    public nuint Index;
    public nuint Offset;
    public FuseBufferV3 Buffer;
}

[StructLayout(LayoutKind.Sequential)]
internal struct FuseBufferV4
{
    public nuint Size;
    public int Flags;
    public nint Memory;
    public int FileDescriptor;
    public long Position;
    public nuint MemorySize;
}

[StructLayout(LayoutKind.Sequential)]
internal struct FuseBufferVectorV4
{
    public nuint Count;
    public nuint Index;
    public nuint Offset;
    public FuseBufferV4 Buffer;
}
