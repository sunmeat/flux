using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using Microsoft.Extensions.DependencyInjection;
using Sunmeat.Flux;

BenchmarkSwitcher.FromAssembly(typeof(DispatchBenchmarks).Assembly).Run(args);

[MemoryDiagnoser]
public class DispatchBenchmarks
{
    private readonly MeasureHandler _handler = new();
    private Measure _message = null!;
    private IFlux _explicitFlux = null!;
    private IFlux _generatedFlux = null!;
    private ServiceProvider _provider = null!;
    private MediatR.ISender _mediatR = null!;
    private Mediator.IMediator _mediator = null!;

    [Params(false, true)]
    public bool Asynchronous { get; set; }

    [GlobalSetup]
    public void SetUp()
    {
        _message = new(17, Asynchronous);
        _explicitFlux = Flux.Create().Register<Measure, int>(_handler).Build();
        _generatedFlux = Flux.Create().AddGeneratedHandlers().Build();

        var services = new ServiceCollection();
        services.AddMediatR(options =>
        {
            options.Lifetime = ServiceLifetime.Singleton;
            options.RegisterServicesFromAssemblyContaining<MeasureHandler>();
        });
        services.AddMediator((Mediator.MediatorOptions options) =>
            options.ServiceLifetime = ServiceLifetime.Singleton);
        _provider = services.BuildServiceProvider();
        _mediatR = _provider.GetRequiredService<MediatR.ISender>();
        _mediator = _provider.GetRequiredService<Mediator.IMediator>();
    }

    [GlobalCleanup]
    public void CleanUp() => _provider.Dispose();

    [Benchmark(Baseline = true)]
    public ValueTask<int> DirectHandler() => _handler.Handle(_message, default);

    [Benchmark]
    public ValueTask<int> FluxExplicit() => _explicitFlux.QueryAsync(_message);

    [Benchmark]
    public ValueTask<int> FluxGenerated() => _generatedFlux.QueryAsync(_message);

    [Benchmark]
    public Task<int> MediatR() => _mediatR.Send(_message);

    [Benchmark]
    public ValueTask<int> MediatorGenerated() => _mediator.Send(_message);
}

[MemoryDiagnoser]
public class PublicationBenchmarks
{
    private readonly Changed _message = new(17);
    private IFlux _flux = null!;

    [Params(0, 1, 5, 10, 100)]
    public int Subscribers { get; set; }

    [GlobalSetup]
    public void SetUp()
    {
        var builder = Flux.Create();
        for (var index = 0; index < Subscribers; index++)
        {
            builder.Subscribe<Changed>(static (_, _) => ValueTask.CompletedTask);
        }

        _flux = builder.Build();
    }

    [Benchmark]
    public ValueTask<PublicationReport> Sequential() => _flux.PublishAsync(_message);
}

public sealed record Measure(int Value, bool Asynchronous) :
    IQuery<int>, MediatR.IRequest<int>, Mediator.IRequest<int>;

public sealed record Changed(int Value) : IEvent;

public sealed class MeasureHandler :
    IQueryHandler<Measure, int>, MediatR.IRequestHandler<Measure, int>, Mediator.IRequestHandler<Measure, int>
{
    public ValueTask<int> Handle(Measure message, CancellationToken cancellationToken) =>
        message.Asynchronous ? CompleteAsync(message.Value) : new(message.Value + 1);

    Task<int> MediatR.IRequestHandler<Measure, int>.Handle(Measure request, CancellationToken cancellationToken) =>
        Handle(request, cancellationToken).AsTask();

    private static async ValueTask<int> CompleteAsync(int value)
    {
        await Task.Yield();
        return value + 1;
    }
}
