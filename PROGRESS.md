# Development progress

## Current stage: Diagnostics and Architecture Map

Completed:

- Added standard-library `ActivitySource` and `Meter` instrumentation for requests, streams, event publications, errors, cancellations, durations, and subscriber failures. Instrumentation is opt-in through normal .NET listeners; Flux does not install exporters or send telemetry automatically.
- Kept telemetry free of payloads, identifiers, exception messages, and personal data.
- Added `IFlux.Describe()` to snapshot the built registry without invoking handlers. The architecture description captures messages, handlers, subscribers, behavior ordering, dispatch mode, registration mode, and known lifetimes; inferred relationships are explicitly marked.
- Added the separate `Sunmeat.Flux.Diagnostics` package with deterministic Mermaid, JSON, and Markdown exporters, including escaping and stable ordering.
- Added an Architecture Map example and diagnostics tests for registry contents, non-execution, DI lifetimes, deterministic/escaped exports, metrics, and telemetry tag privacy.
- Updated English/Ukrainian README and architecture documentation and the examples index.

Validation:

- `dotnet build Sunmeat.Flux.sln --configuration Release`: passed for all declared target frameworks (`net8.0`, `net9.0`, `net10.0`, `net11.0`), with 0 warnings and 0 errors.
- `dotnet test Sunmeat.Flux.sln --configuration Release --no-build`: passed; 93 tests total (72 core + 16 DI integration + 5 diagnostics), 0 failures, executed on `net10.0`.
- `dotnet run --project examples/ArchitectureMap/ArchitectureMap.csproj --configuration Release --no-build`: passed and emitted Mermaid, JSON, and Markdown maps.
- `dotnet pack src/Sunmeat.Flux.Diagnostics/Sunmeat.Flux.Diagnostics.csproj --configuration Release --no-build`: passed; package and symbols package created locally only. Nothing was published.
- `git diff --check`: passed.

Not implemented yet:

- Source-generated registrations, runnable examples, production benchmarks, and CI matrix.
- Remote/durable event-bus transports (the in-process bus does not promise durable or exactly-once delivery).
- NuGet publication (requires separate explicit authorization).
