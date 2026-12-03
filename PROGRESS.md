# Development progress

## Current stage: application pipeline

Completed:

- Added typed `IFluxBehavior<TMessage, TResult>`, `FluxNext<TResult>`, and dependency-free `IFluxValidator<TMessage>` contracts.
- Added global, per-message, and open-generic behavior registration. Global behaviors execute before per-message behaviors; registration order is deterministic, and the first behavior is outermost. Validators retain registration order and run before other per-message behaviors.
- Added before/after middleware execution, result transformation and short-circuiting. Pipeline delegates and behavior instances are bound once per request during `Build()` and cached in the immutable runtime registry.
- Added immutable `FluxContext` with message, correlation, causation, and dispatch-depth metadata. Nested dispatch inherits context and parent cancellation through an async-local scope; explicit child contexts are supported, and parallel dispatch context isolation is tested.
- Added a configurable nested dispatch depth limit, cooperative per-dispatch timeout, and structured recursion/timeout exceptions. Caller cancellation remains cancellation.
- Added opt-in bounded retry requiring an explicit predicate. Retry reruns the full behavior pipeline, never retries cancellation, and is disabled by default.
- Added 17 pipeline tests covering middleware ordering/cache/short-circuit, open generic behaviors, validation, metadata, nested dispatch and depth, retry behavior, timeout/cancellation, context isolation, and exception propagation.
- Updated English and Ukrainian README and architecture documentation.

Validation:

- `dotnet build Sunmeat.Flux.sln --configuration Release`: passed; compiled `net8.0`, `net9.0`, `net10.0`, and `net11.0` with 0 warnings and 0 errors.
- `dotnet test Sunmeat.Flux.sln --configuration Release`: passed; 62 tests, 0 failures, on `net10.0`.
- `git diff --check`: passed.
- No packages were published.

Not implemented yet:

- Optional DI/source-generator packages, runnable examples, production benchmarks, and CI matrix.
- Remote/durable event-bus transports (the in-process bus does not promise durable or exactly-once delivery).
- NuGet publication (requires separate explicit authorization).
