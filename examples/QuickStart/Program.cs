using Sunmeat.Flux;

var flux = Flux.Create()
    .HandleSync<CreateOrder>(command => Console.WriteLine($"Created order {command.Id}"))
    .HandleSync<GetTotal, decimal>(query => query.Id == 42 ? 19.95m : 0m)
    .SubscribeSync<OrderCreated>(message => Console.WriteLine($"Published order {message.Id}"))
    .Build();

await flux.SendAsync(new CreateOrder(42));
Console.WriteLine(await flux.QueryAsync(new GetTotal(42)));
(await flux.PublishAsync(new OrderCreated(42))).ThrowIfFailed();

public sealed record CreateOrder(int Id) : ICommand;
public sealed record GetTotal(int Id) : IQuery<decimal>;
public sealed record OrderCreated(int Id) : IEvent;
