using System;
using System.Collections.Generic;

namespace FuseDotNet;

/// <summary>Optional high-level libfuse negotiation settings.</summary>
public sealed class FuseHighLevelOptions
{
    /// <summary>Requested maximum read size. The kernel/libfuse value wins when lower.</summary>
    public uint? MaxRead { get; set; }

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
        MaxReadahead = 1024 * 1024,
        MaxBackground = 64,
        CongestionThreshold = 48
    };

    internal void Apply(ref FuseConnInfo connection)
    {
        if (MaxRead.HasValue) connection.max_read = Negotiate(connection.max_read, MaxRead.Value);
        if (MaxReadahead.HasValue) connection.max_readahead = Negotiate(connection.max_readahead, MaxReadahead.Value);
        if (MaxBackground.HasValue) connection.max_background = Negotiate(connection.max_background, MaxBackground.Value);
        if (CongestionThreshold.HasValue) connection.congestion_threshold = Negotiate(connection.congestion_threshold, CongestionThreshold.Value);
        if (connection.max_background != 0 && connection.congestion_threshold > connection.max_background)
            connection.congestion_threshold = connection.max_background;
    }

    internal void AddMountOptions(List<string> arguments)
    {
        // libfuse currently requires max_read to be supplied during option
        // parsing as well as through fuse_conn_info. The other connection
        // values are applied during init and are not mount options on all
        // supported libfuse versions.
        AddOption(arguments, "max_read", MaxRead);
    }

    internal void Validate()
    {
        if (MaxRead is 0 or < 0 || MaxReadahead is 0 or < 0 || MaxBackground is 0 or < 0 || CongestionThreshold is 0 or < 0)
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
