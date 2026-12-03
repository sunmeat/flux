# Sunmeat.Flux

**High-performance Mediator, CQRS and Event Bus for .NET.**<br>
**Modern messaging. Zero friction.**

Sunmeat.Flux is an MIT-licensed .NET messaging library by Oleksandr Zahoruiko and sunmeat.dev. Its core is designed to work without a required dependency-injection container, telemetry, paid features, or runtime package dependencies.

## Project status

This repository currently contains the project foundation, public message contracts, and the initial architecture. Request dispatch, handler registration, notification execution, event-bus transports, and production benchmarks are not implemented yet.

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

## License

Sunmeat.Flux is available under the [MIT License](LICENSE).