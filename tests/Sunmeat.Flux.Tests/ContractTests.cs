using Sunmeat.Flux;
using Xunit;

namespace Sunmeat.Flux.Tests;

public sealed class ContractTests
{
    [Fact]
    public void UnitValue_IsTheDefaultUnitValue()
    {
        Assert.Equal(default, Unit.Value);
    }

    [Fact]
    public void CommandWithoutResponse_IsAUnitRequest()
    {
        Assert.IsAssignableFrom<IRequest<Unit>>(new SampleCommand());
    }

    [Fact]
    public void Event_IsAlsoALocalNotification()
    {
        Assert.IsAssignableFrom<INotification>(new SampleEvent());
    }

    private sealed class SampleCommand : ICommand
    {
    }

    private sealed class SampleEvent : IEvent
    {
    }
}
