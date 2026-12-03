# Architecture

## Scope of this foundation

The first increment establishes the package boundary and public contracts only. It does not provide an operational dispatcher, handler discovery, DI integration, an in-memory event broker, durable delivery, or transports. No package should be described as production-ready until its behavior and supported targets have been implemented and tested.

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
- **Dispatch runtime:** a separate implementation boundary, kept replaceable and testable without `IServiceProvider`. Runtime reflection must not be the default hot-path strategy; generated or explicitly registered dispatch tables can be evaluated against typed dispatch.
- **Integration packages:** optional adapters own external framework dependencies. They must not make those dependencies flow transitively into the core package.
- **Event bus:** events are a distinct publish-only contract, not a request/reply operation. An in-process implementation and any durable or remote transport are separate capabilities; publishing locally must never imply persistence or delivery guarantees.

## Message model and flow

- `ICommand` / `ICommand<TResponse>` represent state-changing requests; the non-generic command uses `Unit`.
- `IQuery<TResponse>` represents a read request.
- `IRequest<TResponse>` is the common single-handler request abstraction.
- `INotification` is a local fan-out message. `IEvent` is an event-specific notification contract; `IEventBus` publishes events separately from mediator requests.
- `IRequestHandler<TRequest, TResponse>`, notification/event handlers, and pipeline behaviors are contracts only at this stage.
- `ISender`, `IPublisher`, and `IMediator` express local mediator operations. No `IServiceCollection` or `IServiceProvider` is required by these contracts.

The intended request path is:

```text
caller -> sender -> ordered pipeline behaviors -> one request handler -> response
```

The intended event path is:

```text
producer -> event bus -> zero or more event handlers / optional transport adapter
```

Handler selection, notification execution order, parallelism, exception aggregation, and cancellation behavior must be explicit in the runtime design and tests. The contracts alone do not promise any of those policies.

## Performance and reliability constraints

- `ValueTask` is used at the async boundary so implementations can avoid allocating a `Task` for synchronous completion. Implementations must still obey the `ValueTask` single-consumption rules.
- Typed APIs are preferred over object-based dispatch. Avoid reflection and allocations on the steady-state request path unless benchmarks justify them.
- Cancellation tokens flow from entry points through pipeline behaviors to handlers and transports.
- Errors must remain observable; do not silently drop handler failures or substitute successful default values.
- Benchmark claims require reproducible benchmarks against comparable workloads. No throughput or allocation claim is made by this foundation.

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

1. Implement an explicit handler registry and request dispatch.
2. Add the ordered pipeline execution and defined failure/cancellation semantics.
3. Implement local event/notification fan-out and document delivery guarantees.
4. Add optional DI integration and source-generated registration without changing the dependency-free core.
5. Add examples, benchmark baselines, and verified CI coverage for all target frameworks.
