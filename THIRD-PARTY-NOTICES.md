# Third-party notices

Sunmeat.Flux code is distributed under the repository's MIT license. The core assembly has no external runtime dependencies. The unified package references Microsoft.Extensions.DependencyInjection (MIT) to support its DI adapter. Each dependency is distributed under its own license.

| Dependency | Use | License or upstream notice |
| --- | --- | --- |
| .NET and Microsoft.Extensions.DependencyInjection | Runtime and optional DI | [MIT](https://github.com/dotnet/runtime/blob/main/LICENSE.TXT) |
| Source Link | Build tooling | [MIT](https://github.com/dotnet/sourcelink/blob/main/LICENSE) |
| Roslyn and System.Composition | Generator, analyzer, and IDE tooling | [Roslyn MIT](https://github.com/dotnet/roslyn/blob/main/License.txt) · [System.Composition MIT](https://github.com/dotnet/runtime/blob/main/LICENSE.TXT) |
| VSTest, xUnit and Coverlet | Tests and coverage | [VSTest MIT](https://github.com/microsoft/vstest/blob/main/LICENSE) · [xUnit](https://github.com/xunit/xunit/blob/main/LICENSE) · [Coverlet MIT](https://github.com/coverlet-coverage/coverlet/blob/master/LICENSE) |
| BenchmarkDotNet | Benchmarking | [MIT](https://github.com/dotnet/BenchmarkDotNet/blob/master/LICENSE.md) |
| MediatR 12.4.1 and Mediator 3.0.2 | Benchmark baselines | [MediatR Apache-2.0](https://licenses.nuget.org/Apache-2.0) · [Mediator MIT](https://github.com/martinothamar/Mediator/blob/main/LICENSE) |

The project references are pinned in [Directory.Packages.props](Directory.Packages.props). NuGet packages retain their upstream license metadata. Benchmark and test dependencies are excluded from the Flux library packages.
