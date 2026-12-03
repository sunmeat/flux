using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;

namespace Sunmeat.Flux.DependencyInjection;

/// <summary>
/// Configures handler and behavior registrations for <see cref="FluxServiceCollectionExtensions.AddFlux"/>.
/// </summary>
public sealed class FluxOptions
{
    private readonly List<IFluxRegistration> _registrations = [];
    private readonly List<IOpenBehaviorRegistration> _openBehaviors = [];
    private readonly List<object> _behaviorRegistrationOrder = [];
    private readonly List<IFluxStreamRegistration> _streamBehaviorRegistrationOrder = [];
    private readonly HashSet<Assembly> _scannedAssemblies = [];

    /// <summary>
    /// Gets or sets the event publication strategy. Sequential fail-fast is the default.
    /// </summary>
    public EventPublicationOptions EventPublicationOptions { get; set; } = new();

    /// <summary>
    /// Registers a request handler type.
    /// </summary>
    public FluxOptions RegisterHandler<TRequest, TResult, THandler>(
        ServiceLifetime lifetime = ServiceLifetime.Scoped)
        where TRequest : IRequest<TResult>
        where THandler : class, IRequestHandler<TRequest, TResult>
    {
        Add(new RequestHandlerRegistration<TRequest, TResult, THandler>(lifetime));
        return this;
    }

    /// <summary>
    /// Registers a request handler factory. Scoped and transient factories receive the
    /// per-dispatch scope provider; singleton factories follow the container's root lifetime rules.
    /// </summary>
    public FluxOptions RegisterHandler<TRequest, TResult>(
        Func<IServiceProvider, IRequestHandler<TRequest, TResult>> factory,
        ServiceLifetime lifetime = ServiceLifetime.Scoped)
        where TRequest : IRequest<TResult>
    {
        ArgumentNullException.ThrowIfNull(factory);
        Add(new RequestHandlerFactoryRegistration<TRequest, TResult>(factory, lifetime));
        return this;
    }

    /// <summary>
    /// Registers a streaming request handler type.
    /// Its DI scope remains alive until the stream enumeration ends or is disposed.
    /// </summary>
    public FluxOptions RegisterStreamHandler<TRequest, TItem, THandler>(
        ServiceLifetime lifetime = ServiceLifetime.Scoped)
        where TRequest : IStreamRequest<TItem>
        where THandler : class, IStreamRequestHandler<TRequest, TItem>
    {
        Add(new StreamHandlerRegistration<TRequest, TItem, THandler>(lifetime));
        return this;
    }

    /// <summary>
    /// Registers a streaming request handler factory. The factory receives the stream's DI scope provider.
    /// </summary>
    public FluxOptions RegisterStreamHandler<TRequest, TItem>(
        Func<IServiceProvider, IStreamRequestHandler<TRequest, TItem>> factory,
        ServiceLifetime lifetime = ServiceLifetime.Scoped)
        where TRequest : IStreamRequest<TItem>
    {
        ArgumentNullException.ThrowIfNull(factory);
        Add(new StreamHandlerFactoryRegistration<TRequest, TItem>(factory, lifetime));
        return this;
    }

    /// <summary>
    /// Registers a command handler type for a command without a result.
    /// </summary>
    public FluxOptions RegisterCommandHandler<TCommand, THandler>(
        ServiceLifetime lifetime = ServiceLifetime.Scoped)
        where TCommand : ICommand
        where THandler : class, ICommandHandler<TCommand>
    {
        Add(new CommandHandlerRegistration<TCommand, THandler>(lifetime));
        return this;
    }

    /// <summary>
    /// Registers a command handler factory for a command without a result.
    /// </summary>
    public FluxOptions RegisterCommandHandler<TCommand>(
        Func<IServiceProvider, ICommandHandler<TCommand>> factory,
        ServiceLifetime lifetime = ServiceLifetime.Scoped)
        where TCommand : ICommand
    {
        ArgumentNullException.ThrowIfNull(factory);
        Add(new CommandHandlerFactoryRegistration<TCommand>(factory, lifetime));
        return this;
    }

    /// <summary>
    /// Registers an event handler type. Each publication handler invocation gets its own scope.
    /// </summary>
    public FluxOptions RegisterEventHandler<TEvent, THandler>(
        ServiceLifetime lifetime = ServiceLifetime.Scoped)
        where TEvent : IEvent
        where THandler : class, IEventHandler<TEvent>
    {
        Add(new EventHandlerRegistration<TEvent, THandler>(lifetime));
        return this;
    }

    /// <summary>
    /// Registers an event handler factory. Scoped and transient factories receive the
    /// per-handler scope provider; singleton factories follow the container's root lifetime rules.
    /// </summary>
    public FluxOptions RegisterEventHandler<TEvent>(
        Func<IServiceProvider, IEventHandler<TEvent>> factory,
        ServiceLifetime lifetime = ServiceLifetime.Scoped)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(factory);
        Add(new EventHandlerFactoryRegistration<TEvent>(factory, lifetime));
        return this;
    }

    /// <summary>
    /// Registers a typed pipeline behavior.
    /// </summary>
    public FluxOptions RegisterBehavior<TMessage, TResult, TBehavior>(
        ServiceLifetime lifetime = ServiceLifetime.Scoped)
        where TBehavior : class, IFluxBehavior<TMessage, TResult>
    {
        AddBehavior(new BehaviorRegistration<TMessage, TResult, TBehavior>(lifetime));
        return this;
    }

    /// <summary>
    /// Registers a typed pipeline behavior factory. Each dispatch resolves it from a behavior scope.
    /// </summary>
    public FluxOptions RegisterBehavior<TMessage, TResult>(
        Func<IServiceProvider, IFluxBehavior<TMessage, TResult>> factory,
        ServiceLifetime lifetime = ServiceLifetime.Scoped)
    {
        ArgumentNullException.ThrowIfNull(factory);
        AddBehavior(new BehaviorFactoryRegistration<TMessage, TResult>(factory, lifetime));
        return this;
    }

    /// <summary>
    /// Registers a streaming pipeline behavior type.
    /// </summary>
    public FluxOptions RegisterStreamBehavior<TRequest, TItem, TBehavior>(
        ServiceLifetime lifetime = ServiceLifetime.Scoped)
        where TRequest : IStreamRequest<TItem>
        where TBehavior : class, IFluxStreamBehavior<TRequest, TItem>
    {
        AddStreamBehavior(new StreamBehaviorRegistration<TRequest, TItem, TBehavior>(lifetime));
        return this;
    }

    /// <summary>
    /// Registers a streaming pipeline behavior factory.
    /// </summary>
    public FluxOptions RegisterStreamBehavior<TRequest, TItem>(
        Func<IServiceProvider, IFluxStreamBehavior<TRequest, TItem>> factory,
        ServiceLifetime lifetime = ServiceLifetime.Scoped)
        where TRequest : IStreamRequest<TItem>
    {
        ArgumentNullException.ThrowIfNull(factory);
        AddStreamBehavior(new StreamBehaviorFactoryRegistration<TRequest, TItem>(factory, lifetime));
        return this;
    }

    /// <summary>
    /// Registers an open generic behavior type such as <c>AuditBehavior&lt;,&gt;</c>.
    /// It is applied to each registered request type it can close for.
    /// </summary>
    public FluxOptions RegisterOpenGenericBehavior(
        Type behaviorType,
        ServiceLifetime lifetime = ServiceLifetime.Scoped)
    {
        ArgumentNullException.ThrowIfNull(behaviorType);
        if (!behaviorType.IsGenericTypeDefinition
            || behaviorType.GetGenericArguments().Length != 2
            || behaviorType.IsAbstract
            || !behaviorType.GetInterfaces().Any(interfaceType =>
                IsFluxBehaviorDefinition(interfaceType)
                && interfaceType.GetGenericArguments().SequenceEqual(behaviorType.GetGenericArguments())))
        {
            throw new ArgumentException(
                "The behavior must be a non-abstract two-parameter open generic type implementing IFluxBehavior<TMessage, TResult>.",
                nameof(behaviorType));
        }

        var registration = new OpenBehaviorRegistration(behaviorType, lifetime);
        _openBehaviors.Add(registration);
        _behaviorRegistrationOrder.Add(registration);
        return this;
    }

    /// <summary>
    /// Scans an assembly for concrete request/event handlers and pipeline behaviors.
    /// Sequential event publication remains the default unless explicitly configured otherwise.
    /// </summary>
    public FluxOptions Scan(params Assembly[] assemblies)
        => Scan(static _ => true, assemblies);

    /// <summary>
    /// Scans selected concrete types in the specified assemblies.
    /// </summary>
    public FluxOptions Scan(Func<Type, bool> typeFilter, params Assembly[] assemblies)
    {
        ArgumentNullException.ThrowIfNull(typeFilter);
        ArgumentNullException.ThrowIfNull(assemblies);
        foreach (var assembly in assemblies)
        {
            ArgumentNullException.ThrowIfNull(assembly);
            if (!_scannedAssemblies.Add(assembly))
            {
                continue;
            }

            foreach (var implementationType in GetLoadableTypes(assembly)
                .Where(type => type.IsClass && !type.IsAbstract && typeFilter(type))
                .OrderBy(type => type.FullName, StringComparer.Ordinal))
            {
                foreach (var serviceType in implementationType.GetInterfaces()
                    .OrderBy(type => type.FullName, StringComparer.Ordinal))
                {
                    if (!serviceType.IsGenericType)
                    {
                        continue;
                    }

                    var definition = serviceType.GetGenericTypeDefinition();
                    var arguments = serviceType.GetGenericArguments();
                    if (implementationType.ContainsGenericParameters
                        && definition != typeof(IFluxBehavior<,>))
                    {
                        continue;
                    }

                    if (definition == typeof(IRequestHandler<,>))
                    {
                        Add(CreateClosed(
                            typeof(RequestHandlerRegistration<,,>),
                            arguments[0],
                            arguments[1],
                            implementationType));
                    }
                    else if (definition == typeof(IStreamRequestHandler<,>))
                    {
                        Add(CreateClosed(
                            typeof(StreamHandlerRegistration<,,>),
                            arguments[0],
                            arguments[1],
                            implementationType));
                    }
                    else if (definition == typeof(ICommandHandler<>))
                    {
                        Add(CreateClosed(
                            typeof(CommandHandlerRegistration<,>),
                            arguments[0],
                            implementationType));
                    }
                    else if (definition == typeof(IEventHandler<>))
                    {
                        Add(CreateClosed(
                            typeof(EventHandlerRegistration<,>),
                            arguments[0],
                            implementationType));
                    }
                    else if (definition == typeof(IFluxBehavior<,>))
                    {
                        if (implementationType.ContainsGenericParameters
                            || arguments.Any(argument => argument.ContainsGenericParameters))
                        {
                            if (!_openBehaviors.Any(registration => registration.ImplementationType == implementationType))
                            {
                                RegisterOpenGenericBehavior(implementationType);
                            }
                        }
                        else
                        {
                            AddBehavior(CreateClosed(
                                typeof(BehaviorRegistration<,,>),
                                arguments[0],
                                arguments[1],
                                implementationType));
                        }
                    }
                    else if (definition == typeof(IFluxStreamBehavior<,>)
                        && !implementationType.ContainsGenericParameters)
                    {
                        AddStreamBehavior(CreateClosed(
                            typeof(StreamBehaviorRegistration<,,>),
                            arguments[0],
                            arguments[1],
                            implementationType));
                    }
                }
            }
        }

        return this;
    }

    internal void RegisterServices(IServiceCollection services)
    {
        foreach (var registration in _registrations)
        {
            registration.RegisterService(services);
        }

        foreach (var registration in _openBehaviors)
        {
            registration.RegisterService(services);
        }
    }

    internal void Apply(FluxBuilder builder, IServiceScopeFactory scopeFactory, object scopeOwner)
    {
        var requestTypes = _registrations
            .Where(registration => registration is not IFluxStreamRegistration
                && registration.RequestType is not null
                && registration.ResponseType is not null)
            .Select(registration => (
                MessageType: registration.RequestType!,
                ResponseType: registration.ResponseType!))
            .Distinct()
            .ToArray();
        foreach (var (messageType, responseType) in requestTypes)
        {
            var scopeRegistrationType = typeof(DispatchScopeRegistration<,>).MakeGenericType(
                messageType,
                responseType);
            var scopeRegistration = (IDispatchScopeRegistration)(Activator.CreateInstance(
                scopeRegistrationType,
                scopeFactory,
                scopeOwner) ?? throw new InvalidOperationException(
                    $"Could not create dispatch scope registration for '{messageType}'."));
            scopeRegistration.Apply(builder);
        }

        var streamRequestTypes = _registrations
            .OfType<IFluxStreamRegistration>()
            .Where(registration => registration.RequestType is not null && registration.ResponseType is not null)
            .Select(registration => (
                MessageType: registration.RequestType!,
                ItemType: registration.ResponseType!))
            .Distinct()
            .ToArray();

        foreach (var (messageType, itemType) in streamRequestTypes)
        {
            var scopeRegistrationType = typeof(DispatchStreamScopeRegistration<,>).MakeGenericType(
                messageType,
                itemType);
            var scopeRegistration = (IDispatchStreamScopeRegistration)(Activator.CreateInstance(
                scopeRegistrationType,
                scopeFactory,
                scopeOwner) ?? throw new InvalidOperationException(
                    $"Could not create stream dispatch scope registration for '{messageType}'."));
            scopeRegistration.Apply(builder);
        }

        foreach (var registration in _registrations.Where(registration =>
            registration is not IFluxBehaviorRegistration
            && registration is not IFluxStreamBehaviorRegistration
            && registration is not IFluxStreamRegistration))
        {
            registration.Apply(builder, scopeFactory, scopeOwner);
        }

        foreach (var registration in _registrations.OfType<IFluxStreamRegistration>()
            .Where(registration => registration is not IFluxStreamBehaviorRegistration))
        {
            registration.ApplyStream(builder, scopeFactory, scopeOwner);
        }

        foreach (var registration in _streamBehaviorRegistrationOrder)
        {
            registration.ApplyStream(builder, scopeFactory, scopeOwner);
        }

        foreach (var registration in _behaviorRegistrationOrder)
        {
            if (registration is IFluxRegistration closedBehavior)
            {
                closedBehavior.Apply(builder, scopeFactory, scopeOwner);
                continue;
            }

            var openBehavior = (IOpenBehaviorRegistration)registration;
            foreach (var (messageType, responseType) in requestTypes)
            {
                openBehavior.Apply(builder, scopeFactory, scopeOwner, messageType, responseType);
            }
        }
    }

    private void Add(IFluxRegistration registration) => _registrations.Add(registration);

    private void AddBehavior(IFluxRegistration registration)
    {
        _registrations.Add(registration);
        _behaviorRegistrationOrder.Add(registration);
    }

    private void AddStreamBehavior(IFluxRegistration registration)
    {
        _registrations.Add(registration);
        if (registration is not IFluxStreamRegistration streamRegistration
            || registration is not IFluxStreamBehaviorRegistration)
        {
            throw new InvalidOperationException("The streaming behavior registration has an invalid type.");
        }

        _streamBehaviorRegistrationOrder.Add(streamRegistration);
    }

    private static bool IsFluxBehaviorDefinition(Type interfaceType) =>
        interfaceType.IsGenericType
        && interfaceType.GetGenericTypeDefinition() == typeof(IFluxBehavior<,>);

    private static Type[] GetLoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            var loaderExceptions = exception.LoaderExceptions
                .Where(loaderException => loaderException is not null)
                .Cast<Exception>()
                .ToArray();
            throw new InvalidOperationException(
                $"Could not load all types while scanning assembly '{assembly.FullName}'.",
                new AggregateException(loaderExceptions));
        }
    }

    private static IFluxRegistration CreateClosed(
        Type openRegistrationType,
        Type first,
        Type second,
        Type implementationType)
    {
        var registrationType = openRegistrationType.MakeGenericType(first, second, implementationType);
        return (IFluxRegistration)(Activator.CreateInstance(registrationType)
            ?? throw new InvalidOperationException($"Could not create registration '{registrationType}'."));
    }

    private static IFluxRegistration CreateClosed(
        Type openRegistrationType,
        Type first,
        Type implementationType)
    {
        var registrationType = openRegistrationType.MakeGenericType(first, implementationType);
        return (IFluxRegistration)(Activator.CreateInstance(registrationType)
            ?? throw new InvalidOperationException($"Could not create registration '{registrationType}'."));
    }
}

internal interface IFluxRegistration
{
    Type? RequestType { get; }

    Type? ResponseType { get; }

    void RegisterService(IServiceCollection services);

    void Apply(FluxBuilder builder, IServiceScopeFactory scopeFactory, object scopeOwner);
}

internal interface IFluxBehaviorRegistration : IFluxRegistration
{
}

internal interface IFluxStreamRegistration : IFluxRegistration
{
    void ApplyStream(FluxBuilder builder, IServiceScopeFactory scopeFactory, object scopeOwner);
}

internal interface IFluxStreamBehaviorRegistration : IFluxStreamRegistration
{
}

internal interface IOpenBehaviorRegistration
{
    Type ImplementationType { get; }

    void RegisterService(IServiceCollection services);

    void Apply(
        FluxBuilder builder,
        IServiceScopeFactory scopeFactory,
        object scopeOwner,
        Type messageType,
        Type responseType);
}

internal abstract class FluxRegistration<TService>(ServiceLifetime lifetime) : IFluxRegistration
    where TService : class
{
    protected ServiceLifetime Lifetime { get; } = lifetime;

    protected string LifetimeName => Lifetime.ToString().ToLowerInvariant();

    protected object ServiceKey { get; } = new();

    public virtual Type? RequestType => null;

    public virtual Type? ResponseType => null;

    public abstract void RegisterService(IServiceCollection services);

    public abstract void Apply(FluxBuilder builder, IServiceScopeFactory scopeFactory, object scopeOwner);

    protected void AddFactory(IServiceCollection services, Func<IServiceProvider, TService> factory) =>
        services.Add(ServiceDescriptor.DescribeKeyed(typeof(TService), ServiceKey, (serviceProvider, _) =>
            factory(serviceProvider)
            ?? throw new InvalidOperationException($"The DI factory for '{typeof(TService)}' returned null."), Lifetime));

    protected void AddImplementation(IServiceCollection services, Type implementationType) =>
        services.Add(ServiceDescriptor.DescribeKeyed(typeof(TService), ServiceKey, implementationType, Lifetime));
}

internal sealed class RequestHandlerRegistration<TRequest, TResult, THandler>(ServiceLifetime lifetime) :
    FluxRegistration<IRequestHandler<TRequest, TResult>>(lifetime)
    where TRequest : IRequest<TResult>
    where THandler : class, IRequestHandler<TRequest, TResult>
{
    public RequestHandlerRegistration() : this(ServiceLifetime.Scoped)
    {
    }

    public override Type? RequestType => typeof(TRequest);

    public override Type? ResponseType => typeof(TResult);

    public override void RegisterService(IServiceCollection services) =>
        AddImplementation(services, typeof(THandler));

    public override void Apply(FluxBuilder builder, IServiceScopeFactory scopeFactory, object scopeOwner) =>
        builder.HandleWithMetadata<TRequest, TResult>(async (request, cancellationToken) =>
        {
            var handler = FluxDiDispatchScope.GetCurrentProvider(scopeOwner)
                .GetRequiredKeyedService<IRequestHandler<TRequest, TResult>>(ServiceKey);
            return await handler.Handle(request, cancellationToken).ConfigureAwait(false);
        }, new FluxRegistrationMetadata("dependency-injection", typeof(THandler).FullName, LifetimeName));
}

internal sealed class RequestHandlerFactoryRegistration<TRequest, TResult>(
    Func<IServiceProvider, IRequestHandler<TRequest, TResult>> factory,
    ServiceLifetime lifetime) : FluxRegistration<IRequestHandler<TRequest, TResult>>(lifetime)
    where TRequest : IRequest<TResult>
{
    public override Type? RequestType => typeof(TRequest);

    public override Type? ResponseType => typeof(TResult);

    public override void RegisterService(IServiceCollection services) => AddFactory(services, factory);

    public override void Apply(FluxBuilder builder, IServiceScopeFactory scopeFactory, object scopeOwner) =>
        builder.HandleWithMetadata<TRequest, TResult>(async (request, cancellationToken) =>
        {
            var handler = FluxDiDispatchScope.GetCurrentProvider(scopeOwner)
                .GetRequiredKeyedService<IRequestHandler<TRequest, TResult>>(ServiceKey);
            return await handler.Handle(request, cancellationToken).ConfigureAwait(false);
        }, new FluxRegistrationMetadata("dependency-injection-factory", null, LifetimeName));
}

internal sealed class StreamHandlerRegistration<TRequest, TItem, THandler>(ServiceLifetime lifetime) :
    FluxRegistration<IStreamRequestHandler<TRequest, TItem>>(lifetime),
    IFluxStreamRegistration
    where TRequest : IStreamRequest<TItem>
    where THandler : class, IStreamRequestHandler<TRequest, TItem>
{
    public StreamHandlerRegistration() : this(ServiceLifetime.Scoped)
    {
    }

    public override Type? RequestType => typeof(TRequest);

    public override Type? ResponseType => typeof(TItem);

    public override void RegisterService(IServiceCollection services) =>
        AddImplementation(services, typeof(THandler));

    public override void Apply(FluxBuilder builder, IServiceScopeFactory scopeFactory, object scopeOwner) =>
        throw new InvalidOperationException("Streaming registrations must be applied to a streaming pipeline.");

    public void ApplyStream(FluxBuilder builder, IServiceScopeFactory scopeFactory, object scopeOwner) =>
        builder.HandleStreamWithMetadata<TRequest, TItem>((request, cancellationToken) =>
            FluxDiDispatchScope.GetCurrentProvider(scopeOwner)
                .GetRequiredKeyedService<IStreamRequestHandler<TRequest, TItem>>(ServiceKey)
                .Handle(request, cancellationToken),
            new FluxRegistrationMetadata(
                "dependency-injection",
                typeof(THandler).FullName,
                LifetimeName));
}

internal sealed class StreamHandlerFactoryRegistration<TRequest, TItem>(
    Func<IServiceProvider, IStreamRequestHandler<TRequest, TItem>> factory,
    ServiceLifetime lifetime) : FluxRegistration<IStreamRequestHandler<TRequest, TItem>>(lifetime),
    IFluxStreamRegistration
    where TRequest : IStreamRequest<TItem>
{
    public override Type? RequestType => typeof(TRequest);

    public override Type? ResponseType => typeof(TItem);

    public override void RegisterService(IServiceCollection services) => AddFactory(services, factory);

    public override void Apply(FluxBuilder builder, IServiceScopeFactory scopeFactory, object scopeOwner) =>
        throw new InvalidOperationException("Streaming registrations must be applied to a streaming pipeline.");

    public void ApplyStream(FluxBuilder builder, IServiceScopeFactory scopeFactory, object scopeOwner) =>
        builder.HandleStreamWithMetadata<TRequest, TItem>((request, cancellationToken) =>
            FluxDiDispatchScope.GetCurrentProvider(scopeOwner)
                .GetRequiredKeyedService<IStreamRequestHandler<TRequest, TItem>>(ServiceKey)
                .Handle(request, cancellationToken),
            new FluxRegistrationMetadata("dependency-injection-factory", null, LifetimeName));
}

internal sealed class CommandHandlerRegistration<TCommand, THandler>(ServiceLifetime lifetime) :
    FluxRegistration<ICommandHandler<TCommand>>(lifetime)
    where TCommand : ICommand
    where THandler : class, ICommandHandler<TCommand>
{
    public CommandHandlerRegistration() : this(ServiceLifetime.Scoped)
    {
    }

    public override Type? RequestType => typeof(TCommand);

    public override Type? ResponseType => typeof(Unit);

    public override void RegisterService(IServiceCollection services) =>
        AddImplementation(services, typeof(THandler));

    public override void Apply(FluxBuilder builder, IServiceScopeFactory scopeFactory, object scopeOwner) =>
        builder.HandleWithMetadata<TCommand, Unit>(async (command, cancellationToken) =>
        {
            var handler = FluxDiDispatchScope.GetCurrentProvider(scopeOwner)
                .GetRequiredKeyedService<ICommandHandler<TCommand>>(ServiceKey);
            await handler.Handle(command, cancellationToken).ConfigureAwait(false);
            return Unit.Value;
        }, new FluxRegistrationMetadata("dependency-injection", typeof(THandler).FullName, LifetimeName));
}

internal sealed class CommandHandlerFactoryRegistration<TCommand>(
    Func<IServiceProvider, ICommandHandler<TCommand>> factory,
    ServiceLifetime lifetime) : FluxRegistration<ICommandHandler<TCommand>>(lifetime)
    where TCommand : ICommand
{
    public override Type? RequestType => typeof(TCommand);

    public override Type? ResponseType => typeof(Unit);

    public override void RegisterService(IServiceCollection services) => AddFactory(services, factory);

    public override void Apply(FluxBuilder builder, IServiceScopeFactory scopeFactory, object scopeOwner) =>
        builder.HandleWithMetadata<TCommand, Unit>(async (command, cancellationToken) =>
        {
            var handler = FluxDiDispatchScope.GetCurrentProvider(scopeOwner)
                .GetRequiredKeyedService<ICommandHandler<TCommand>>(ServiceKey);
            await handler.Handle(command, cancellationToken).ConfigureAwait(false);
            return Unit.Value;
        }, new FluxRegistrationMetadata("dependency-injection-factory", null, LifetimeName));
}

internal sealed class EventHandlerRegistration<TEvent, THandler>(ServiceLifetime lifetime) :
    FluxRegistration<IEventHandler<TEvent>>(lifetime)
    where TEvent : IEvent
    where THandler : class, IEventHandler<TEvent>
{
    public EventHandlerRegistration() : this(ServiceLifetime.Scoped)
    {
    }

    public override void RegisterService(IServiceCollection services) =>
        AddImplementation(services, typeof(THandler));

    public override void Apply(FluxBuilder builder, IServiceScopeFactory scopeFactory, object scopeOwner) =>
        builder.HandleEventWithMetadata<TEvent>(async (@event, cancellationToken) =>
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var handler = scope.ServiceProvider.GetRequiredKeyedService<IEventHandler<TEvent>>(ServiceKey);
            await handler.Handle(@event, cancellationToken).ConfigureAwait(false);
        }, new FluxRegistrationMetadata("dependency-injection", typeof(THandler).FullName, LifetimeName));
}

internal sealed class EventHandlerFactoryRegistration<TEvent>(
    Func<IServiceProvider, IEventHandler<TEvent>> factory,
    ServiceLifetime lifetime) : FluxRegistration<IEventHandler<TEvent>>(lifetime)
    where TEvent : IEvent
{
    public override void RegisterService(IServiceCollection services) => AddFactory(services, factory);

    public override void Apply(FluxBuilder builder, IServiceScopeFactory scopeFactory, object scopeOwner) =>
        builder.HandleEventWithMetadata<TEvent>(async (@event, cancellationToken) =>
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var handler = scope.ServiceProvider.GetRequiredKeyedService<IEventHandler<TEvent>>(ServiceKey);
            await handler.Handle(@event, cancellationToken).ConfigureAwait(false);
        }, new FluxRegistrationMetadata("dependency-injection-factory", null, LifetimeName));
}

internal sealed class BehaviorRegistration<TMessage, TResult, TBehavior>(ServiceLifetime lifetime) :
    FluxRegistration<IFluxBehavior<TMessage, TResult>>(lifetime),
    IFluxBehaviorRegistration
    where TBehavior : class, IFluxBehavior<TMessage, TResult>
{
    public BehaviorRegistration() : this(ServiceLifetime.Scoped)
    {
    }

    public override void RegisterService(IServiceCollection services) =>
        AddImplementation(services, typeof(TBehavior));

    public override void Apply(FluxBuilder builder, IServiceScopeFactory scopeFactory, object scopeOwner) =>
        builder.UseWithMetadata<TMessage, TResult>(
            new ScopedBehavior<TMessage, TResult>(ServiceKey, scopeOwner),
            typeof(TBehavior).FullName!,
            LifetimeName);
}

internal sealed class BehaviorFactoryRegistration<TMessage, TResult>(
    Func<IServiceProvider, IFluxBehavior<TMessage, TResult>> factory,
    ServiceLifetime lifetime) :
    FluxRegistration<IFluxBehavior<TMessage, TResult>>(lifetime),
    IFluxBehaviorRegistration
{
    public override void RegisterService(IServiceCollection services) => AddFactory(services, factory);

    public override void Apply(FluxBuilder builder, IServiceScopeFactory scopeFactory, object scopeOwner) =>
        builder.UseWithMetadata<TMessage, TResult>(
            new ScopedBehavior<TMessage, TResult>(ServiceKey, scopeOwner),
            "DI behavior factory",
            LifetimeName);
}

internal sealed class StreamBehaviorRegistration<TRequest, TItem, TBehavior>(ServiceLifetime lifetime) :
    FluxRegistration<IFluxStreamBehavior<TRequest, TItem>>(lifetime),
    IFluxStreamBehaviorRegistration
    where TRequest : IStreamRequest<TItem>
    where TBehavior : class, IFluxStreamBehavior<TRequest, TItem>
{
    public StreamBehaviorRegistration() : this(ServiceLifetime.Scoped)
    {
    }

    public override void RegisterService(IServiceCollection services) =>
        AddImplementation(services, typeof(TBehavior));

    public override void Apply(FluxBuilder builder, IServiceScopeFactory scopeFactory, object scopeOwner) =>
        throw new InvalidOperationException("Streaming registrations must be applied to a streaming pipeline.");

    public void ApplyStream(FluxBuilder builder, IServiceScopeFactory scopeFactory, object scopeOwner) =>
        builder.UseStreamWithMetadata<TRequest, TItem>(
            new ScopedStreamBehavior<TRequest, TItem>(ServiceKey, scopeOwner),
            typeof(TBehavior).FullName!,
            LifetimeName);
}

internal sealed class StreamBehaviorFactoryRegistration<TRequest, TItem>(
    Func<IServiceProvider, IFluxStreamBehavior<TRequest, TItem>> factory,
    ServiceLifetime lifetime) :
    FluxRegistration<IFluxStreamBehavior<TRequest, TItem>>(lifetime),
    IFluxStreamBehaviorRegistration
    where TRequest : IStreamRequest<TItem>
{
    public override void RegisterService(IServiceCollection services) => AddFactory(services, factory);

    public override void Apply(FluxBuilder builder, IServiceScopeFactory scopeFactory, object scopeOwner) =>
        throw new InvalidOperationException("Streaming registrations must be applied to a streaming pipeline.");

    public void ApplyStream(FluxBuilder builder, IServiceScopeFactory scopeFactory, object scopeOwner) =>
        builder.UseStreamWithMetadata<TRequest, TItem>(
            new ScopedStreamBehavior<TRequest, TItem>(ServiceKey, scopeOwner),
            "DI stream behavior factory",
            LifetimeName);
}

internal sealed class ScopedBehavior<TMessage, TResult>(object serviceKey, object scopeOwner) :
    IFluxBehavior<TMessage, TResult>
{
    public async ValueTask<TResult> Handle(
        TMessage message,
        FluxContext context,
        FluxNext<TResult> next,
        CancellationToken cancellationToken)
    {
        var behavior = FluxDiDispatchScope.GetCurrentProvider(scopeOwner)
            .GetRequiredKeyedService<IFluxBehavior<TMessage, TResult>>(serviceKey);
        return await behavior.Handle(message, context, next, cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class ScopedStreamBehavior<TRequest, TItem>(object serviceKey, object scopeOwner) :
    IFluxStreamBehavior<TRequest, TItem>
    where TRequest : IStreamRequest<TItem>
{
    public IAsyncEnumerable<TItem> Handle(
        TRequest request,
        FluxContext context,
        FluxStreamNext<TItem> next,
        CancellationToken cancellationToken)
    {
        var behavior = FluxDiDispatchScope.GetCurrentProvider(scopeOwner)
            .GetRequiredKeyedService<IFluxStreamBehavior<TRequest, TItem>>(serviceKey);
        return behavior.Handle(request, context, next, cancellationToken);
    }
}

internal sealed class OpenBehaviorRegistration(Type implementationType, ServiceLifetime lifetime) :
    IOpenBehaviorRegistration
{
    public Type ImplementationType { get; } = implementationType;

    private object ServiceKey { get; } = new();

    public void RegisterService(IServiceCollection services) =>
        services.Add(ServiceDescriptor.DescribeKeyed(typeof(IFluxBehavior<,>), ServiceKey, ImplementationType, lifetime));

    public void Apply(
        FluxBuilder builder,
        IServiceScopeFactory scopeFactory,
        object scopeOwner,
        Type messageType,
        Type responseType)
    {
        Type closedBehaviorType;
        try
        {
            closedBehaviorType = ImplementationType.MakeGenericType(messageType, responseType);
        }
        catch (ArgumentException)
        {
            return;
        }

        var behaviorInterface = typeof(IFluxBehavior<,>).MakeGenericType(messageType, responseType);
        if (!behaviorInterface.IsAssignableFrom(closedBehaviorType))
        {
            throw new InvalidOperationException(
                $"Closed open behavior '{closedBehaviorType}' does not implement '{behaviorInterface}'.");
        }

        var registrationType = typeof(OpenBehaviorPairRegistration<,>).MakeGenericType(messageType, responseType);
        var registration = (IOpenBehaviorPairRegistration)(Activator.CreateInstance(
            registrationType,
            ServiceKey,
            scopeOwner,
            ImplementationType.FullName ?? ImplementationType.Name,
            lifetime.ToString().ToLowerInvariant()) ?? throw new InvalidOperationException(
                $"Could not create open behavior registration for '{messageType}'."));
        registration.Apply(builder);
    }
}

internal interface IOpenBehaviorPairRegistration
{
    void Apply(FluxBuilder builder);
}

internal sealed class OpenBehaviorPairRegistration<TMessage, TResult>(
    object serviceKey,
    object scopeOwner,
    string implementationType,
    string lifetime) :
    IOpenBehaviorPairRegistration
{
    public void Apply(FluxBuilder builder) =>
        builder.UseWithMetadata<TMessage, TResult>(
            new ScopedBehavior<TMessage, TResult>(serviceKey, scopeOwner),
            implementationType,
            lifetime);
}

internal interface IDispatchScopeRegistration
{
    void Apply(FluxBuilder builder);
}

internal sealed class DispatchScopeRegistration<TMessage, TResult>(
    IServiceScopeFactory scopeFactory,
    object scopeOwner) :
    IDispatchScopeRegistration
{
    public void Apply(FluxBuilder builder) =>
        builder.UseWithMetadata<TMessage, TResult>(
            new DispatchScopeBehavior<TMessage, TResult>(scopeFactory, scopeOwner),
            "DI dispatch scope",
            "PerDispatch");
}

internal sealed class DispatchScopeBehavior<TMessage, TResult>(
    IServiceScopeFactory scopeFactory,
    object scopeOwner) :
    IFluxBehavior<TMessage, TResult>
{
    public async ValueTask<TResult> Handle(
        TMessage message,
        FluxContext context,
        FluxNext<TResult> next,
        CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        using var currentScope = FluxDiDispatchScope.Enter(scopeOwner, scope.ServiceProvider);
        return await next(cancellationToken).ConfigureAwait(false);
    }
}

internal interface IDispatchStreamScopeRegistration
{
    void Apply(FluxBuilder builder);
}

internal sealed class DispatchStreamScopeRegistration<TRequest, TItem>(
    IServiceScopeFactory scopeFactory,
    object scopeOwner) : IDispatchStreamScopeRegistration
    where TRequest : IStreamRequest<TItem>
{
    public void Apply(FluxBuilder builder) =>
        builder.UseStreamWithMetadata<TRequest, TItem>(
            new DispatchStreamScopeBehavior<TRequest, TItem>(scopeFactory, scopeOwner),
            "DI stream dispatch scope",
            "PerEnumeration");
}

internal sealed class DispatchStreamScopeBehavior<TRequest, TItem>(
    IServiceScopeFactory scopeFactory,
    object scopeOwner) : IFluxStreamBehavior<TRequest, TItem>
    where TRequest : IStreamRequest<TItem>
{
    public IAsyncEnumerable<TItem> Handle(
        TRequest request,
        FluxContext context,
        FluxStreamNext<TItem> next,
        CancellationToken cancellationToken) =>
        Enumerate(next, cancellationToken);

    private async IAsyncEnumerable<TItem> Enumerate(
        FluxStreamNext<TItem> next,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        using var currentScope = FluxDiDispatchScope.Enter(scopeOwner, scope.ServiceProvider);
        await foreach (var item in next(cancellationToken)
            .WithCancellation(cancellationToken)
            .ConfigureAwait(false))
        {
            yield return item;
        }
    }
}

internal static class FluxDiDispatchScope
{
    private static readonly AsyncLocal<DispatchScopeState?> CurrentState = new();

    internal static IServiceProvider GetCurrentProvider(object scopeOwner)
    {
        var state = CurrentState.Value;
        if (state is null || !ReferenceEquals(state.Owner, scopeOwner))
        {
            throw new InvalidOperationException("No Flux DI dispatch scope is active for this Flux instance.");
        }

        return state.ServiceProvider;
    }

    internal static IDisposable Enter(object scopeOwner, IServiceProvider serviceProvider)
    {
        var previous = CurrentState.Value;
        CurrentState.Value = new DispatchScopeState(scopeOwner, serviceProvider);
        return new Scope(previous);
    }

    private sealed record DispatchScopeState(object Owner, IServiceProvider ServiceProvider);

    private sealed class Scope(DispatchScopeState? previous) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            CurrentState.Value = previous;
            _disposed = true;
        }
    }
}
