# Development progress

## Current stage: in-process event bus

Completed:

- Added `IEventBus` subscriptions for typed handler instances, async delegates, and sync delegates, with disposable unsubscription.
- Implemented exact generic-type routing and thread-safe subscription snapshots; concurrent publishes do not share mutable result state.
- Added default sequential fail-fast, sequential continue-on-error, and bounded-parallel strategies with configurable maximum concurrency.
- Added immutable publication results with `Succeeded`, `Failed`, `Canceled`, and `Skipped` statuses, retained exceptions, aggregate failures, and explicit `ThrowIfFailed()`.
- Added cancellation-aware sequential and parallel execution. Bounded workers are awaited, failures remain observable, and events with no subscribers complete successfully.
- Added 16 event bus tests for ordering, exact type, failure strategies, aggregation, cancellation and in-flight work, concurrency bounds (including synchronous handlers), parallel publications, disposal, handler instances, and struct events.
- Updated English/Ukrainian README and architecture documentation with API, cancellation, error, and delivery guarantees.

Validation:

- Stable SDK releases were confirmed from the official .NET release index. SDK `11.0.100` is installed in the validation environment; the machine-provided SDK is `10.0.403`.
- .NET 8 and .NET 9 reached end of support on 2026-11-10; they remain declared targets as requested. Their presence in the TFM list is not a support guarantee.
- `dotnet build Sunmeat.Flux.sln --configuration Release`: passed; compiled `net8.0`, `net9.0`, `net10.0`, and `net11.0` with 0 warnings and 0 errors.
- `dotnet test Sunmeat.Flux.sln --configuration Release`: passed; 45 tests, 0 failures, on `net10.0`.
- `dotnet pack src/Sunmeat.Flux/Sunmeat.Flux.csproj --configuration Release --no-build`: passed locally. The package metadata is MIT / version `1.0.0`, has an empty dependency group for every TFM, and was not published.
- `dynamic`, `DynamicInvoke`, and `MethodInfo.Invoke` are absent from the core implementation.

Not implemented yet:

- Pipeline behavior execution and registration.
- Remote/durable event-bus transports (the in-process bus does not promise durable or exactly-once delivery).
- Optional DI/source-generator packages, runnable examples, production benchmarks, and CI matrix.
- NuGet publication (requires separate explicit authorization).
