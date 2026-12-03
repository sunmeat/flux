# Development progress

## Release preparation

- Preserved the existing typed core, Microsoft DI adapter, stream support, Architecture Map, incrementally generated registrations, and analyzer and code-fix packages.
- Added `Sunmeat.Flux.Testing` with bounded attempt recording, real dispatcher wrapping, arranged handlers, and order, count and predicate assertions.
- Nested event publication now inherits cancellation and correlation and uses the dispatch depth limit. Bounded workers preserve concurrency for synchronous and asynchronous handlers. A canceled empty publication reports cancellation.
- Handler classification uses closed typed contracts on the explicit and generated paths, allowing their native build without a trimming warning from runtime interface enumeration.
- Added packaged-consumer smoke checks, a scoped Orders API, a Quick Start, a publish-and-run smoke example, and benchmark comparisons. CI builds and verifies on Linux, Windows and macOS and produces a local-package artifact on Linux.
- Reworked both README files in the Sunmeat ecosystem format. The packages include the Markdown docs, MIT license, Source Link metadata and original Flux icon. GitHub funding uses Patreon and Monobank.

### Verified locally

- Debian 13 x64 with .NET SDK 11.0.100. Release solution build completed with no compiler warnings or errors. Runtime libraries built for net8.0, net9.0, net10.0 and net11.0. Roslyn packages use netstandard2.0.
- 125 tests passed on .NET 10 with coverage (77 core including the recorder, 16 DI, 5 diagnostics, 9 generator, 18 analyzer). Union line coverage across the seven Flux assemblies was 2,279/2,729 (83.5%); core line coverage was 1,139/1,378 (82.7%).
- The Orders API returned 201 for creation, the stored order from GET, and 409 on duplicate creation.
- The typed core smoke program exercises explicit and generated dispatch, typed behaviors, events, cancellation and missing handlers. Native AOT and trimmed execution were verified on Linux x64.
- NuGet's advisory audit reported no known vulnerable dependencies for the restored graph. Benchmark-only dependencies are separate from Flux packages. See [third-party notices](THIRD-PARTY-NOTICES.md).
- The [benchmark report](benchmarks/README.md) records ten scalar combinations. All five fan-out configurations also ran as a dry smoke check. The shared host and three measured iterations limit scalar timing comparisons.
- `bash scripts/check-readme.sh` validated local links, the tested C# example, both languages and the funding configuration.

### Reproducible commands

```shell
dotnet restore Sunmeat.Flux.sln
dotnet format Sunmeat.Flux.sln --verify-no-changes --no-restore
dotnet build Sunmeat.Flux.sln -c Release --no-restore
dotnet test Sunmeat.Flux.sln -c Release --no-build --collect "XPlat Code Coverage"
dotnet package list --vulnerable --include-transitive --no-restore
dotnet pack Sunmeat.Flux.sln -c Release --no-build -o artifacts
bash scripts/check-readme.sh
bash scripts/check-package.sh artifacts
```

Native checks are documented in [Compatibility](docs/compatibility.md). Benchmark commands and environment are recorded in [Benchmarks](benchmarks/README.md).

### Local packages

The inspected build produced the files below in `artifacts/`. File sizes can vary with commit metadata and documentation.

| Package version 1.0.0 | NuGet bytes | Symbol bytes |
| --- | ---: | ---: |
| Sunmeat.Flux | 221,424 | 67,701 |
| Sunmeat.Flux.DependencyInjection | 106,374 | 43,686 |
| Sunmeat.Flux.Diagnostics | 38,609 | 30,615 |
| Sunmeat.Flux.Testing | 57,592 | 31,566 |
| Sunmeat.Flux.Generators | 26,825 | Compiler assets |
| Sunmeat.Flux.Analyzers | 40,057 | Compiler and IDE assets |

All six package archives and four symbol archives passed inspection. On .NET 8.0.34, 9.0.23, 10.0.11 and 11.0.0, three fresh consumers used an isolated cache and the local packages for each runtime. The installed analyzer reported FLUX001 for a duplicate handler on each runtime. Packages were built for local review. [Local installation and future publishing](docs/publishing.md) describes the release procedure.

### Release status

Ready for review. The local validation covered Linux x64. CI carries the Windows and macOS verification. The Windows README checker now opens the bilingual files as UTF-8 explicitly.

### Review boundaries

The Linux native checks cover explicit and generated core dispatch. Reflection-driven DI scanning and open-generic activation are JIT configurations. The code supports exact-type local event routing and reports handler outcomes. Durable delivery, outbox/inbox and brokers remain [roadmap items](ROADMAP.md).
