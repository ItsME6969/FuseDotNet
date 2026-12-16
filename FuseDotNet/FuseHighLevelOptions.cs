using System;
using System.Collections.Generic;

namespace FuseDotNet;

/// <summary>Optional high-level libfuse negotiation settings.</summary>
public sealed class FuseHighLevelOptions
{
    /// <summary>Requested maximum read size. The kernel/libfuse value wins when lower.</summary>
    public uint? MaxRead { get; set; }

    /// <summary>Requested maximum write buffer size used to negotiate large FUSE requests.</summary>
    public uint? MaxWrite { get; set; }

    /// <summary>Requested maximum kernel readahead size.</summary>
    public uint? MaxReadahead { get; set; }

    /// <summary>Requested maximum number of background requests.</summary>
    public uint? MaxBackground { get; set; }

    /// <summary>Requested congestion threshold for background requests.</summary>
    public uint? CongestionThreshold { get; set; }

    /// <summary>Enables descriptor-backed <c>read_buf</c> when the implementation supports it.</summary>
    public bool UseReadBuffer { get; set; } = true;

    /// <summary>Creates conservative high-throughput defaults for local SSD-backed mounts.</summary>
    public static FuseHighLevelOptions ForHighThroughput() => new()
    {
        MaxRead = 1024 * 1024,
        MaxWrite = 1024 * 1024,
        MaxReadahead = 1024 * 1024,
        MaxBackground = 64,
        CongestionThreshold = 48
    };

    internal void Apply(ref FuseConnInfo connection)
    {
        if (MaxRead.HasValue) connection.max_read = Negotiate(connection.max_read, MaxRead.Value);
        if (MaxWrite.HasValue) connection.max_write = MaxWrite.Value;
        // libfuse initializes this field from its conservative default before
        // invoking the filesystem. That value is a starting point, not a
        // negotiated upper bound; the requested value must be allowed to
        // increase it when the filesystem opts into a larger readahead.
        if (MaxReadahead.HasValue) connection.max_readahead = MaxReadahead.Value;
        // These are filesystem-selected queue controls. libfuse initializes
        // them with conservative defaults, but those values are not an
        // upper bound; the kernel validates the requested values during the
        // FUSE_INIT handshake.
        if (MaxBackground.HasValue) connection.max_background = MaxBackground.Value;
        if (CongestionThreshold.HasValue) connection.congestion_threshold = CongestionThreshold.Value;
        if (connection.max_background != 0 && connection.congestion_threshold > connection.max_background)
            connection.congestion_threshold = connection.max_background;
    }

    internal void AddMountOptions(List<string> arguments)
    {
        // libfuse requires max_read to be supplied during option parsing as
        // well as through fuse_conn_info. The other connection values are
        // applied during initialization because this is not accepted as a
        // mount option by all supported libfuse versions.
        AddOption(arguments, "max_read", MaxRead);
    }

    internal void Validate()
    {
        if (MaxRead is 0 or < 0 || MaxWrite is 0 or < 0 || MaxReadahead is 0 or < 0 || MaxBackground is 0 or < 0 || CongestionThreshold is 0 or < 0)
            throw new ArgumentOutOfRangeException(nameof(FuseHighLevelOptions), "FUSE negotiation values must be positive.");
    }

    private static uint Negotiate(uint kernelValue, uint requested)
        => kernelValue == 0 ? requested : Math.Min(kernelValue, requested);

    private static void AddOption(List<string> arguments, string name, uint? value)
    {
        if (value.HasValue && !arguments.Exists(argument => argument.IndexOf(name + "=", StringComparison.OrdinalIgnoreCase) >= 0))
            arguments.Insert(Math.Max(0, arguments.Count - 1), $"-o{name}={value.Value}");
    }
}
