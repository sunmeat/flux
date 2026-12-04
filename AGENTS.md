# Project contribution rules

- Keep the core `Sunmeat.Flux` runtime assembly independent of DI containers, transports, logging providers, telemetry, and paid services.
- Make changes small and focused. Preserve the separation between typed request/response dispatch and event publication.
- Use nullable reference types, deterministic builds, central package version management, and the target frameworks declared in `Directory.Build.props`.
- Keep all source code, code comments, exception messages, and Git commit messages in English. Maintain user documentation in English and Ukrainian.
- Prefer typed APIs and `ValueTask` where synchronous completion is common. Do not claim performance without reproducible benchmarks.
- Do not silently discard handler failures or imply persistence/reliable delivery without an implementation and tests.
- Add focused tests for behavior introduced or fixed. Run `dotnet build Sunmeat.Flux.sln` and `dotnet test Sunmeat.Flux.sln` before committing.
- Update `PROGRESS.md` with completed work, validation results, and remaining work before committing each development stage.
- Do not publish packages to NuGet without explicit authorization.
- Retain the MIT license and do not add mandatory paid functionality or telemetry.
