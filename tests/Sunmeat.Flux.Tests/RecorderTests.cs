using Sunmeat.Flux.Testing;
using Xunit;

namespace Sunmeat.Flux.Tests;

public class RecorderTests
{
    [Fact]
    public async Task RecorderDistinguishesStubsAndRealPublicationAttempts()
    {
        var received = 0;
        var dispatcher = Flux.Create()
            .HandleSync<Read, int>(query => query.Value + 1)
            .SubscribeSync<Changed>(message => received = message.Value)
            .Build();

        var recorder = FluxRecorder.Wrap(dispatcher);
        Assert.Equal(8, await recorder.QueryAsync(new Read(7)));
        (await recorder.PublishAsync(new Changed(8))).ThrowIfFailed();

        recorder.AssertSequence(typeof(Read), typeof(Changed));
        recorder.AssertCount<Changed>(1);
        recorder.AssertPublished<Changed>(message => message.Value == 8);
        Assert.Equal(8, received);

        var isolated = FluxRecorder.Create();
        Assert.Empty((await isolated.PublishAsync(new Changed(3))).Results);
        isolated.AssertPublished<Changed>();
        Assert.Equal(8, received);
    }

    [Fact]
    public async Task BoundedRecordingKeepsFailedAndCanceledAttempts()
    {
        var recorder = FluxRecorder.Create(builder => builder.Handle<Read, int>(
            (_, _) => ValueTask.FromException<int>(new ArgumentException("Stub failure."))), capacity: 2);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await recorder.PublishAsync(new Changed(1));
        await Assert.ThrowsAsync<ArgumentException>(() => recorder.QueryAsync(new Read(2)).AsTask());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => recorder.QueryAsync(new Read(3), cancellation.Token).AsTask());

        var snapshot = recorder.Snapshot();
        recorder.AssertSequence(typeof(Read), typeof(Read));
        recorder.AssertCount<Read>(2);
        Assert.Throws<InvalidOperationException>(() => recorder.AssertPublished<Changed>());
        recorder.Clear();
        Assert.Empty(recorder.Snapshot());
        Assert.Equal(2, snapshot.Count);
    }

    private sealed record Read(int Value) : IQuery<int>;
    private sealed record Changed(int Value) : IEvent;
}
