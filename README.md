# Sunmeat.Flux

**High-performance Mediator, CQRS and Event Bus for .NET.**<br>
**Modern messaging. Zero friction.**

Sunmeat.Flux is an MIT-licensed .NET messaging library by Oleksandr Zahoruiko and sunmeat.dev. Its core is designed to work without a required dependency-injection container, telemetry, paid features, or runtime package dependencies.

## Project status

The core mediator and CQRS runtime is implemented with typed request handlers, immutable registration snapshots, cancellation, and local event publication. Optional DI integration, remote or durable event transports, and production benchmarks are not implemented yet.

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

`PublishAsync` invokes event handlers in registration order. Events without subscribers complete successfully. Handler exceptions propagate to the publisher; publishing does not imply persistence or remote delivery.

## License

Sunmeat.Flux is available under the [MIT License](LICENSE).