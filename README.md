![Sunmeat.Flux logo](https://raw.githubusercontent.com/sunmeat/flux/main/docs/flux.png)

# Sunmeat.Flux

**Modern messaging. Zero friction.**

Send typed commands and queries, stream results, and publish local events through one .NET API.

[![NuGet](https://img.shields.io/nuget/v/Sunmeat.Flux?label=NuGet)](https://www.nuget.org/packages/Sunmeat.Flux/)
[![CI](https://github.com/sunmeat/flux/actions/workflows/ci.yml/badge.svg)](https://github.com/sunmeat/flux/actions/workflows/ci.yml)
[![MIT](https://img.shields.io/badge/license-MIT-blue)](https://github.com/sunmeat/flux/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8%20%7C%209%20%7C%2010%20%7C%2011-512BD4?logo=dotnet)](https://github.com/sunmeat/flux/blob/main/docs/compatibility.md)
[![Support development](https://img.shields.io/badge/Support_development-EA4AAA?logo=githubsponsors&logoColor=white)](https://sunmeat.dev/support)

[Українська](https://github.com/sunmeat/flux/blob/main/README.uk.md)

## Install

Install the single **1.0.0** package from NuGet. It includes all Flux components.

```shell
dotnet add package Sunmeat.Flux --version 1.0.0
```

Alternatively, build and install from a local feed.

```shell
dotnet pack Sunmeat.Flux.sln -c Release -o artifacts/unified
dotnet nuget add source /absolute/path/to/flux/artifacts/unified --name FluxLocal
dotnet add package Sunmeat.Flux --version 1.0.0
```

The runtime assemblies target .NET **8, 9, 10, and 11**. Use the [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0) to build the repository. [Compatibility](https://github.com/sunmeat/flux/blob/main/docs/compatibility.md) · [Packaging and local installation](https://github.com/sunmeat/flux/blob/main/docs/publishing.md)

## Quick start

```csharp
using Sunmeat.Flux;

var flux = Flux.Create()
    .HandleSync<CreateOrder>(command => Console.WriteLine($"Created order {command.Id}"))
    .HandleSync<GetTotal, decimal>(query => query.Id == 42 ? 19.95m : 0m)
    .SubscribeSync<OrderCreated>(message => Console.WriteLine($"Published order {message.Id}"))
    .Build();

await flux.SendAsync(new CreateOrder(42));
Console.WriteLine(await flux.QueryAsync(new GetTotal(42)));
(await flux.PublishAsync(new OrderCreated(42))).ThrowIfFailed();

public sealed record CreateOrder(int Id) : ICommand;
public sealed record GetTotal(int Id) : IQuery<decimal>;
public sealed record OrderCreated(int Id) : IEvent;
```

[Runnable example](https://github.com/sunmeat/flux/tree/main/examples/QuickStart)

## Handlers, pipelines, and streaming

Register a delegate, a handler instance, a type, or a factory. Each request has one handler. Global pipeline behaviors wrap the typed behaviors in registration order. Behaviors can validate, short-circuit, or pass a cancellation token to the next stage. Nested calls inherit correlation and cancellation. Timeouts are cooperative. Retries require an explicit predicate and can rerun side effects.

A stream begins when enumerated. Each enumeration creates a new dispatch. Disposing the enumerator, including with `break`, releases the stream's resources. [Dispatch, pipeline, and ownership](https://github.com/sunmeat/flux/blob/main/docs/architecture.md)

## Event publication

Events use exact-type routing. The default is sequential fail-fast. Continue-on-error and bounded parallel delivery are opt-in. The publication report preserves the outcome of each subscriber, including failures and skipped handlers. Call `ThrowIfFailed()` when a failure must propagate. Dynamic subscriptions return a disposable token and each publication takes a snapshot. Restarting the process loses in-process subscriptions and pending work. [Event publication](https://github.com/sunmeat/flux/blob/main/docs/architecture.md)

## .NET integration and tools

| Included component | Provides |
| --- | --- |
| `Sunmeat.Flux` | Typed dispatch, pipelines, streaming, and local events |
| `Sunmeat.Flux.DependencyInjection` | Microsoft DI registrations and invocation scopes |
| `Sunmeat.Flux.Generators` | Incremental, typed handler registration via `AddGeneratedHandlers()` |
| `Sunmeat.Flux.Analyzers` | Roslyn diagnostics FLUX001–FLUX010 and two code fixes |
| `Sunmeat.Flux.Diagnostics` | Mermaid, JSON, and Markdown registry export |
| `Sunmeat.Flux.Testing` | Bounded dispatch recording, stubs, and assertions without a mocking framework |

The DI adapter owns one scope per scalar dispatch, stream enumeration, or subscriber invocation. Set `<FluxGenerateHandlers>true</FluxGenerateHandlers>` in your project’s `PropertyGroup` to enable source-generated registration. The generator uses the typed builder and core dispatcher. The analyzer covers relationships it can prove locally. [Orders API](https://github.com/sunmeat/flux/tree/main/examples/OrdersApi) · [Generated dispatch](https://github.com/sunmeat/flux/tree/main/examples/GeneratedDispatch) · [Testing](https://github.com/sunmeat/flux/blob/main/docs/testing.md)

## Architecture Map and observability

`flux.Describe()` exports actual registrations and shows inferred global behavior edges. It reads the registry without running handlers. The core exposes opt-in `ActivitySource` and `Meter` instruments named `Sunmeat.Flux`. Telemetry stays local until the application attaches its own exporter. [Runnable Architecture Map](https://github.com/sunmeat/flux/tree/main/examples/ArchitectureMap) · [Architecture](https://github.com/sunmeat/flux/blob/main/docs/architecture.md)

## Performance and limits

BenchmarkDotNet covers scalar dispatch against direct invocation, MediatR, and source-generated Mediator. Event fan-out is measured separately. Use the documented workload and environment for comparisons. Durable delivery, brokers, and the transactional outbox are roadmap work. [Benchmarks](https://github.com/sunmeat/flux/blob/main/benchmarks/README.md) · [Compatibility](https://github.com/sunmeat/flux/blob/main/docs/compatibility.md) · [Roadmap](https://github.com/sunmeat/flux/blob/main/ROADMAP.md)

## Architecture and contributions

**Minimum code. Maximum clarity.** The core uses an immutable registry and works independently of external libraries and services. [Architecture](https://github.com/sunmeat/flux/blob/main/docs/architecture.md) · [Contributing](https://github.com/sunmeat/flux/blob/main/CONTRIBUTING.md) · [MIT license](https://github.com/sunmeat/flux/blob/main/LICENSE)

---

## Sunmeat ecosystem

Independent .NET libraries with a shared philosophy: simple APIs, modularity and open source.

| Library | Purpose | NuGet / Status |
| --- | --- | --- |
| [Sunmeat.Prism](https://github.com/sunmeat/prism) | Serialization and format conversion | [NuGet](https://www.nuget.org/packages/Sunmeat.Prism) |
| [Sunmeat.Pulse](https://github.com/sunmeat/pulse) | Structured logging | [NuGet](https://www.nuget.org/packages/Sunmeat.Pulse) |
| [Sunmeat.Nexus](https://github.com/sunmeat/nexus) | HTTP requests and API communication | [NuGet](https://www.nuget.org/packages/Sunmeat.Nexus) |
| [Sunmeat.Lens](https://github.com/sunmeat/lens) | Code analysis and architecture visualization | [NuGet](https://www.nuget.org/packages/Sunmeat.Lens) · [Roslyn](https://www.nuget.org/packages/Sunmeat.Lens.Roslyn) · [Raster](https://www.nuget.org/packages/Sunmeat.Lens.Raster) |
| [Sunmeat.Guard](https://github.com/sunmeat/guard) | Validation and argument checks | [NuGet](https://www.nuget.org/packages/Sunmeat.Guard) |
| [Sunmeat.Diff](https://github.com/sunmeat/diff) | Data comparison and patches | [NuGet](https://www.nuget.org/packages/Sunmeat.Diff) |
| [Sunmeat.Morph](https://github.com/sunmeat/morph) | Object mapping and transformation | [NuGet](https://www.nuget.org/packages/Sunmeat.Morph) |
| [Sunmeat.Forge](https://github.com/sunmeat/forge) | Synthetic data and test fixtures | [NuGet](https://www.nuget.org/packages/Sunmeat.Forge) |
| [Sunmeat.Signal](https://github.com/sunmeat/signal) | Multichannel notifications | [NuGet](https://www.nuget.org/packages/Sunmeat.Signal) · [Extensions.DependencyInjection](https://www.nuget.org/packages/Sunmeat.Signal.Extensions.DependencyInjection) |
| [Sunmeat.Vault](https://github.com/sunmeat/vault) | Cryptography and secret storage | [NuGet](https://www.nuget.org/packages/Sunmeat.Vault) |
| [Sunmeat.Portal](https://github.com/sunmeat/portal) | File systems, storage and backups | [NuGet](https://www.nuget.org/packages/Sunmeat.Portal/) |
| [Sunmeat.Scribe](https://github.com/sunmeat/scribe) | Document generation and processing | [NuGet 1.0.0](https://www.nuget.org/packages/Sunmeat.Scribe/1.0.0) |
| [Sunmeat.Flux](https://github.com/sunmeat/flux) **(this project)** | In-process Mediator, CQRS and Event Bus | [NuGet 1.0.0](https://www.nuget.org/packages/Sunmeat.Flux/) |
| [Sunmeat.Synapse](https://github.com/sunmeat/synapse) | Unified API for cloud and local AI models, routing and cost control | [NuGet 1.0.0](https://www.nuget.org/packages/Sunmeat.Synapse/) |

[All published packages](https://www.nuget.org/profiles/sunmeat) · [Ecosystem website](https://sunmeat.dev/dotnet)

---

## ❤️ Support the project

Sunmeat.Flux is free, open-source software created and maintained by an independent developer.

If Flux saves you time, simplifies application messaging, or becomes a valuable part of your projects, consider supporting its continued development.

Your support helps fund the following work.

- Faster dispatch, source generators, and compile-time diagnostics.
- New messaging and .NET integrations.
- Performance, security, and automated testing.
- Architecture maps, documentation, examples, and educational materials.
- Long-term maintenance, platform compatibility, and testing infrastructure.
- Development tools and AI-assisted development subscriptions, including ChatGPT.
- New open-source .NET libraries and developer tools.

Every contribution, regardless of its size, makes a difference.

[![Support development](https://img.shields.io/badge/Support_development-EA4AAA?style=for-the-badge&logo=githubsponsors&logoColor=white)](https://sunmeat.dev/support)
[![Patreon](https://img.shields.io/badge/Patreon-000000?style=for-the-badge&logo=patreon&logoColor=white)](https://www.patreon.com/sunmeat)
[![Monobank](https://img.shields.io/badge/Monobank-181717?style=for-the-badge&logoColor=white)](https://send.monobank.ua/2YRyvEGWAn)
[![Star on GitHub](https://img.shields.io/badge/Star_on_GitHub-181717?style=for-the-badge&logo=github&logoColor=white)](https://github.com/sunmeat/flux)
[![Developer website](https://img.shields.io/badge/sunmeat.dev-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)](https://sunmeat.dev/)

Financial support is optional. Flux remains free and open source. You can also support the project by starring the repository, reporting issues, contributing code, or sharing Flux with other developers.


---

**Built with curiosity. Shared with the community.**

Copyright © 2026 Oleksandr Zahoruiko · [sunmeat.dev](https://sunmeat.dev/)
