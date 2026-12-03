# Architecture

## Scope of this foundation

The core package includes a local typed dispatcher and event publisher. It does not include handler discovery, DI integration, durable delivery, or remote transports. Runtime behavior and target frameworks should be described only to the extent they have been implemented and tested.

## Architectural boundaries

```text
Application
    ├── message and handler contracts ──> Sunmeat.Flux
    ├── optional registration adapter ──> Sunmeat.Flux.DependencyInjection (future)
    └── optional source-generation tools ─> Sunmeat.Flux.Generators (future)

Runtime dispatcher ──> Sunmeat.Flux contracts
Event-bus adapters ───> event contracts / runtime abstractions
```

- **Core contracts:** messages, handlers, mediator-facing interfaces, and pipeline contracts. The core library must not depend on a DI container, transport, logging provider, or telemetry SDK.
- **Dispatch runtime:** the `FluxBuilder` collects explicitly registered typed handlers and `Build` creates an immutable `FrozenDictionary` snapshot. The runtime resolves the concrete message type and dispatches through typed invoker interfaces. `IServiceProvider`, `dynamic`, `DynamicInvoke`, and `MethodInfo.Invoke` are not used.
- **Integration packages:** optional adapters own external framework dependencies. They must not make those dependencies flow transitively into the core package.
- **Event bus:** events are a distinct publish-only contract, not a request/reply operation. The local publisher runs matching handlers in registration order and propagates handler exceptions. Durable delivery or a remote transport is a separate capability; local publishing does not imply persistence or delivery guarantees.

## Message model and flow

- `ICommand` / `ICommand<TResponse>` represent state-changing requests; the non-generic command uses `Unit`.
- `IQuery<TResponse>` represents a read request.
- `IRequest<TResponse>` is the common single-handler request abstraction.
- `INotification` is a local fan-out message. `IEvent` is an event-specific notification contract; `IEventBus` publishes events separately from mediator requests.
- `IRequestHandler<TRequest, TResponse>`, command/query handlers, and event handlers are statically typed contracts.
- `IFlux`, `ISender`, and `IPublisher` expose local mediator operations. No `IServiceCollection` or `IServiceProvider` is required.
- `Handle` / `HandleSync` register delegates. `Register` supports typed handler classes, existing instances, and per-dispatch factories. Handler types require a public parameterless constructor; factories are the extension point for externally constructed handlers.
- A built `IFlux` is an immutable registry snapshot. Registrations added to the builder later do not affect earlier instances.
- `IPipelineBehavior` is currently a contract only; pipeline execution and behavior registration are future work.

The implemented request path is:

```text
caller -> sender -> one registered request handler -> response
```

The intended event path is:

```text
producer -> event bus -> zero or more event handlers / optional transport adapter
```

Requests require exactly one handler; duplicate registrations fail during builder configuration and missing handlers fail on dispatch with structured exceptions. Events support zero or more handlers, run sequentially in registration order, and propagate the first handler exception. Cancellation is checked before invoking handlers and passed through. There is no exception aggregation or silent failure policy.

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

1. Add ordered pipeline execution and typed behavior registration.
2. Add optional DI/source-generated registration without changing the dependency-free core.
3. Add examples, benchmark baselines, and verified CI coverage for all target frameworks.
