using System;

namespace FuseDotNet;

/// <summary>FUSE3 negotiation and lifecycle settings for an asynchronous mount.</summary>
public sealed class FuseAsyncOptions
{
    /// <summary>Optional maximum read size requested during FUSE negotiation.</summary>
    public uint? MaxRead { get; set; }
    /// <summary>Optional maximum readahead requested during FUSE negotiation.</summary>
    public uint? MaxReadahead { get; set; }
    /// <summary>Optional maximum number of background requests.</summary>
    public uint? MaxBackground { get; set; }
    /// <summary>Optional kernel congestion threshold.</summary>
    public uint? CongestionThreshold { get; set; }
    /// <summary>Requests asynchronous kernel reads.</summary>
    public bool AsyncRead { get; set; } = true;
    /// <summary>Requests readdir-plus support.</summary>
    public bool ReaddirPlus { get; set; }
    /// <summary>Requests parallel directory operations.</summary>
    public bool ParallelDirectoryOperations { get; set; } = true;
    /// <summary>Keeps cached file data across close/open.</summary>
    public bool KeepCache { get; set; }
    /// <summary>Enables direct I/O for opened files.</summary>
    public bool DirectIo { get; set; }
    /// <summary>Adds the libfuse allow_other mount option.</summary>
    public bool AllowOther { get; set; }
    /// <summary>Requests libfuse passthrough for handles supplied by the optional passthrough interface.</summary>
    public bool EnablePassthrough { get; set; }
    /// <summary>Uses fuse_reply_iov for pooled read buffers instead of fuse_reply_buf.</summary>
    public bool UseBufferVectors { get; set; } = true;
    /// <summary>Requests libfuse-over-io_uring transport. Requires libfuse .so.4 and kernel support.</summary>
    public bool EnableIoUring { get; set; }
    /// <summary>Optional io_uring queue depth passed to libfuse.</summary>
    public uint? IoUringQueueDepth { get; set; }
    /// <summary>Requests libfuse's kernel-managed io_uring buffer pool.</summary>
    public bool IoUringBufferPool { get; set; }
    public TimeSpan UnmountTimeout { get; set; } = TimeSpan.FromSeconds(15);
}
