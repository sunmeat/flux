using System.Collections.Concurrent;
using Sunmeat.Flux;
using Sunmeat.Flux.DependencyInjection;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton(new ConcurrentDictionary<int, Order>());
builder.Services.AddScoped<OrderRepository>();
builder.Services.AddFlux(options => options
    .RegisterHandler<CreateOrder, Order, CreateOrderHandler>(ServiceLifetime.Scoped)
    .RegisterHandler<GetOrder, Order?, GetOrderHandler>(ServiceLifetime.Scoped)
    .RegisterEventHandler<OrderCreated, OrderAuditHandler>(ServiceLifetime.Scoped));

var app = builder.Build();
app.MapPost("/orders/{id:int}", async (
    int id, CreateOrderBody body, IFlux flux, CancellationToken cancellationToken) =>
{
    if (id < 1 || body.Total <= 0)
    {
        return Results.BadRequest();
    }

    Order order;
    try
    {
        order = await flux.SendAsync(new CreateOrder(id, body.Total), cancellationToken);
    }
    catch (DuplicateOrderException)
    {
        return Results.Conflict();
    }

    var publication = await flux.PublishAsync(new OrderCreated(order.Id), cancellationToken);
    publication.ThrowIfFailed();
    return Results.Created($"/orders/{id}", order);
});
app.MapGet("/orders/{id:int}", async (int id, IFlux flux, CancellationToken cancellationToken) =>
{
    var order = await flux.QueryAsync(new GetOrder(id), cancellationToken);
    return order is null ? Results.NotFound() : Results.Ok(order);
});
app.Run();

internal sealed record Order(int Id, decimal Total);
internal sealed record CreateOrderBody(decimal Total);
internal sealed record CreateOrder(int Id, decimal Total) : ICommand<Order>;
internal sealed record GetOrder(int Id) : IQuery<Order?>;
internal sealed record OrderCreated(int Id) : IEvent;
internal sealed class DuplicateOrderException : Exception;

internal sealed class OrderRepository(ConcurrentDictionary<int, Order> orders)
{
    public bool TryAdd(Order order) => orders.TryAdd(order.Id, order);

    public Order? Find(int id) => orders.GetValueOrDefault(id);
}

internal sealed class CreateOrderHandler(OrderRepository orders) : ICommandHandler<CreateOrder, Order>
{
    public ValueTask<Order> Handle(CreateOrder command, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var order = new Order(command.Id, command.Total);
        return orders.TryAdd(order) ? new(order) : ValueTask.FromException<Order>(new DuplicateOrderException());
    }
}

internal sealed class GetOrderHandler(OrderRepository orders) : IQueryHandler<GetOrder, Order?>
{
    public ValueTask<Order?> Handle(GetOrder query, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return new(orders.Find(query.Id));
    }
}

internal sealed class OrderAuditHandler(ILogger<OrderAuditHandler> log) : IEventHandler<OrderCreated>
{
    public ValueTask Handle(OrderCreated message, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        log.LogInformation("Created order {OrderId}", message.Id);
        return ValueTask.CompletedTask;
    }
}
