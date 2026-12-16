using System.Buffers;
using System.Diagnostics;

namespace ProbeBench;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        if (args.Length < 4 || !int.TryParse(args[1], out var fileCount) || !int.TryParse(args[2], out var parallelism) || !int.TryParse(args[3], out var rounds))
        {
            Console.Error.WriteLine("Usage: ProbeBench <mount> <file-count> <parallelism> <rounds>");
            return 2;
        }

        if (fileCount <= 0 || parallelism <= 0 || rounds <= 0)
            throw new ArgumentOutOfRangeException("file-count, parallelism and rounds must be positive");

        var mount = Path.GetFullPath(args[0]);
        var semaphore = new SemaphoreSlim(parallelism, parallelism);
        var completed = 0;
        var errors = 0;
        var stopwatch = Stopwatch.StartNew();
        var tasks = new List<Task>(fileCount * rounds);

        for (var round = 0; round < rounds; round++)
        {
            for (var file = 0; file < fileCount; file++)
            {
                var path = Path.Combine(mount, $"fusedotnet-probe-{file:D3}.bin");
                tasks.Add(RunProbeAsync(path, semaphore));
            }
        }

        foreach (var task in tasks)
        {
            try
            {
                await task.ConfigureAwait(false);
                Interlocked.Increment(ref completed);
            }
            catch (Exception ex)
            {
                Interlocked.Increment(ref errors);
                Console.Error.WriteLine(ex.Message);
            }
        }

        stopwatch.Stop();
        var probesPerSecond = completed / Math.Max(stopwatch.Elapsed.TotalSeconds, 0.000001);
        Console.WriteLine($"probes: {completed}, errors: {errors}, elapsed: {stopwatch.Elapsed.TotalMilliseconds:F1} ms, probes/sec: {probesPerSecond:F1}, concurrency: {parallelism}");
        return errors == 0 ? 0 : 1;
    }

    private static async Task RunProbeAsync(string path, SemaphoreSlim semaphore)
    {
        await semaphore.WaitAsync().ConfigureAwait(false);
        try
        {
            var attributes = File.GetAttributes(path);
            if (attributes.HasFlag(FileAttributes.Directory))
                throw new IOException($"Expected a file, got a directory: {path}");

            var info = new FileInfo(path);
            _ = info.Length;
            _ = info.LastWriteTimeUtc;

            var buffer = ArrayPool<byte>.Shared.Rent(4096);
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.None);
                var read = RandomAccess.Read(stream.SafeFileHandle, buffer.AsSpan(0, 4096), 0);
                if (read == 0)
                    throw new EndOfStreamException($"Probe file was empty: {path} (stat length={info.Length}, stream length={stream.Length}, position={stream.Position})");
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }
        finally
        {
            semaphore.Release();
        }
    }
}
