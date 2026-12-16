# High-level mount benchmark

This benchmark is a live FUSE test, not a managed callback microbenchmark. It compares the synchronous high-level descriptor-backed `read_buf` path, the synchronous high-level managed-buffer `read` path, the asynchronous low-level `FuseAsyncSession` mount, and the synchronous high-level mount using `-s`. It reports sequential and concurrent random reads through the mounted path.

Run it on Linux with `/dev/fuse`, `libfuse3`, `dd`, and optionally `fio` available:

```sh
sh Tests/HighLevelBenchmark/run.sh /path/to/backing /path/to/mount 4096
```

The third argument is the sequential backing-file size in MiB. Optional arguments are file count, probe concurrency, and probe rounds; defaults are `10`, `10`, and `3`. The probe workload performs metadata reads and a 4 KiB read for each file, approximating a concurrent media-library scan. The script creates disposable files, mounts each implementation, measures all modes, and unmounts in a trap. It does not claim SSD saturation; record the host, kernel, libfuse version, filesystem, CPU and storage device with the results.
