# Flux benchmarks

Use the .NET 11 SDK and .NET 10 runtime. Run in Release mode on an idle machine and report the hardware, .NET runtime, job settings and allocation results alongside any comparison.

```shell
dotnet run -c Release --project benchmarks/Sunmeat.Flux.Benchmarks -- --job Short --filter '*DispatchBenchmarks*' --artifacts artifacts/benchmarks
dotnet run -c Release --project benchmarks/Sunmeat.Flux.Benchmarks -- --job Short --filter '*PublicationBenchmarks*' --artifacts artifacts/benchmarks
```

Scalar dispatch compares direct invocation, explicit Flux, generated Flux registration, MediatR 12.4.1 and Mediator 3.0.2. The same request and handler provide one arithmetic operation in the synchronous case and a real `Task.Yield` in the asynchronous case. Registry and container construction are outside the measured methods. The MediatR contract uses `Task<T>`, while the other paths consume `ValueTask<T>`.

Fan-out measures Flux sequential publication for 0, 1, 5, 10 and 100 no-op subscribers. These measurements cover local dispatch, not distributed delivery. Startup, sustained concurrent load, stream throughput and tail latencies are outside this suite.

## Recorded scalar run

The Short job ran all ten scalar combinations on a three-vCPU Debian 13 x64 cloud instance with .NET 10.0.11, BenchmarkDotNet 0.15.8, concurrent workstation GC, one launch, three warmups and three measured iterations. Other development workloads shared the machine. The large reported error bars make this a reproducibility and allocation snapshot.

| Method | Synchronous mean | Allocated | Asynchronous mean | Allocated |
| --- | ---: | ---: | ---: | ---: |
| Direct handler | 6.885 ns | 0 B | 94.998 µs | 104 B |
| Flux explicit | 1,118.632 ns | 320 B | 2,461.326 µs | 732 B |
| Flux generated registration | 2,117.080 ns | 344 B | 38.044 µs | 752 B |
| MediatR | 1,603.093 ns | 200 B | 3.880 µs | 232 B |
| Mediator generated | 114.241 ns | 0 B | 4.027 µs | 104 B |

The methods share the same handler work. The Flux paths also establish dispatch scope and correlation, and generated registration still uses the runtime's typed invoker. The asynchronous timings are especially sensitive to scheduling. Run on an idle machine for a performance decision.
