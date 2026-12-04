# Packaging and local installation

Build with the SDK from [global.json](../global.json). The package version stays at 1.0.0 until the maintainer authorizes a change.

```shell
dotnet pack Sunmeat.Flux.sln -c Release -o artifacts/unified
bash scripts/check-package.sh artifacts/unified
```

The output is `Sunmeat.Flux.1.0.0.nupkg`. It contains the runtime assemblies, analyzer, code fixes, opt-in generator, and embedded portable symbols. The verifier installs it in clean consumers using an isolated cache and source mapping.

To install in an app, replace the example absolute path with your local feed directory.

```shell
dotnet nuget add source /absolute/path/to/flux/artifacts/unified --name FluxLocal
dotnet add package Sunmeat.Flux --version 1.0.0
```

Keep NuGet.org configured to restore Microsoft DI. Add `<FluxGenerateHandlers>true</FluxGenerateHandlers>` to your project’s `PropertyGroup` when using `AddGeneratedHandlers()`.

Publishing requires explicit maintainer approval and credentials for the package ID. After approval, push the reviewed `.nupkg` through the authorized NuGet publishing mechanism. Preserve the checked artifacts and verify the target feed and versions before uploading. CI packs and checks packages locally.
