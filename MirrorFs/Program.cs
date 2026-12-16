using FuseDotNet;
using FuseDotNet.Logging;
using System.Runtime.Versioning;

namespace MirrorFs;

public static class Program
{
#if NET5_0_OR_GREATER
    [SupportedOSPlatform("linux")]
    [SupportedOSPlatform("freebsd")]
#endif
    public static int Main(params string[] args)
    {
        try
        {
            Console.WriteLine($"Creating mirror file system with base path '{args[0]}'");
            using var operations = new MirrorFsOperations(args[0]);

            args = ["MirrorFs", .. args.Skip(1)];

            Console.WriteLine($"Starting fuse with arguments: '{string.Join("', '", args)}'");
            var options = FuseHighLevelOptions.ForHighThroughput();
            if (Environment.GetEnvironmentVariable("FUSEDOTNET_READ_BUF") == "0")
                options.UseReadBuffer = false;
            operations.Mount(args, new ConsoleLogger(), options);

            Console.WriteLine($"Fuse exit");

            return 0;
        }
        catch (Exception ex)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.Error.WriteLine(ex);
            Console.ResetColor();
            return ex is PosixException pex ? (int)pex.NativeErrorCode : ex.HResult;
        }
    }
}
