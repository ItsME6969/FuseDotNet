# FuseDotNet architecture

FuseDotNet bridges managed filesystem implementations to native FUSE 3 callbacks, using native-memory views to reduce allocations. See [README.md](README.md) for public usage and platform requirements.

```text
OS kernel FUSE requests <-> native libfuse
                       <-> managed callback proxy
                       <-> IFuseOperations implementation
                       <-> application-specific backing store

Asynchronous implementations use the low-level path instead:

OS kernel FUSE requests <-> native libfuse low-level session
                       <-> asynchronous managed request replies
                       <-> IAsyncFuseOperations implementation
                       <-> application-specific backing store
```

| Area | Responsibility |
| --- | --- |
| [Fuse.cs](FuseDotNet/Fuse.cs) | Native mount and callback setup. |
| [FuseOperationProxy.cs](FuseDotNet/FuseOperationProxy.cs) | Callback dispatch and managed/native result translation. |
| [IFuseOperations.cs](FuseDotNet/IFuseOperations.cs) | Public filesystem operation contract. |
| [Native](FuseDotNet/Native) | Native ABI and platform-specific interop. |
| [FuseService.cs](FuseDotNet/FuseService.cs) | Service-style mount lifecycle. |
| [FuseAsyncSession.cs](FuseDotNet/FuseAsyncSession.cs) | Low-level session lifecycle and asynchronous request dispatch. |
| [IAsyncFuseOperations.cs](FuseDotNet/IAsyncFuseOperations.cs) | Asynchronous filesystem callback contract. |
| [FuseInodeTable.cs](FuseDotNet/FuseInodeTable.cs) | Stable path/inode mapping and targeted cache invalidation. |
| [FuseNotifications.cs](FuseDotNet/FuseNotifications.cs) | Native FUSE cache invalidation notifications. |
| [MirrorFs](MirrorFs), [TempFs](TempFs) | Example implementations, not complete general-purpose filesystems. |
| [Tests](Tests) | Native shim and managed regression checks. |

Optional [rename](FuseDotNet/IFuseRenameWithFlags.cs) and [initialization](FuseDotNet/IFuseInitWithConfig.cs) interfaces extend the core contract without requiring every implementation to support those features. Native paths and buffers belong to the callback; retaining them after return is unsafe. The caller owns backing resources for the mount lifetime; callbacks can be concurrent.

The asynchronous session is intentionally separate from the legacy high-level
`Fuse.Mount` API. It supports persistent per-open handles and asynchronous
`ValueTask` completion, but FUSE cache invalidation is not the same as an
`inotify` event stream. See [async low-level API](docs/async-low-level.md).

Use the actual native ABI and platform mappings rather than inventing flags or assuming structure layout. Keep native translation in the wrapper and filesystem semantics in the implementation. Unsupported native callbacks and unsupported implementation behavior must remain distinguishable. MirrorFs exposes real files and can modify them; TempFs is a minimal demonstration. See [open flags migration](docs/open-flags-migration.md) and [BUILD.md](BUILD.md).
