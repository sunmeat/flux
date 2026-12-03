using System.Threading;
using System.Threading.Tasks;
using System.Runtime.CompilerServices;
using Xunit;

namespace Sunmeat.Flux.Tests;

public sealed class FluxTests
{
    [Fact]
    public async Task StreamAsync_IsLazyAndInvokesHandlerAgainForEachEnumeration()
    {
        var invocations = 0;
        var flux = Flux.Create()
            .HandleStream<NumberStreamRequest, int>((_, _) =>
            {
                invocations++;
                return Generate();
            })
            .Build();

        var stream = flux.StreamAsync(new NumberStreamRequest());
        Assert.Equal(0, invocations);

        var firstPass = new List<int>();
        await foreach (var item in stream)
        {
            firstPass.Add(item);
            break;
        }

        var secondPass = new List<int>();
        await foreach (var item in stream)
        {
            secondPass.Add(item);
        }

        Assert.Equal(new[] { 1 }, firstPass);
        Assert.Equal(new[] { 1, 2 }, secondPass);
        Assert.Equal(2, invocations);
    }

    [Fact]
    public async Task StreamAsync_DisposesEnumeratorWhenEnumerationBreaks()
    {
        var disposed = false;
        var flux = Flux.Create()
            .HandleStream<NumberStreamRequest, int>((_, _) => GenerateUntilCanceled(
                () => disposed = true))
            .Build();

        await foreach (var _ in flux.StreamAsync(new NumberStreamRequest()))
        {
            break;
        }

        Assert.True(disposed);
    }

    [Fact]
    public async Task StreamAsync_PropagatesEnumerationCancellationAndDisposesEnumerator()
    {
        using var cancellation = new CancellationTokenSource();
        var disposed = false;
        var flux = Flux.Create()
            .HandleStream<NumberStreamRequest, int>((_, _) => GenerateUntilCanceled(
                () => disposed = true))
            .Build();
        await using var enumerator = flux.StreamAsync(new NumberStreamRequest())
            .GetAsyncEnumerator(cancellation.Token);

        Assert.True(await enumerator.MoveNextAsync());
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await enumerator.MoveNextAsync());

        Assert.True(disposed);
    }

    [Fact]
    public async Task StreamAsync_PropagatesExceptionsRaisedDuringEnumeration()
    {
        var flux = Flux.Create()
            .HandleStream<NumberStreamRequest, int>((_, _) => GenerateThenFail())
            .Build();
        var items = new List<int>();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await foreach (var item in flux.StreamAsync(new NumberStreamRequest()))
            {
                items.Add(item);
            }
        });

        Assert.Equal("stream failed", exception.Message);
        Assert.Equal(new[] { 1 }, items);
    }

    [Fact]
    public async Task RegisterStream_SupportsHandlerTypesInstancesAndFactoriesPerEnumeration()
    {
        ClassStreamHandler.Calls = 0;
        var typeRegisteredFlux = Flux.Create()
            .RegisterStream<ClassStreamRequest, int, ClassStreamHandler>()
            .Build();
        await foreach (var _ in typeRegisteredFlux.StreamAsync(new ClassStreamRequest()))
        {
        }

        Assert.Equal(1, ClassStreamHandler.Calls);

        var instanceCalls = 0;
        var instanceRegisteredFlux = Flux.Create()
            .RegisterStream<InstanceStreamRequest, int>(new InstanceStreamHandler(() => instanceCalls++))
            .Build();
        await Consume(instanceRegisteredFlux.StreamAsync(new InstanceStreamRequest()));
        await Consume(instanceRegisteredFlux.StreamAsync(new InstanceStreamRequest()));
        Assert.Equal(2, instanceCalls);

        var factoryCalls = 0;
        var factoryRegisteredFlux = Flux.Create()
            .RegisterStream<FactoryStreamRequest, int>(() =>
            {
                factoryCalls++;
                return new FactoryStreamHandler();
            })
            .Build();
        await Consume(factoryRegisteredFlux.StreamAsync(new FactoryStreamRequest()));
        await Consume(factoryRegisteredFlux.StreamAsync(new FactoryStreamRequest()));
        Assert.Equal(2, factoryCalls);
    }

    [Fact]
    public async Task StreamAsync_ThrowsStructuredExceptionWhenHandlerIsMissing()
    {
        var flux = Flux.Create().Build();

        var exception = await Assert.ThrowsAsync<MissingHandlerException>(async () =>
        {
            await foreach (var _ in flux.StreamAsync(new NumberStreamRequest()))
            {
            }
        });

        Assert.Equal(typeof(NumberStreamRequest), exception.MessageType);
        Assert.Equal(typeof(int), exception.ResponseType);
        Assert.Equal(HandlerKind.Stream, exception.HandlerKind);
    }

    [Fact]
    public void Builder_ThrowsStructuredExceptionForDuplicateStreamHandler()
    {
        var builder = Flux.Create()
            .HandleStream<NumberStreamRequest, int>((_, _) => Generate());

        var exception = Assert.Throws<DuplicateHandlerException>(
            () => builder.HandleStream<NumberStreamRequest, int>((_, _) => Generate()));

        Assert.Equal(typeof(NumberStreamRequest), exception.MessageType);
        Assert.Equal(HandlerKind.Stream, exception.HandlerKind);
    }

    [Fact]
    public async Task SendAsync_HandlesRecordCommandWithResult()
    {
        var flux = Flux.Create()
            .HandleSync<AddCommand, int>(command => command.Value + 1)
            .Build();

        var result = await flux.SendAsync<int>(new AddCommand(41));

        Assert.Equal(42, result);
    }

    [Fact]
    public async Task QueryAsync_HandlesClassQuery()
    {
        var flux = Flux.Create()
            .HandleSync<LookupQuery, string>(query => query.Key)
            .Build();

        var result = await flux.QueryAsync<string>(new LookupQuery("answer"));

        Assert.Equal("answer", result);
    }

    [Fact]
    public async Task SendAsync_HandlesStructCommand()
    {
        var flux = Flux.Create()
            .HandleSync<StructCommand, int>(command => command.Value * 2)
            .Build();

        Assert.Equal(12, await flux.SendAsync<int>(new StructCommand(6)));
    }

    [Fact]
    public async Task QueryAsync_HandlesStructQuery()
    {
        var flux = Flux.Create()
            .HandleSync<StructQuery, int>(query => query.Value)
            .Build();

        Assert.Equal(9, await flux.QueryAsync<int>(new StructQuery(9)));
    }

    [Fact]
    public async Task SendAsync_HandlesGeneralRequest()
    {
        var flux = Flux.Create()
            .HandleSync<GenericRequest, int>(request => request.Value)
            .Build();

        IRequest<int> request = new GenericRequest(21);

        Assert.Equal(21, await flux.SendAsync(request));
    }

    [Fact]
    public async Task SendAsync_HandlesCommandWithoutResult()
    {
        var handled = false;
        var flux = Flux.Create()
            .HandleSync<NoResultCommand>(_ => handled = true)
            .Build();

        await flux.SendAsync(new NoResultCommand());

        Assert.True(handled);
    }

    [Fact]
    public async Task SendAsync_PreservesNullableResult()
    {
        var flux = Flux.Create()
            .HandleSync<NullableQuery, string?>(_ => null)
            .Build();

        var result = await flux.QueryAsync<string?>(new NullableQuery());

        Assert.Null(result);
    }

    [Fact]
    public async Task Handle_UsesValueTaskHandlerAndPassesCancellationToken()
    {
        using var source = new CancellationTokenSource();
        var received = CancellationToken.None;
        var flux = Flux.Create()
            .Handle<AddCommand, int>((command, cancellationToken) =>
            {
                received = cancellationToken;
                return ValueTask.FromResult(command.Value);
            })
            .Build();

        var result = await flux.SendAsync<int>(new AddCommand(5), source.Token);

        Assert.Equal(5, result);
        Assert.Equal(source.Token, received);
    }

    [Fact]
    public async Task QueryAsync_ReturnsSynchronousValueTaskCompletion()
    {
        var flux = Flux.Create()
            .HandleSync<LookupQuery, string>(query => query.Key)
            .Build();

        var result = flux.QueryAsync<string>(new LookupQuery("ready"));

        Assert.True(result.IsCompletedSuccessfully);
        Assert.Equal("ready", await result);
    }

    [Fact]
    public async Task QueryAsync_AwaitsAsynchronousHandler()
    {
        var completion = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var flux = Flux.Create()
            .Handle<LookupQuery, string>((_, _) => new ValueTask<string>(completion.Task))
            .Build();

        var operation = flux.QueryAsync<string>(new LookupQuery("pending"));
        Assert.False(operation.IsCompleted);

        completion.SetResult("completed");
        Assert.Equal("completed", await operation);
    }

    [Fact]
    public async Task SendAsync_ThrowsStructuredExceptionWhenHandlerIsMissing()
    {
        var flux = Flux.Create().Build();

        var exception = await Assert.ThrowsAsync<MissingHandlerException>(
            async () => await flux.SendAsync<int>(new AddCommand(1)));

        Assert.Equal(typeof(AddCommand), exception.MessageType);
        Assert.Equal(typeof(int), exception.ResponseType);
        Assert.Equal(HandlerKind.Command, exception.HandlerKind);
    }

    [Fact]
    public void Builder_ThrowsStructuredExceptionForDuplicateRequestHandler()
    {
        var builder = Flux.Create()
            .HandleSync<AddCommand, int>(command => command.Value);

        var exception = Assert.Throws<DuplicateHandlerException>(
            () => builder.HandleSync<AddCommand, int>(command => command.Value + 1));

        Assert.Equal(typeof(AddCommand), exception.MessageType);
        Assert.Equal(HandlerKind.Command, exception.HandlerKind);
    }

    [Fact]
    public async Task SendAsync_ThrowsWhenCancellationWasRequested()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        var wasCalled = false;
        var flux = Flux.Create()
            .HandleSync<AddCommand, int>(command =>
            {
                wasCalled = true;
                return command.Value;
            })
            .Build();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await flux.SendAsync<int>(new AddCommand(1), source.Token));

        Assert.False(wasCalled);
    }

    [Fact]
    public async Task Register_CreatesClassHandlerPerRequest()
    {
        AddHandler.InstancesCreated = 0;
        var flux = Flux.Create()
            .Register<AddCommand, int, AddHandler>()
            .Build();

        Assert.Equal(3, await flux.SendAsync<int>(new AddCommand(3)));
        Assert.Equal(4, await flux.SendAsync<int>(new AddCommand(4)));
        Assert.Equal(2, AddHandler.InstancesCreated);
    }

    [Fact]
    public async Task Register_UsesProvidedHandlerInstance()
    {
        var handler = new AddHandler();
        var flux = Flux.Create()
            .Register<AddCommand, int>(handler)
            .Build();

        Assert.Equal(4, await flux.SendAsync<int>(new AddCommand(4)));
    }

    [Fact]
    public async Task Register_CallsHandlerFactoryForEachRequest()
    {
        var factoryCalls = 0;
        var flux = Flux.Create()
            .Register<AddCommand, int>(() =>
            {
                factoryCalls++;
                return new AddHandler();
            })
            .Build();

        Assert.Equal(1, await flux.SendAsync<int>(new AddCommand(1)));
        Assert.Equal(2, await flux.SendAsync<int>(new AddCommand(2)));
        Assert.Equal(2, factoryCalls);
    }

    [Fact]
    public async Task Register_SupportsCommandHandlerInterface()
    {
        var flux = Flux.Create()
            .Register<NoResultCommand, NoResultHandler>()
            .Build();

        await flux.SendAsync(new NoResultCommand());
    }

    [Fact]
    public async Task Register_SupportsQueryHandlerInterface()
    {
        var flux = Flux.Create()
            .Register<LookupQuery, string, LookupHandler>()
            .Build();

        Assert.Equal("registered", await flux.QueryAsync<string>(new LookupQuery("registered")));
    }

    [Fact]
    public async Task Build_CreatesImmutableHandlerSnapshot()
    {
        var builder = Flux.Create()
            .HandleSync<AddCommand, int>(command => command.Value);
        var built = builder.Build();
        builder.HandleSync<LookupQuery, string>(query => query.Key);

        Assert.Equal(7, await built.SendAsync<int>(new AddCommand(7)));
        await Assert.ThrowsAsync<MissingHandlerException>(
            async () => await built.QueryAsync<string>(new LookupQuery("not registered")));
    }

    [Fact]
    public async Task PublishAsync_InvokesEveryEventHandlerInRegistrationOrder()
    {
        var order = new List<int>();
        var flux = Flux.Create()
            .HandleEventSync<SampleEvent>(_ => order.Add(1))
            .HandleEvent<SampleEvent>((_, _) =>
            {
                order.Add(2);
                return ValueTask.CompletedTask;
            })
            .Build();

        await flux.PublishAsync(new SampleEvent());

        Assert.Equal(new[] { 1, 2 }, order);
    }

    [Fact]
    public async Task PublishAsync_ReportsHandlerExceptions()
    {
        var expected = new InvalidOperationException("handler failed");
        var flux = Flux.Create()
            .HandleEventSync<SampleEvent>(_ => throw expected)
            .Build();

        var report = await flux.PublishAsync(new SampleEvent());

        Assert.Same(expected, Assert.Single(report.AggregateException!.InnerExceptions));
    }

    [Fact]
    public async Task PublishAsync_PassesCancellationToken()
    {
        using var source = new CancellationTokenSource();
        var received = CancellationToken.None;
        var flux = Flux.Create()
            .HandleEvent<SampleEvent>((_, cancellationToken) =>
            {
                received = cancellationToken;
                return ValueTask.CompletedTask;
            })
            .Build();

        await flux.PublishAsync(new SampleEvent(), source.Token);

        Assert.Equal(source.Token, received);
    }

    [Fact]
    public async Task PublishAsync_WithNoEventHandlersCompletes()
    {
        var flux = Flux.Create().Build();

        await flux.PublishAsync(new SampleEvent());
    }

    [Fact]
    public async Task RegisterEvent_SupportsClassInstanceAndFactory()
    {
        ClassEventHandler.Calls = 0;
        var calls = 0;
        var instance = new EventCounter(() => calls++);
        var factoryCalls = 0;
        var flux = Flux.Create()
            .RegisterEvent<SampleEvent, ClassEventHandler>()
            .RegisterEvent<SampleEvent>(instance)
            .RegisterEvent<SampleEvent>(() =>
            {
                factoryCalls++;
                return new EventCounter(() => calls++);
            })
            .Build();

        await flux.PublishAsync(new SampleEvent());

        Assert.Equal(2, calls);
        Assert.Equal(1, factoryCalls);
        Assert.Equal(1, ClassEventHandler.Calls);
    }

    [Fact]
    public async Task Register_ThrowsStructuredExceptionWhenFactoryReturnsNull()
    {
        var flux = Flux.Create()
            .Register<AddCommand, int>(() => null!)
            .Build();

        var exception = await Assert.ThrowsAsync<InvalidHandlerRegistrationException>(
            async () => await flux.SendAsync<int>(new AddCommand(1)));

        Assert.Equal(typeof(AddCommand), exception.MessageType);
        Assert.Equal(typeof(int), exception.ExpectedResponseType);
        Assert.Equal(typeof(ICommandHandler<AddCommand, int>), exception.HandlerType);
    }

    [Fact]
    public async Task SendAsync_ThrowsStructuredExceptionForResponseTypeMismatch()
    {
        var flux = Flux.Create()
            .HandleSync<MultiContractMessage, int>(_ => 1)
            .Build();

        var exception = await Assert.ThrowsAsync<InvalidHandlerRegistrationException>(
            async () => await flux.SendAsync<string>((IRequest<string>)new MultiContractMessage()));

        Assert.Equal(typeof(MultiContractMessage), exception.MessageType);
        Assert.Equal(typeof(string), exception.ExpectedResponseType);
        Assert.Equal(typeof(int), exception.RegisteredResponseType);
    }

    private sealed record AddCommand(int Value) : ICommand<int>;

    private sealed record LookupQuery(string Key) : IQuery<string>;

    private readonly record struct StructCommand(int Value) : ICommand<int>;

    private readonly record struct StructQuery(int Value) : IQuery<int>;

    private sealed record GenericRequest(int Value) : IRequest<int>;

    private sealed record NoResultCommand : ICommand;

    private sealed record NullableQuery : IQuery<string?>;

    private sealed record NumberStreamRequest : IStreamRequest<int>;

    private sealed record ClassStreamRequest : IStreamRequest<int>;

    private sealed record InstanceStreamRequest : IStreamRequest<int>;

    private sealed record FactoryStreamRequest : IStreamRequest<int>;

    private sealed record SampleEvent : IEvent;

    private sealed class MultiContractMessage : IRequest<int>, IRequest<string>;

    private sealed class AddHandler : ICommandHandler<AddCommand, int>
    {
        public static int InstancesCreated { get; set; }

        public AddHandler()
        {
            InstancesCreated++;
        }

        public ValueTask<int> Handle(AddCommand request, CancellationToken cancellationToken) =>
            ValueTask.FromResult(request.Value);
    }

    private sealed class NoResultHandler : ICommandHandler<NoResultCommand>
    {
        public ValueTask Handle(NoResultCommand request, CancellationToken cancellationToken) =>
            ValueTask.CompletedTask;
    }

    private sealed class LookupHandler : IQueryHandler<LookupQuery, string>
    {
        public ValueTask<string> Handle(LookupQuery request, CancellationToken cancellationToken) =>
            ValueTask.FromResult(request.Key);
    }

    private sealed class ClassEventHandler : IEventHandler<SampleEvent>
    {
        public static int Calls { get; set; }

        public ValueTask Handle(SampleEvent notification, CancellationToken cancellationToken) =>
            Complete();

        private static ValueTask Complete()
        {
            Calls++;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class EventCounter(Action increment) : IEventHandler<SampleEvent>
    {
        public ValueTask Handle(SampleEvent notification, CancellationToken cancellationToken)
        {
            increment();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class ClassStreamHandler : IStreamRequestHandler<ClassStreamRequest, int>
    {
        public static int Calls;

        public IAsyncEnumerable<int> Handle(
            ClassStreamRequest request,
            CancellationToken cancellationToken) =>
            Emit(() => Interlocked.Increment(ref Calls), cancellationToken);
    }

    private sealed class InstanceStreamHandler(Action onHandle) :
        IStreamRequestHandler<InstanceStreamRequest, int>
    {
        public IAsyncEnumerable<int> Handle(
            InstanceStreamRequest request,
            CancellationToken cancellationToken) =>
            Emit(onHandle, cancellationToken);
    }

    private sealed class FactoryStreamHandler : IStreamRequestHandler<FactoryStreamRequest, int>
    {
        public IAsyncEnumerable<int> Handle(
            FactoryStreamRequest request,
            CancellationToken cancellationToken) =>
            Emit(static () => { }, cancellationToken);
    }

    private static async Task Consume<TItem>(IAsyncEnumerable<TItem> stream)
    {
        await foreach (var _ in stream)
        {
        }
    }

    private static async IAsyncEnumerable<int> Emit(
        Action onHandle,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        onHandle();
        cancellationToken.ThrowIfCancellationRequested();
        yield return 1;
        await Task.Yield();
    }

    private static async IAsyncEnumerable<int> Generate(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        yield return 1;
        await Task.Yield();
        cancellationToken.ThrowIfCancellationRequested();
        yield return 2;
    }

    private static async IAsyncEnumerable<int> GenerateUntilCanceled(
        Action onDispose,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        try
        {
            yield return 1;
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }
        finally
        {
            onDispose();
        }
    }

    private static async IAsyncEnumerable<int> GenerateThenFail(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        yield return 1;
        await Task.Yield();
        throw new InvalidOperationException("stream failed");
    }
}
