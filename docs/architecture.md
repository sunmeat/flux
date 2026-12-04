# Architecture

## Runtime and bundled components

The core assembly contains the typed dispatcher and local event publisher. The single NuGet package ships it alongside Microsoft DI integration, generated registrations, diagnostics, and test tools.

## Architectural boundaries

```text
Application
    ├── message and handler contracts ──> Sunmeat.Flux
    ├── optional registration adapter ──> Sunmeat.Flux.DependencyInjection
    ├── optional diagnostics exporters ──> Sunmeat.Flux.Diagnostics
    └── optional source-generation tools ─> Sunmeat.Flux.Generators

Runtime dispatcher ──> Sunmeat.Flux contracts
Event-bus adapters ───> event contracts / runtime abstractions
```

- **Core contracts:** messages, handlers, mediator-facing interfaces, pipeline contracts, and inert standard .NET diagnostics instruments. The core library must not depend on a DI container, transport, logging provider, or telemetry SDK/exporter.
- **Dispatch runtime:** the core `FluxBuilder` collects explicitly registered typed handlers and `Build` creates an immutable `FrozenDictionary` snapshot. The runtime resolves the concrete message type and dispatches through typed invoker interfaces. Core does not reference `IServiceProvider`, `dynamic`, `DynamicInvoke`, or `MethodInfo.Invoke`.
- **Integration assemblies:** adapters remain separate from the core assembly. The published package declares the Microsoft DI dependency needed by its adapter.
- **Diagnostics:** `ActivitySource` and `Meter` are named `Sunmeat.Flux`; instruments do not install listeners or send data. `Sunmeat.Flux.Diagnostics` depends only on the core assembly and exports architecture snapshots without runtime handlers.
- **Microsoft DI adapter:** the `Sunmeat.Flux.DependencyInjection` assembly references DI abstractions and keeps DI outside the core assembly.
- **Event bus:** events are a distinct publish-only contract, not a request/reply operation. Routing uses the exact generic event type. Subscribers can be added and disposed safely while publications take an immutable snapshot. The default sequential fail-fast strategy returns a report with failed and skipped handlers; continue-on-error and bounded-parallel strategies are opt-in. Reports preserve exceptions and expose an explicit `ThrowIfFailed` operation. Publication participates in the nesting limit and inherits the caller’s cancellation and correlation. Bounded publication starts a fixed number of independent workers for synchronous and asynchronous handlers. Local publishes are held in process memory.

## Message model and flow

- `ICommand` / `ICommand<TResponse>` represent state-changing requests; the non-generic command uses `Unit`.
- `IQuery<TResponse>` represents a read request.
- `IRequest<TResponse>` is the common single-handler request abstraction.
- `IStreamRequest<TItem>` represents a single-handler request that produces a lazy asynchronous item stream.
- `INotification` is a local fan-out message. `IEvent` is an event-specific notification contract; `IEventBus` publishes events separately from mediator requests.
- `IRequestHandler<TRequest, TResponse>`, command/query handlers, and event handlers are statically typed contracts.
- `IFlux`, `ISender`, `IPublisher`, and `IEventBus` expose local mediator/event operations. No `IServiceCollection` or `IServiceProvider` is required.
- `Handle` / `HandleSync` register delegates. `Register` supports typed handler classes, existing instances, and per-dispatch factories. Handler types require a public parameterless constructor; factories are the extension point for externally constructed handlers.
- A built `IFlux` is an immutable registry snapshot. Registrations added to the builder later do not affect earlier instances.
- The legacy `IPipelineBehavior<TRequest, TResponse>` contract remains separate; `IFluxBehavior<TMessage, TResult>` is the active application pipeline API.

The implemented request path is:

```text
caller -> sender -> ordered behavior pipeline -> one registered request handler -> response
```

The streaming request path is separate from scalar request/response dispatch:

```text
caller -> StreamAsync -> ordered stream behaviors -> one stream handler -> lazy item enumeration
```

`StreamAsync` does not invoke the handler or buffer results until enumeration starts. Each enumeration starts a new dispatch; cancellation from the dispatch call and enumerator is propagated. Consumers should dispose enumerators, including when stopping early, so iterator resources are released.

## Diagnostics and Architecture Map

- The core's `Sunmeat.Flux` `ActivitySource` and `Meter` record scalar/stream request counts, total handling duration, failures and cancellations, event publication attempts, and failed event subscriber invocations.
- Activity names are `flux.request`, `flux.stream`, and `flux.event.publish`; metric names are `flux.requests`, `flux.request.duration` (milliseconds), `flux.request.errors`, `flux.request.cancellations`, `flux.event.publications`, and `flux.event.subscriber.errors`.
- No listener, exporter, telemetry SDK, collector, or network sender is configured by Flux. Telemetry only flows when an application explicitly connects a listener/exporter. Activity and metric tags exclude payloads, message/trace/correlation identifiers, exception messages, and personal data.
- `IFlux.Describe()` is provided as an extension method and reads the built runtime registry; it does not invoke handlers or resolve DI services. The snapshot contains only structural message/handler/subscriber/behavior metadata, known registration lifetimes, dispatch modes, and ordering.
- The diagnostics assembly exports the snapshot as deterministic Mermaid, JSON, or Markdown. Registered nodes/edges are distinct from inferred applicability edges for global behaviors. Display strings are escaped; request/event values and handler execution are never inspected.
- The working sample is in `examples/ArchitectureMap/`.

## Compile-time registrations

`Sunmeat.Flux.Generators` ships in the main package. Set `FluxGenerateHandlers` to `true` to enable the generator. Its incremental generator discovers source-declared concrete request/command, event, and stream handlers, then emits one stable registration extension named `AddGeneratedHandlers()`. Registrations flow through the public generic builder APIs and retain their typed invokers; the generated dispatch path does not use runtime reflection invocation. Closed generic message types and accessible nested handlers in non-generic containers are supported. Open generic handler definitions (including handlers nested in generic containers) and handlers lacking an accessible public parameterless constructor are skipped with a diagnostic; duplicate request/stream handlers are compile-time errors. Roslyn dependencies are private to the build tooling and are not runtime dependencies of the core library.

- The working sample is in `examples/GeneratedDispatch/`.

## Compile-time diagnostics

`Sunmeat.Flux.Analyzers` ships the `FLUX001`–`FLUX010` diagnostics and two focused code fixes. `FLUX001` checks duplicate scalar/stream handlers in one explicit builder chain or expression-bodied `AddFlux` options configuration. `FLUX002` reports a missing scalar/stream handler only when the registry is created by a visible `Flux.Create()...Build()` chain and the concrete dispatch is in the same method; it does not inspect event publication, DI containers, assembly scanning, or chains using `AddGeneratedHandlers()`. `FLUX003` and `FLUX006` identify abstract/ref-like and open/inaccessible/non-constructible direct handlers. `FLUX004` finds messages with conflicting response/item contracts. `FLUX005` reports omitted/default cancellation tokens in nested dispatches from handlers and behaviors. `FLUX007` detects repeated `AddGeneratedHandlers()` calls in the same builder chain. `FLUX008` finds standalone ignored `Task`/`ValueTask` dispatch calls; its code fix is offered only where adding `await` is valid in an async method. `FLUX009` requires a singleton DI registration and a matching `AddScoped<T>()` dependency visible in this compilation. `FLUX010` detects direct dispatch of the exact message type handled by the current handler/behavior.

These are proof-bounded checks, not whole-program assumptions: injected/external registries, conditional or scanned registrations, indirect dependency graphs, and cross-message recursion are not inferred. Absence of event subscribers never produces a missing-handler diagnostic. The package places the compiler analyzer and IDE code-fix assembly under `analyzers/dotnet/cs`; the package has no Roslyn runtime dependencies. Analyzer and code-fix tests assert IDs, severities, source locations, negative cases, and applied edits.

## Application pipeline

- `IFluxBehavior<TMessage, TResult>` receives the typed message, immutable `FluxContext`, `FluxNext<TResult>`, and cancellation token. It can execute before/after `next`, replace or transform the result, throw, or short-circuit by returning without invoking `next`.
- Streaming pipelines use `IFluxStreamBehavior<TRequest, TItem>` and `FluxStreamNext<TItem>`. `UseStream` supports global typed instances/types and exact request/item registrations; global behaviors precede per-message behaviors, and the first registration is outermost. Behaviors can transform items, run before/after enumeration, or short-circuit with another lazy stream.
- `Use<TBehavior>()` registers a global behavior instance. It participates only in pipelines for message/result pairs it implements. `Use<TMessage, TResult, TBehavior>()` and the instance overload register a behavior for one exact message/result pair.
- `UseOpenGeneric(typeof(Behavior<,>))` accepts a two-parameter open generic behavior with a public parameterless constructor. It is closed and constructed once during `Build()`, and then the typed behavior instance is cached in that request pipeline. Type closing/reflection is build-time only, never per dispatch.
- Ordering is deterministic: global registrations in registration order precede per-message registrations in registration order. The first behavior is outermost. Validation extension points are inserted before other per-message behaviors, preserving validator registration order.
- Behavior pipeline delegates are composed and cached in the immutable request registry during `Build()`. They are not rebuilt on each send. Global behavior instances are shared by concurrent dispatches and must be thread-safe.
- `IFluxValidator<TMessage>` is a dependency-free validation extension point. Validators may complete synchronously, return asynchronously, or throw; validation failures propagate and prevent downstream execution.
- Retry is opt-in via `WithRetry(FluxRetryOptions)`, requires an explicit predicate, and has a bounded maximum attempt count greater than one. Each retry reruns the whole behavior pipeline. Cancellation is never retried. Commands are not retried by default; enabling a retry policy for commands may invoke a handler multiple times and requires idempotency from the application.
- A cooperative timeout links the caller token to a timeout token passed through behaviors and handlers. It cannot forcibly stop code that ignores cancellation. Timeout expiry is represented as `FluxTimeoutException`, while caller cancellation remains cancellation.
- `FluxContext` is immutable and carries `MessageId`, `CorrelationId`, `CausationId`, and dispatch depth. A root call generates a new message/correlation ID; nested dispatch inherits context through an `AsyncLocal` execution scope or can pass `context.CreateChild()` explicitly. Parent cancellation flows into nested calls. The scope restores its prior value before returning to the caller, including incomplete operations, so parallel dispatches do not share context state.
- `MaxDispatchDepth` bounds nested dispatch. Calls deeper than the configured maximum throw `FluxRecursionLimitException` before entering their behavior pipeline.

## Microsoft.Extensions.DependencyInjection integration

- `AddFlux` registers one singleton `IFlux`, with `ISender`, `IPublisher`, and `IEventBus` resolving to that same dispatcher. The singleton retains an `IServiceScopeFactory`, never the root `IServiceProvider`; repeated `AddFlux` calls on one service collection fail explicitly.
- `FluxOptions.RegisterHandler`, `RegisterStreamHandler`, `RegisterCommandHandler`, `RegisterEventHandler`, `RegisterBehavior`, and `RegisterStreamBehavior` accept implementation types or provider-aware factories and a Microsoft `ServiceLifetime`. Optional `Scan` discovers closed scalar/stream handlers and behaviors plus open scalar behaviors, can filter scanned types, and defaults scanned implementations to scoped lifetime.
- Typed and open-generic DI behaviors run in the registration order configured through `FluxOptions`; the first registration is the outer middleware.
- Each request dispatch creates an `AsyncServiceScope` shared by its behaviors and request handler; each event-subscriber invocation gets an independent scope. A scope remains alive until the dispatch/handler finishes and is disposed asynchronously. Synchronous `IDisposable` and asynchronous `IAsyncDisposable` components are both disposed by the DI scope. Bounded-parallel event handlers each own a separate scope; default event publication stays sequential fail-fast.
- Each streaming enumeration creates an async DI scope before resolving stream behaviors/handler and keeps it alive until enumeration completes, is canceled, throws, or its enumerator is disposed. Re-enumerating the same `IAsyncEnumerable<TItem>` creates a fresh dispatch and scope.
- DI behaviors resolve from the current request-dispatch scope. Nested requests create a child dispatch scope and restore the parent's scope after completion. Behavior instances and scoped dependencies are not stored in the core pipeline delegate cache.
- The ambient DI scope is associated with its Flux registration owner so nested calls between separate Flux containers cannot resolve handlers from the wrong provider.
- Every DI registration is resolved by a unique keyed service registration. This preserves distinct event handlers and behavior registrations even when they share the same service interface. Scoped/transient factory delegates receive the corresponding invocation scope's provider; singleton factories follow normal container root-lifetime rules.
- Transient instances are tracked/disposed by their invocation scope; scoped instances live for that one invocation scope; singleton instances remain owned by the root container and are shared across invocations. As usual, singleton handlers/behaviors must be thread-safe and must not depend on scoped services.
- The integration tests build providers with scope validation enabled and cover concurrent and nested request dispatch, factory provider scope, all three lifetimes, shared request behavior/handler scopes, per-event scopes, bounded-parallel publication, and both disposal patterns.

The intended event path is:

```text
producer -> event bus -> zero or more event handlers / optional transport adapter
```

Requests require exactly one handler; duplicate registrations fail during builder configuration and missing handlers fail on dispatch with structured exceptions. Events support zero or more handlers. Sequential modes preserve registration order; fail-fast marks later handlers as skipped, while continue-on-error records each failure and proceeds. Bounded parallel mode starts no more workers than `MaxDegreeOfParallelism`, awaits all workers, and returns outcomes in registration order. Cancellation marks handlers that are not invoked as canceled, passes the token to active handlers, and awaits active work. All failures are retained in the report and aggregated; none are silently discarded.

## Performance and reliability constraints

- `ValueTask` is used at the async boundary; synchronous delegates and already-completed async handlers retain a synchronous completion path.
- Dispatch uses a frozen type-keyed lookup and typed invoker calls. It does not use `dynamic`, `DynamicInvoke`, or `MethodInfo.Invoke`.
- Cancellation tokens flow from entry points to handlers; future pipeline behaviors and transports must preserve them.
- Errors must remain observable; do not silently drop handler failures or substitute successful default values.
- Benchmark claims require reproducible benchmarks against comparable workloads. No throughput or allocation claim is made yet.

## Build and framework verification

The official .NET release index lists stable SDK releases for all declared target frameworks:

| Target framework | Stable SDK listed | Support status on 2026-12-03 |
| --- | --- | --- |
| `net8.0` | `8.0.428` | End of support: 2026-11-10 |
| `net9.0` | `9.0.321` | End of support: 2026-11-10 |
| `net10.0` | `10.0.404` | Active |
| `net11.0` | `11.0.100` | Active |

This confirms stable SDK availability, not equivalent runtime support. A local Release build with SDK `11.0.100` compiled all four declared TFMs; tests currently execute on `net10.0` only. No runtime compatibility claim is made for .NET 8, 9, or 11. Those target frameworks are retained because they were explicitly requested; users should account for the end-of-support status of .NET 8 and 9.

Sources: [official .NET release index](https://github.com/dotnet/core/blob/main/release-notes/releases-index.json), [official .NET 11 download page](https://dotnet.microsoft.com/en-us/download/dotnet/11.0).

## API and licensing research

The public contracts and license metadata were checked on 2026-12-03. The following are design references, not source-code dependencies or code to copy:

| Project | Public API observations | License observation |
| --- | --- | --- |
| [MediatR](https://github.com/LuckyPennySoftware/MediatR) | Separate `ISender` / `IPublisher`, generic request handlers, notifications, and pipeline behaviors. | The current repository describes RPL-1.5 or a separate commercial license; license-key configuration is documented. Flux uses neither its code nor license model. |
| [Mediator](https://github.com/martinothamar/Mediator) | Similar typed sender/publisher and handler contracts; source-generated dispatch is a notable performance/AOT direction. | MIT. |
| [Wolverine](https://github.com/JasperFx/wolverine) | Message bus APIs span local invocation, publishing, sending, middleware, and transports. | The repository identifies MIT; paid support/add-ons are distinct from the core project. Flux does not depend on them. |
| [MassTransit](https://github.com/MassTransit/MassTransit) | `IBus`, publish endpoints, consumers, and transport-level message context. | The checked `develop` branch identifies Apache-2.0. Verify the license of a specific release before drawing release-specific conclusions. |

The contracts here use familiar messaging concepts while remaining a new, small API under MIT. There is no required commercial feature tier, telemetry, or remote service.

## Related Sunmeat repository conventions

The foundation follows the repository organization and shared build-property patterns used by [Prism](https://github.com/sunmeat/prism), [Pulse](https://github.com/sunmeat/pulse), [Nexus](https://github.com/sunmeat/nexus), and [Guard](https://github.com/sunmeat/guard): root solution, `src`/`tests`/`examples`/`benchmarks`/`docs`/`scripts`, central nullable and deterministic build settings, and English/Ukrainian project documentation. Flux keeps its own package and API boundaries.

## Next architectural increments

1. Add source-generated registration without changing the dependency-free core.
2. Add examples, benchmark baselines, and verified CI coverage for all target frameworks.
