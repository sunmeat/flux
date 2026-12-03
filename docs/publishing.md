# Packaging and local installation

Build with the SDK from [global.json](../global.json). The package version stays at 1.0.0 until the maintainer authorizes a change.

```shell
dotnet pack Sunmeat.Flux.sln -c Release -o artifacts
bash scripts/check-package.sh artifacts
```

The check inspects metadata, README files, icons, framework assemblies, and portable symbol packages. It installs the packages in clean consumers with a temporary cache and source mapping. Consumer projects reference only the packed packages. Roslyn packages provide analyzer assets and do not provide runtime libraries.

To install in an app, replace the example absolute path with your local feed directory.

```shell
dotnet add package Sunmeat.Flux --version 1.0.0 --source /absolute/path/to/flux/artifacts
```

Optional packages can be referenced at the same version. If optional dependencies need restore, configure a separate NuGet.org source for those dependencies.

Publishing requires explicit maintainer approval and credentials for the target package IDs. After approval, push the reviewed `.nupkg` and corresponding symbol package through the authorized NuGet publishing mechanism. Preserve the checked artifacts and verify the target feed and versions before uploading. CI packs and checks packages locally.
