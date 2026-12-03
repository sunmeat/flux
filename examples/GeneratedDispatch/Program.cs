using Sunmeat.Flux;

var flux = Flux.Create().AddGeneratedHandlers().Build();
var result = await flux.QueryAsync(new GetGreeting("Flux"));
Console.WriteLine(result);
await flux.SendAsync(new RecordGreeting(result));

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
