# Development progress

## Current stage: Streaming requests

Completed:

- Added `IStreamRequest<TItem>`, typed `IStreamRequestHandler<TRequest, TItem>`, and `ISender.StreamAsync` without changing scalar request APIs.
- Added lazy stream handler registration for delegates, handler types, existing instances, and factories. Each enumeration starts a new dispatch; results are not buffered.
- Added an immutable stream-handler registry and cached typed pipeline delegates, with global/per-message `IFluxStreamBehavior<TRequest, TItem>` support, deterministic ordering, before/after execution, and short-circuiting.
- Propagated dispatch, enumerator, and parent cancellation tokens; streaming dispatch also honors existing recursion limits and cooperative timeout behavior. Enumerator disposal and handler exceptions propagate.
- Added DI stream handler/behavior registrations and optional assembly scanning. Each enumeration owns an async DI scope through completion, cancellation, failure, or enumerator disposal; repeated enumeration creates a fresh scope.
- Added tests for lazy execution, repeated enumeration, handler registration forms, deterministic middleware, short-circuiting, cancellation, timeout, errors during enumeration, early-break disposal, scoped DI lifetime/disposal, and assembly scanning.
- Updated English/Ukrainian README and architecture documentation with lazy/re-enumeration and scope-lifetime semantics.

Validation:

- `dotnet build Sunmeat.Flux.sln --configuration Release --no-restore`: passed for `net8.0`, `net9.0`, `net10.0`, and `net11.0`, with 0 warnings and 0 errors.
- `dotnet test Sunmeat.Flux.sln --configuration Release --no-restore`: passed; 88 tests total (72 core + 16 DI integration), 0 failures, executed on `net10.0`.
- Core source contains no `dynamic`, `DynamicInvoke`, or `MethodInfo.Invoke` usage.

Not implemented yet:

- Source-generated registrations, runnable examples, production benchmarks, and CI matrix.
- Remote/durable event-bus transports (the in-process bus does not promise durable or exactly-once delivery).
- NuGet publication (requires separate explicit authorization).
