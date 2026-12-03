# Development progress

## Current stage: Compile-time analyzers

Completed:

- Added the `Sunmeat.Flux.Analyzers` Roslyn analyzer package with semantic diagnostics FLUX001–FLUX010 for duplicate handlers, provably missing handlers in known closed registries, unsupported handler shapes, invalid message/response types, cancellation-token forwarding, unsupported generics/accessibility, duplicate generated registration, ignored dispatch awaitables, provable unsafe DI lifetimes, and direct recursive dispatch.
- Kept diagnostics conservative: analysis is limited to registrations and dispatch relationships visible in supported source shapes; external registrations, conditional or scanned registrations, event publications without subscribers, and unproven relationships are not treated as errors.
- Added code fixes to forward the current cancellation token (FLUX005) and await supported dispatch calls (FLUX008).
- Packaged the code-fix assembly separately from the command-line analyzer to avoid a Roslyn Workspaces dependency in the compiler analyzer. Both assemblies ship as analyzer assets; the package declares no Roslyn/runtime package dependencies.
- Added analyzer tests for all diagnostic IDs, severities, source locations, supported false-positive boundaries, and available code fixes. Updated the GeneratedDispatch example to compile with the analyzer and generator together, and documented analyzer behavior in English and Ukrainian.

Validation:

- `dotnet build Sunmeat.Flux.sln --configuration Release`: passed for `net8.0`, `net9.0`, `net10.0`, `net11.0`, and analyzer `netstandard2.0` targets, with 0 warnings and 0 errors.
- `dotnet test Sunmeat.Flux.sln --configuration Release --no-build`: passed; 120 tests total (72 core + 16 DI integration + 5 diagnostics + 9 generator + 18 analyzer), 0 failures.
- `dotnet test tests/Sunmeat.Flux.Analyzers.Tests/Sunmeat.Flux.Analyzers.Tests.csproj --configuration Release`: passed; all 18 analyzer/code-fix tests.
- `dotnet run --project examples/GeneratedDispatch/GeneratedDispatch.csproj --configuration Release --no-build`: passed with the generator and analyzer enabled.
- `dotnet pack src/Sunmeat.Flux.Analyzers/Sunmeat.Flux.Analyzers.csproj --configuration Release`: passed. Inspected the local package to verify both analyzer assets are present and the nuspec has no package dependencies. Package was created locally only; nothing was published.
- `git diff --check`: passed.

Not implemented yet:

- Production benchmarks and CI matrix.
- Remote/durable event-bus transports (the in-process bus does not promise durable or exactly-once delivery).
- NuGet publication (requires separate explicit authorization).
