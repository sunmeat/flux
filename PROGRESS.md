# Development progress

## Current stage: Microsoft.Extensions.DependencyInjection integration

Completed:

- Added the separate `Sunmeat.Flux.DependencyInjection` package with only `Microsoft.Extensions.DependencyInjection.Abstractions` as its DI dependency; the core package remains DI-independent.
- Added `AddFlux()` with one singleton `IFlux` shared by `ISender`, `IPublisher`, and `IEventBus`. The dispatcher retains an `IServiceScopeFactory`, not the root `IServiceProvider`; repeated registration fails explicitly.
- Added registrations for request/query handlers, commands without results, event handlers, typed/open-generic behaviors, and provider-aware factories. Transient, scoped, and singleton lifetimes are supported; assembly scanning is opt-in and defaults discovered implementations to scoped.
- Each request dispatch creates an async DI scope shared by its behaviors and handler. Nested dispatch creates a child scope, restores the parent, and isolates ambient scope state by Flux registration owner. Each event subscriber invocation has an independent async scope, including bounded-parallel publication.
- Per-registration keyed services preserve distinct event handlers and behaviors that share an interface. `AsyncServiceScope` ensures both `IDisposable` and `IAsyncDisposable` services are disposed according to Microsoft DI ownership rules.
- Added 14 DI integration tests for scope validation, sync/async disposal, all three lifetimes, scoped factory resolution, assembly scanning, deterministic and constrained open-generic behavior order, parallel publication scopes, concurrent requests, and nested dispatch (including between Flux containers).
- Updated English/Ukrainian README and architecture documentation.

Validation:

- `dotnet build Sunmeat.Flux.sln --configuration Release`: passed; core and DI package compiled for `net8.0`, `net9.0`, `net10.0`, and `net11.0`, with 0 warnings and 0 errors.
- `dotnet test Sunmeat.Flux.sln --configuration Release`: passed; 76 tests total (62 core + 14 DI integration), 0 failures, executed on `net10.0`.
- `dotnet pack src/Sunmeat.Flux.DependencyInjection/Sunmeat.Flux.DependencyInjection.csproj --configuration Release --no-build`: passed locally and produced `.nupkg` and `.snupkg`; nothing was published.
- `git diff --check`: passed.
- Verified the core `src/Sunmeat.Flux` project contains no DI package references or DI API usage.

Not implemented yet:

- Source-generated registrations, runnable examples, production benchmarks, and CI matrix.
- Remote/durable event-bus transports (the in-process bus does not promise durable or exactly-once delivery).
- NuGet publication (requires separate explicit authorization).
