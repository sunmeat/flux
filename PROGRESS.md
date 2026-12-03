# Development progress

## Current stage: Incremental source generator

Completed:

- Added the `Sunmeat.Flux.Generators` Roslyn analyzer package using `IIncrementalGenerator`. It discovers concrete request/command, event, and streaming handlers, then generates a stable `AddGeneratedHandlers()` registration extension with fully qualified type names and deterministic registration ordering.
- Generated registrations call the existing typed `FluxBuilder.Register*` APIs, which create direct strongly typed invokers; Roslyn is isolated to the build-time analyzer package.
- Added diagnostics for unsupported open generic/non-constructible handlers and duplicate request/stream handlers. Multiple event subscribers remain supported.
- Added Roslyn compilation tests that compile and execute generated code covering nested handlers, closed generic request types, commands, query/results, events, and streaming. Added deterministic hint/output, dispatch-kind separation, duplicate request/stream handlers, unsupported generic containers, cancellation, and cached-incremental-step tests.
- Added a runnable GeneratedDispatch example and updated English/Ukrainian documentation.

Validation:

- `dotnet build Sunmeat.Flux.sln --configuration Release`: passed for `net8.0`, `net9.0`, `net10.0`, `net11.0`, and the `netstandard2.0` analyzer, with 0 warnings and 0 errors.
- `dotnet test Sunmeat.Flux.sln --configuration Release --no-build`: passed; 102 tests total (72 core + 16 DI integration + 5 diagnostics + 9 generator), 0 failures.
- `dotnet run --project examples/GeneratedDispatch/GeneratedDispatch.csproj --configuration Release --no-build`: passed and exercised generated query/command registrations.
- `dotnet pack src/Sunmeat.Flux.Generators/Sunmeat.Flux.Generators.csproj --configuration Release --no-build`: passed. Inspected the package to verify the analyzer DLL is under `analyzers/dotnet/cs` and the nuspec has no Roslyn/runtime dependencies. Package was created locally only; nothing was published.
- `git diff --check`: passed.

Not implemented yet:

- Production benchmarks and CI matrix.
- Remote/durable event-bus transports (the in-process bus does not promise durable or exactly-once delivery).
- NuGet publication (requires separate explicit authorization).
