# Low-level asynchronous FUSE3 API

The `FuseAsyncSession` API is the asynchronous alternative to the legacy
`Fuse.Mount`/`IFuseOperations` callback model. It uses libfuse3's low-level
session API and replies to native requests after managed `ValueTask` callbacks
complete.

## Implementing callbacks

Implement `IAsyncFuseOperations` and pass the implementation to
`FuseAsyncSession`:

```csharp
using var operations = new MyAsyncOperations();
using var session = new FuseAsyncSession(
    operations,
    new[] { "my-filesystem", "/path/to/mount" },
    new FuseAsyncOptions
    {
        AsyncRead = true,
        ParallelDirectoryOperations = true,
        MaxRead = 8 * 1024 * 1024,
        MaxReadahead = 8 * 1024 * 1024,
    });

session.Start();
await session.WaitForExitAsync();
```

The callback contract includes lookup/getattr, open/read/release,
opendir/readdir/releasedir, and the read-only or mutating filesystem
operations represented by `IAsyncFuseOperations`. Unimplemented operations
should return the appropriate POSIX error (for example `EROFS` or `ENOSYS`).

Path and buffer memory supplied to callbacks is valid only for that callback.
Copy data that must outlive the callback. The returned `ValueTask` may perform
I/O asynchronously, and multiple callbacks can be active concurrently.

## Persistent open handles and cancellation

`OpenAsync` and `CreateAsync` receive an `AsyncFuseFileHandle`. Keep the
application's per-file stream or other state in `handle.State`. The same handle
is passed to subsequent reads and is released by `ReleaseAsync`.

`AsyncFuseFileHandle.CancellationToken` is cancelled when the kernel releases
the handle or the session shuts down. Use it for network reads and other
long-running work. Do not dispose the handle-owned stream until the release
callback has completed.

The session does not serialize reads for a handle. Implementations that need a
sequential stream must coordinate seeks or use independent range-capable
operations. Implementations that support concurrent range reads can issue them
in parallel and copy each result into the supplied buffer before returning.

## Negotiation and mount options

`FuseAsyncOptions` controls low-level negotiation:

| Property | Behavior |
| --- | --- |
| `MaxRead` | Requested maximum read size, negotiated against the kernel. |
| `MaxReadahead` | Requested kernel readahead size. |
| `MaxBackground` | Maximum number of outstanding background requests. |
| `CongestionThreshold` | Kernel congestion threshold. |
| `AsyncRead` | Keeps the FUSE asynchronous-read capability enabled. |
| `ParallelDirectoryOperations` | Enables parallel directory operations. |
| `ReaddirPlus` | Requests readdir-plus; only enable it when the filesystem implements that reply path. |
| `KeepCache` | Requests retention of cached file data across close/open. |
| `DirectIo` | Requests direct I/O for opened files. |
| `AllowOther` | Adds libfuse's `allow_other` mount option. |
| `EnablePassthrough` | Enables opt-in kernel passthrough for implementations of `IAsyncFusePassthroughOperations`; requires `.so.4`, kernel support, and a backing descriptor. |
| `UseBufferVectors` | Replies with `fuse_reply_iov` for pooled read/readdir buffers. This avoids flattening multiple managed segments, but does not by itself make managed memory kernel-zero-copy. |
| `EnableIoUring` | Adds libfuse's `io_uring` transport option and negotiates `FUSE_CAP_OVER_IO_URING`; requires `.so.4`, a libfuse build with io_uring, and kernel support. |
| `IoUringQueueDepth` | Optional `io_uring` queue depth. |
| `IoUringBufferPool` | Requests libfuse's kernel-managed io_uring buffer pool. |
| `UnmountTimeout` | Reserved for managed lifecycle integrations that need a bounded unmount wait. |

The session removes the final mount-point argument before calling
`fuse_session_new`; the mount point is passed to `fuse_session_mount`. Do not
add the legacy high-level `-f` option to low-level session arguments. Low-level
sessions already run in the foreground from the managed process. The first
argument should still be a program name, followed by any supported FUSE
options and the mount point.

`MaxRead` is written both to the negotiated connection structure and the
libfuse session ABI field. This is required by libfuse3 versions that validate
that the value negotiated by `init` matches the value supplied during session
creation.

### Passthrough

Passthrough is deliberately opt-in. An implementation enables
`FuseAsyncOptions.EnablePassthrough` and implements
`IAsyncFusePassthroughOperations.OpenBackingFileAsync`. The callback returns an
open backing-file descriptor; libfuse imports it into the FUSE connection and
the wrapper places the resulting backing ID into the `.so.4` file-info ABI. The
implementation remains responsible for closing its descriptor after the
callback and for keeping its managed handle state consistent through release.
Passthrough is best-effort per handle. If the kernel, runtime library, or
implementation does not support it, or `OpenBackingFileAsync` returns a
negative descriptor for a remote file, the wrapper logs the fallback and keeps
the handle on the normal managed asynchronous read path. Passthrough
unavailability alone does not return `ENOTSUP`.

### io_uring

`EnableIoUring` is not a fallback transport: it must be enabled by the FUSE
kernel module and accepted by libfuse. On Linux this normally requires
`/sys/module/fuse/parameters/enable_uring=1`; libfuse also requires the
`io_uring` mount option and negotiates `FUSE_CAP_OVER_IO_URING`. A failed
negotiation is reported in the session log and should be treated as a mount
qualification failure, not silently assumed to be active.

## Lifecycle

- Construct the session and keep both the operations object and session alive.
- Call `Start()` once; it launches the long-running FUSE loop.
- `WaitForExitAsync()` completes after unmount or a session failure.
- Call `Stop()` to request session unmount and loop exit.
- Dispose the session and operations after the loop has completed.

`FuseAsyncSession` mounts through `fusermount3`/libfuse and therefore requires
the native FUSE3 library, kernel FUSE support, an accessible `/dev/fuse`, and
permissions for the selected mount point. `AllowOther` may additionally
require `user_allow_other` in `/etc/fuse.conf` for non-root users.

## Inode tracking and notifications

`FuseAsyncSession.Inodes` exposes the managed path/inode table. Use it when the
filesystem needs to send notifications for a previously looked-up path:

```csharp
if (session.Inodes.TryGet("/movie/file.mkv", out var inode))
    session.Inodes.InvalidateInode(inode);

if (session.Inodes.TryGet("/movie", out var parent))
    session.Inodes.InvalidateEntry(parent, "file.mkv");
```

`InvalidateDirectories()` invalidates directory-entry attributes for all
known directory inodes without evicting file data. It is useful as a bounded
fallback, but applications should prefer targeted `InvalidateEntry`,
`DeleteEntry`, or `InvalidateInode` calls from their commit/event pipeline.

`FuseNotifications` provides the corresponding static native notification
facade (`InvalidateInode`, `InvalidateEntry`, and `DeleteEntry`) for code that
already owns native inode numbers. Notifications are best-effort and return a
Boolean indicating whether libfuse accepted the request.

These APIs are FUSE kernel-cache notifications, not Linux `inotify` events.
They invalidate what clients such as Plex see through the mount; they do not
emit an inotify event stream to applications. A filesystem that needs client
notifications must call the appropriate invalidation method after its backing
store has committed the change.

## Native callback coverage

The low-level session currently wires lookup, getattr, setattr, mkdir, unlink,
rename, open, read, write, create, readdir, opendir, releasedir, release, and
truncate plumbing. Unsupported low-level operations remain unset and should
be treated as unsupported by the filesystem implementation. `READDIRPLUS` is
optional and must remain disabled unless the corresponding native reply path
is implemented and tested.

## Validation

Build the library and run the native callback tests as described in
`BUILD.md`. Live validation should additionally test concurrent reads,
open-handle cancellation, directory additions/deletions, external unmount,
and a non-root `allow_other` mount on the target Linux distribution.
