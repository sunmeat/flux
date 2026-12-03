# Development progress

## Current stage: typed mediator and CQRS core

Completed:

- Established the solution, core library, test project, central build/package configuration, SDK pin, MIT license, and required repository directories.
- Added dependency-free contracts for commands, queries, requests, events, typed handlers, sender, publisher, and Flux.
- Implemented `Flux.Create()`, fluent async/sync lambda registration, typed class/instance/factory registration, and `Build()`.
- Added immutable `FrozenDictionary` handler snapshots, duplicate/missing/mismatched handler checks, structured exceptions, cancellation propagation, and synchronous `ValueTask` completion paths.
- Implemented sequential local event publication with multiple handlers, ordered delivery, and visible handler failures.
- Added 26 focused runtime tests covering commands, queries, general requests, records/classes/structs, nullable results, registration modes, immutable snapshots, cancellation, exceptions, and events.
- Updated English/Ukrainian README and architecture guidance with the working API and explicit delivery/runtime semantics.

Validation:

- Stable SDK releases were confirmed from the official .NET release index. SDK `11.0.100` is installed in the validation environment; the machine-provided SDK is `10.0.403`.
- .NET 8 and .NET 9 reached end of support on 2026-11-10; they remain declared targets as requested. Their presence in the TFM list is not a support guarantee.
- `dotnet build Sunmeat.Flux.sln --configuration Release`: passed; compiled `net8.0`, `net9.0`, `net10.0`, and `net11.0` with 0 warnings and 0 errors.
- `dotnet test Sunmeat.Flux.sln --configuration Release`: passed; 29 tests, 0 failures, on `net10.0`.
- `dotnet pack src/Sunmeat.Flux/Sunmeat.Flux.csproj --configuration Release --no-build`: passed locally. The package metadata is MIT / version `1.0.0`, has an empty dependency group for every TFM, and was not published.
- `dynamic`, `DynamicInvoke`, and `MethodInfo.Invoke` are absent from the core implementation.

Not implemented yet:

- Pipeline behavior execution and registration.
- Remote/durable event-bus transports.
- Optional DI/source-generator packages, runnable examples, production benchmarks, and CI matrix.
- NuGet publication (requires separate explicit authorization).
