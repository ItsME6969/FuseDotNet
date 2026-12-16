# Building and testing FuseDotNet

Install Git, .NET 10 and 11 SDKs, a C compiler, pkg-config and libfuse 3 development headers. On Ubuntu:

```sh
sudo apt-get install libfuse3-dev pkg-config build-essential
```

At runtime, modern .NET resolves and validates `libfuse3.so.4` first and falls
back to `libfuse3.so.3`. The `.so.4` target is the libfuse 3.17+ ABI SONAME;
it is still libfuse 3, not a separate FUSE 4 API. Older .NET Framework and
.NET Standard 2.0/2.1 builds retain the direct `.so.3` path because those
target frameworks do not provide the resolver API used by modern .NET.

On FreeBSD, provide equivalent native tools and a compatible .NET installation. The library targets .NET Framework 4.8, .NET Standard 2.0/2.1 and .NET 8–11; see [README.md](README.md) for platform limitations and [Directory.Build.props](Directory.Build.props) for current targets. Building the library does not require mounting a filesystem.

From the root:

```sh
dotnet build FuseDotNet/FuseDotNet.csproj -c Release -p:GeneratePackageOnBuild=false -m:1
dotnet build MirrorFs/MirrorFs.csproj -c Debug
```

## Native callback regression checks

```sh
TEST_TARGET_FRAMEWORK=net10.0 sh Tests/CallbackTests/run.sh
TEST_TARGET_FRAMEWORK=net11.0 sh Tests/CallbackTests/run.sh
TEST_TARGET_FRAMEWORK=net10.0 sh Tests/OpenFlagsTests/run.sh
TEST_TARGET_FRAMEWORK=net11.0 sh Tests/OpenFlagsTests/run.sh
```

See the [callback tests](Tests/CallbackTests/README.md) and [open flags tests](Tests/OpenFlagsTests/README.md) for native shim requirements, overrides (`DOTNET`, `FUSE_CFLAGS`) and coverage. CI executes these on Ubuntu x64 and ARM64; consult [callback workflow](.github/workflows/callback-tests.yml) and [open flags workflow](.github/workflows/open-flags-tests.yml). The scripts do not need root privileges and do not perform a live mount.

For live tests, use a disposable backing directory and mount point with appropriate FUSE permissions; MirrorFs can modify backing data. Unmount before releasing resources. Test concurrency where relevant and record host OS, architecture, native libfuse version and runtime. A native shim pass is not live filesystem qualification.

To test the Alpine SONAME transition using real packages:

```sh
sh Tests/Alpine/run.sh
```

This runs Alpine 3.20 (`libfuse3.so.3`) and Alpine 3.23
(`libfuse3.so.4`).

## Packages

Release library builds normally generate the LTRData.FuseDotNet NuGet package; shared properties define output paths (including `LocalNuGetPath` when configured). The build above disables package generation for verification. See [publish-nuget.yml](.github/workflows/publish-nuget.yml) for authorized release automation. Local development does not require publishing credentials.
