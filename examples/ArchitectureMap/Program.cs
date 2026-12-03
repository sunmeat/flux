using Sunmeat.Flux;
using Sunmeat.Flux.Diagnostics;

var flux = Flux.Create()
    .Use<FindOrder, string>(new RequestAuditBehavior())
    .HandleSync<FindOrder, string>(request => $"order:{request.OrderId}")
    .HandleEventSync<OrderPlaced>(@event => Console.WriteLine($"Observed order {@event.OrderId}."))
    .Build();

var architecture = flux.Describe();

Console.WriteLine("=== Mermaid ===");
Console.WriteLine(architecture.ToMermaid());
Console.WriteLine("=== JSON ===");
Console.WriteLine(architecture.ToJson());
Console.WriteLine("=== Markdown ===");
Console.WriteLine(architecture.ToMarkdown());

public sealed record FindOrder(string OrderId) : IQuery<string>;

public sealed record OrderPlaced(string OrderId) : IEvent;

public sealed class RequestAuditBehavior : IFluxBehavior<FindOrder, string>
{
    public ValueTask<string> Handle(
        FindOrder message,
        FluxContext context,
        FluxNext<string> next,
        CancellationToken cancellationToken) =>
        next(cancellationToken);
}
