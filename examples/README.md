# Examples

## Architecture Map

The [ArchitectureMap](./ArchitectureMap/) console project registers a query, a pipeline behavior, and an event subscriber, then prints the actual registry as Mermaid, JSON, and Markdown without executing the query or event handlers.

```sh
dotnet run --project examples/ArchitectureMap/ArchitectureMap.csproj
```

## Generated Dispatch

The [GeneratedDispatch](./GeneratedDispatch/) console project references the generator and diagnostics package as analyzers and invokes the generated `AddGeneratedHandlers()` extension to register its command and query handlers.

```sh
dotnet run --project examples/GeneratedDispatch/GeneratedDispatch.csproj
```
