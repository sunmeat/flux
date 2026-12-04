# Compatibility

| Capability | Target and verification scope |
| --- | --- |
| Runtime assemblies | Compile for net8.0, net9.0, net10.0 and net11.0 |
| Full test suite | net10.0 |
| Generator and analyzer | netstandard2.0 build assets for compatible Roslyn hosts |
| Trimmed and Native AOT | Linux x64 smoke tests on the explicit and generated core paths |
| Reflection-driven DI scanning and open-generic behavior configuration | JIT scenarios. Outside the Native AOT validation scope |
| Native AOT on Windows and macOS | Untested |
| Distributed transports and durable delivery | Future work |

CI checks Linux, Windows and macOS. The [development record](../PROGRESS.md) describes the runs that have completed. Targeting a framework does not extend Microsoft's servicing lifecycle.

Run the actual trimmed and native consumers with the following commands on Linux x64. Install a native compiler and zlib development headers for Native AOT.

```shell
dotnet publish examples/GeneratedDispatch -c Release -r linux-x64 --self-contained true -p:FluxTrimSmoke=true -o artifacts/trimmed
./artifacts/trimmed/GeneratedDispatch
dotnet publish examples/GeneratedDispatch -c Release -r linux-x64 -p:FluxNativeSmoke=true -o artifacts/native
./artifacts/native/GeneratedDispatch
```
