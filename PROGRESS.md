# Development progress

## Current stage: project foundation and initial architecture

Completed:

- Established the solution, core library, test project, central build/package configuration, SDK pin, MIT license, and required repository directories.
- Added the initial dependency-free messaging contracts for CQRS requests, notifications, events, handlers, pipeline behaviors, sender, publisher, mediator, and event bus.
- Documented architecture, framework status, API/license research, and project rules in English and Ukrainian.

Validation:

- Stable SDK releases were confirmed from the official .NET release index. SDK `11.0.100` is installed in the validation environment; the machine-provided SDK is `10.0.403`.
- .NET 8 and .NET 9 reached end of support on 2026-11-10; they remain declared targets as requested. Their presence in the TFM list is not a support guarantee.
- `dotnet build Sunmeat.Flux.sln --configuration Release`: passed; compiled `net8.0`, `net9.0`, `net10.0`, and `net11.0` with 0 warnings and 0 errors.
- `dotnet test Sunmeat.Flux.sln --configuration Release`: passed; 3 tests, 0 failures, on `net10.0`.
- `dotnet pack src/Sunmeat.Flux/Sunmeat.Flux.csproj --configuration Release --no-build`: passed locally. The package metadata is MIT / version `1.0.0`, has an empty dependency group for every TFM, and was not published.

Not implemented yet:

- Request dispatch and handler registration.
- Pipeline execution, notification fan-out, and event-bus implementation/transports.
- Optional DI/source-generator packages, runnable examples, production benchmarks, and CI matrix.
- NuGet publication (requires separate explicit authorization).
