using System;
using System.Reflection;
using System.Runtime.InteropServices;

namespace FuseDotNet.Native;

internal enum NativeFuseAbi
{
    So3,
    So4
}

/// <summary>Resolves and validates the runtime libfuse SONAME.</summary>
internal static class NativeFuseLibrary
{
    private static readonly string[] RequiredExports =
    [
        "fuse_session_new",
        "fuse_session_mount",
        "fuse_session_loop_mt",
        "fuse_session_exit",
        "fuse_session_unmount",
        "fuse_session_destroy",
        "fuse_reply_err",
        "fuse_reply_open",
        "fuse_reply_entry",
        "fuse_reply_create",
        "fuse_reply_write",
        "fuse_reply_attr",
        "fuse_reply_buf",
        "fuse_reply_iov",
        "fuse_reply_none",
        "fuse_add_direntry",
        "fuse_lowlevel_notify_inval_inode",
        "fuse_lowlevel_notify_inval_entry",
        "fuse_lowlevel_notify_delete"
    ];

#if NET5_0_OR_GREATER
    private static readonly object Sync = new();
    private static nint handle;
    private static NativeFuseAbi abi;
    private static bool installed;

    static NativeFuseLibrary() => InstallResolver();

    internal static NativeFuseAbi Abi
    {
        get
        {
            EnsureLoaded();
            return abi;
        }
    }

    internal static string Target => Abi == NativeFuseAbi.So4 ? "libfuse3.so.4" : "libfuse3.so.3";

    internal static bool UsesExtendedAbi => Abi == NativeFuseAbi.So4;

    internal static bool HasExport(string name)
    {
#if NET5_0_OR_GREATER
        EnsureLoadedCore();
        return NativeLibrary.TryGetExport(handle, name, out _);
#else
        return false;
#endif
    }

    internal static void EnsureLoaded()
    {
        EnsureLoadedCore();
    }

    private static void InstallResolver()
    {
        if (installed) return;
        NativeLibrary.SetDllImportResolver(typeof(NativeMethods).Assembly, Resolve);
        installed = true;
    }

    private static nint Resolve(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (libraryName != "libfuse3" && libraryName != "libfuse3.so.3" && libraryName != "libfuse3.so.4")
            return 0;

        EnsureLoadedCore();
        return handle;
    }

    private static void EnsureLoadedCore()
    {
        if (handle != IntPtr.Zero) return;
        lock (Sync)
        {
            if (handle != IntPtr.Zero) return;

            var candidates = new[] { "libfuse3.so.4", "libfuse3.so.3" };
            Exception? last = null;
            foreach (var candidate in candidates)
            {
                nint candidateHandle = 0;
                try
                {
                    candidateHandle = NativeLibrary.Load(candidate);
                    foreach (var export in RequiredExports)
                        _ = NativeLibrary.GetExport(candidateHandle, export);

                    handle = candidateHandle;
                    abi = candidate.EndsWith(".4", StringComparison.Ordinal)
                        ? NativeFuseAbi.So4
                        : NativeFuseAbi.So3;
                    return;
                }
                catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
                {
                    last = ex;
                    if (candidateHandle != IntPtr.Zero) NativeLibrary.Free(candidateHandle);
                }
            }

            throw new DllNotFoundException(
                "A validated libfuse3 runtime was not found. Tried libfuse3.so.4 and libfuse3.so.3.", last);
        }
    }
#else
    // .NET Framework/NETStandard 2.0 cannot install a DllImport resolver.
    // Keep the historical SONAME for those runtimes; modern .NET uses the
    // resolver above and supports both validated runtime targets.
    internal static NativeFuseAbi Abi => NativeFuseAbi.So3;
    internal static string Target => "libfuse3.so.3";
    internal static bool UsesExtendedAbi => false;
    internal static bool HasExport(string name) => false;
    internal static void EnsureLoaded() { }
#endif
}
