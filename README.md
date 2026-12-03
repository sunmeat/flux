# Sunmeat.Flux

**High-performance Mediator, CQRS and Event Bus for .NET.**<br>
**Modern messaging. Zero friction.**

Sunmeat.Flux is an MIT-licensed .NET messaging library by Oleksandr Zahoruiko and sunmeat.dev. Its core is designed to work without a required dependency-injection container, telemetry SDK/exporter, paid features, or runtime package dependencies.

## Project status

The core mediator, CQRS, request pipeline, and local Event Bus are implemented with typed handlers, cached middleware delegates, immutable registries/contexts, cancellation, and bounded event publication. Microsoft DI integration is available as the separate `Sunmeat.Flux.DependencyInjection` package. Remote or durable event transports and production benchmarks are not implemented yet.

The project declares target frameworks `net8.0`, `net9.0`, `net10.0`, and `net11.0`. SDK releases for all four target versions are available; .NET 8 and .NET 9 reached end of support on November 10, 2026. See [the architecture and framework notes](docs/architecture.md) for validation status and references.

## Repository layout

- `src/` — library projects.
- `tests/` — automated tests.
- `examples/` — runnable usage examples.
- `benchmarks/` — performance benchmarks.
- `docs/` — English documentation.
- `docs/uk/` — Ukrainian documentation.
- `scripts/` — development and CI helper scripts.

## Build and test

Requires the stable .NET SDK `11.0.100` or a later feature-band SDK in the 11.0 channel.

```sh
dotnet build Sunmeat.Flux.sln
dotnet test Sunmeat.Flux.sln
```

Packages are not published to NuGet as part of this project setup.

## Diagnostics and Architecture Map

The core exposes opt-in `ActivitySource` and `Meter` instruments named `Sunmeat.Flux`. Activities are `flux.request`, `flux.stream`, and `flux.event.publish`. Metrics are `flux.requests`, `flux.request.duration` (milliseconds), `flux.request.errors`, `flux.request.cancellations`, `flux.event.publications`, and `flux.event.subscriber.errors`. Flux installs no listener, exporter, collector, or network sender; applications opt in by connecting their own diagnostics infrastructure. Instrument tags contain only message kind and dispatch mode, never payloads, identifiers, exception messages, or personal data.

Install `Sunmeat.Flux.Diagnostics` to export the actual registry snapshot:

```csharp
using Sunmeat.Flux.Diagnostics;

var architecture = flux.Describe(); // Does not execute handlers.
var mermaid = architecture.ToMermaid();
var json = architecture.ToJson();
var markdown = architecture.ToMarkdown();
```

The Architecture Map includes registered message, handler, subscriber, and pipeline behavior nodes, dispatch modes, order, and known lifetimes. Global behavior applicability is marked as an inferred static relationship; other edges correspond to actual registrations. Only structural type/registration metadata is exported, never message instances or payloads. Mermaid and Markdown labels are escaped, and output ordering is deterministic. See the [working Architecture Map example](examples/ArchitectureMap/).

## Compile-time handler registration

Reference `Sunmeat.Flux.Generators` as an analyzer to generate typed registrations for concrete handlers with public parameterless constructors:

```csharp
var flux = Flux.Create()
    .AddGeneratedHandlers()
    .Build();
```

The incremental generator supports request/command, event, and stream handlers, including closed generic message types and accessible nested handlers in non-generic containers. Duplicate request or stream handlers produce a compile-time diagnostic. Open generic handler definitions (including handlers nested in generic containers) and handlers without a public parameterless constructor are reported and omitted. Generated code calls the typed builder registration APIs directly; Roslyn is only a build-time dependency. See the [GeneratedDispatch example](examples/GeneratedDispatch/).

## Compile-time diagnostics

Reference `Sunmeat.Flux.Analyzers` as an analyzer to enable `FLUX001`–`FLUX010`. The rules cover provable duplicate/missing registrations in explicit closed registries, unsupported handler shapes, conflicting message contracts, cancellation forwarding, repeated generated registration calls, ignored dispatch awaitables, locally provable singleton/scoped dependency conflicts, and direct same-message recursion. Safe code fixes forward `cancellationToken` and add `await` in async methods.

The analyzer is deliberately conservative: missing-handler checks apply only to an explicit `Flux.Create()...Build()` chain and a concrete dispatch in the same method; they are skipped when generated registrations are present. Event publication without subscribers is valid. DI lifetime checks require both a singleton registration and the scoped service registration to be visible in the current compilation. External `IFlux` or DI registrations are not assumed complete. Roslyn and code-fix dependencies are build/IDE-time assets only.

## Quick start

```csharp
using Sunmeat.Flux;

var flux = Flux.Create()
    .HandleSync<GetGreeting, string>(query => $"Hello, {query.Name}!")
    .HandleSync<ChangeName>(command => Console.WriteLine(command.Name))
    .Build();

var greeting = await flux.QueryAsync<string>(new GetGreeting("Flux"));
await flux.SendAsync(new ChangeName("Flux"));

public sealed record GetGreeting(string Name) : IQuery<string>;
public sealed record ChangeName(string Name) : ICommand;
```

Handlers can be synchronous or return `ValueTask<TResult>`/`ValueTask`. Register an existing handler instance with `Register<TRequest, TResult>(handler)`, a handler type with `Register<TRequest, TResult, THandler>()`, or a factory with `Register<TRequest, TResult>(() => handler)`. Handler types and factories create a handler per dispatch; instances are reused. The core package has no DI dependency.

## Streaming requests

Implement `IStreamRequest<TItem>` and register an `IStreamRequestHandler<TRequest, TItem>` with `RegisterStream` or a delegate with `HandleStream`. `ISender.StreamAsync` returns a lazy `IAsyncEnumerable<TItem>`; no handler is invoked and no items are buffered until enumeration begins. Every enumeration is a new dispatch and invokes the handler again. Cancellation supplied to `StreamAsync` and to enumeration (`GetAsyncEnumerator`/`WithCancellation`) is propagated to the handler. Dispose the enumerator (including by breaking from `await foreach`) to release resources promptly.

Streaming middleware implements `IFluxStreamBehavior<TRequest, TItem>` and is registered with `UseStream`; global behaviors run before per-message behaviors, in registration order. A behavior can transform items, perform work before/after enumeration, or return an alternate stream without calling `next`. The DI package keeps the per-enumeration scope alive until enumeration completes, is canceled, fails, or the enumerator is disposed.

## Microsoft.Extensions.DependencyInjection

Install `Sunmeat.Flux.DependencyInjection` to opt in to Microsoft DI; the core package remains usable without it.

```csharp
using Microsoft.Extensions.DependencyInjection;
using Sunmeat.Flux.DependencyInjection;

services.AddFlux(options => options
    .RegisterHandler<GetGreeting, string, GetGreetingHandler>(ServiceLifetime.Scoped)
    .RegisterBehavior<GetGreeting, string, TimingBehavior>(ServiceLifetime.Transient)
    .Scan(typeof(AnotherHandler).Assembly));

var sender = serviceProvider.GetRequiredService<ISender>();
var greeting = await sender.QueryAsync<string>(new GetGreeting("Flux"));
```

`AddFlux` registers a singleton dispatcher that retains only `IServiceScopeFactory`, never the root provider. Each request dispatch creates an async DI scope shared by its behaviors and handler; each event-subscriber invocation gets its own scope. Streaming requests keep their async scope alive until enumeration ends or the enumerator is disposed. Scoped services are therefore scoped to one request dispatch, stream enumeration, or event handler, including concurrent and nested dispatches. Transient and singleton lifetimes follow Microsoft DI ownership and disposal rules. `RegisterHandler`, `RegisterStreamHandler`, `RegisterCommandHandler`, `RegisterEventHandler`, `RegisterBehavior`, and `RegisterStreamBehavior` support provider-aware factories; scoped/transient factories receive the invocation scope provider, while singleton factories follow the container's root-lifetime rules. Behaviors execute in registration order. Assembly scanning is opt-in and scanned types default to scoped lifetime. Event publication remains sequential fail-fast by default; bounded parallel publication creates an independent scope per subscriber invocation.

## Application pipeline

Implement `IFluxBehavior<TMessage, TResult>` and register it with `Use<TMessage, TResult, TBehavior>()` for one message/result pair, or `Use<TBehavior>()` for a global typed behavior instance. Use `UseOpenGeneric(typeof(Behavior<,>))` for an open generic behavior. Registration order is deterministic: global behaviors run first, then per-message behaviors; the first registered behavior is outermost. Behaviors can run before/after `next` or short-circuit by returning a result. Behaviors shared through global instance registration should be thread-safe.

`UseValidator<TMessage, TResult>()` adds an optional validation extension point. Configure `WithMaxDispatchDepth` and `WithTimeout` for nested dispatch protection and cooperative cancellation. Nested dispatches automatically inherit immutable `FluxContext` correlation/causation and parent cancellation; pass `context.CreateChild()` to explicitly create a child context.

Retry is disabled by default. `WithRetry` requires an explicit retry predicate and a bounded maximum attempt count; each retry reruns the entire behavior pipeline, and cancellation is never retried. Enabling retries can execute commands more than once, so apply it only when the operation is safe to repeat. Pipelines are composed once during `Build()` and cached for dispatch.

`IFlux` is also an `IEventBus`. Subscribe with `Subscribe` or `SubscribeSync`; the returned `IDisposable` removes that subscription. Event routing uses the exact generic event type. By default, `PublishAsync` invokes handlers sequentially and stops after the first failure. Configure `SequentialContinueOnError` or `BoundedParallel` through `EventPublicationOptions`. The publication report preserves every handler status and exception; `ThrowIfFailed()` throws the collected failures as an `AggregateException`.

No subscribers is a successful publication. Cancellation is represented in the report, and active bounded-parallel handlers are awaited before publication completes. In-process publication provides neither durable delivery nor exactly-once guarantees.

## License

Sunmeat.Flux is available under the [MIT License](LICENSE).