# Alpine libfuse runtime matrix

This test uses the real Alpine `fuse3-libs` package and the managed resolver.
It deliberately covers the SONAME transition:

| Alpine image | libfuse package line | Runtime SONAME |
| --- | --- | --- |
| `3.20` | libfuse 3.16.x | `libfuse3.so.3` |
| `3.23` | libfuse 3.18.x | `libfuse3.so.4` |

Run from the repository root:

```sh
sh Tests/Alpine/run.sh
```

The Docker test checks that the required exports are present and that
`FuseAsyncSession` can initialize the managed resolver. It does not perform a
kernel mount; mounted Alpine qualification still requires `/dev/fuse`,
`fusermount3`, and the host's FUSE permissions.
