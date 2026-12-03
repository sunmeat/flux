using Sunmeat.Flux;

var flux = Flux.Create()
    .AddGeneratedHandlers()
    .Use<GetGreeting, string, GreetingBehavior>()
    .Build();
var result = await flux.QueryAsync(new GetGreeting("Flux"));
if (result != "Hello, Flux. [pipeline]")
{
    throw new InvalidOperationException("Generated query or its typed pipeline returned an unexpected result.");
}

await flux.SendAsync(new RecordGreeting(result));
var report = await flux.PublishAsync(new GreetingRecorded(result));
report.ThrowIfFailed();
if (report.Results.Count != 1)
{
    throw new InvalidOperationException("Expected one generated subscriber.");
}

using var cancellation = new CancellationTokenSource();
cancellation.Cancel();
try
{
    await flux.QueryAsync(new GetGreeting("Canceled"), cancellation.Token);
    throw new InvalidOperationException("Expected cancellation before the handler was invoked.");
}
catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
{
}

var explicitFlux = Flux.Create()
    .HandleSync<GetGreeting, string>(query => query.Name)
    .Build();
if (await explicitFlux.QueryAsync(new GetGreeting("Explicit")) != "Explicit")
{
    throw new InvalidOperationException("Explicit typed dispatch returned an unexpected result.");
}

try
{
    await QueryMissingAsync(explicitFlux);
    throw new InvalidOperationException("Expected a missing-handler exception.");
}
catch (MissingHandlerException)
{
}

Console.WriteLine("Flux dispatch smoke checks passed.");

static ValueTask<string> QueryMissingAsync(ISender sender) => sender.QueryAsync(new MissingGreeting());

public sealed record GetGreeting(string Name) : IQuery<string>;

public sealed record RecordGreeting(string Greeting) : ICommand;

public sealed class GetGreetingHandler : IQueryHandler<GetGreeting, string>
{
    public ValueTask<string> Handle(GetGreeting query, CancellationToken cancellationToken) =>
        new($"Hello, {query.Name}.");
}

public sealed class RecordGreetingHandler : ICommandHandler<RecordGreeting>
{
    public ValueTask Handle(RecordGreeting command, CancellationToken cancellationToken)
    {
        Console.WriteLine($"Recorded: {command.Greeting}");
        return ValueTask.CompletedTask;
    }
}

public sealed record GreetingRecorded(string Greeting) : IEvent;
public sealed record MissingGreeting : IQuery<string>;

public sealed class GreetingRecordedHandler : IEventHandler<GreetingRecorded>
{
    public ValueTask Handle(GreetingRecorded message, CancellationToken cancellationToken)
    {
        Console.WriteLine($"Published: {message.Greeting}");
        return ValueTask.CompletedTask;
    }
}

public sealed class GreetingBehavior : IFluxBehavior<GetGreeting, string>
{
    public async ValueTask<string> Handle(
        GetGreeting query, FluxContext context, FluxNext<string> next, CancellationToken cancellationToken) =>
        await next(cancellationToken) + " [pipeline]";
}
