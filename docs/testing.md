# Testing Flux applications

Use `Sunmeat.Flux.Testing` with synthetic test messages. The component is included in the Flux package and works with any test runner.

`FluxRecorder.Create(builder => ...)` builds an isolated dispatcher. Arrange results with `HandleSync`, failures with `ValueTask.FromException`, and cancellation with a caller token or a stub that observes it. Use `Wrap(IFlux)` to exercise your real registrations and pipeline. Both record attempts at the recorder boundary before forwarding. The initial stream call is lazy, so an entry is recorded per enumeration. Internal dispatches that bypass the recorder are outside its scope.

`AssertSequence` checks exact runtime types in recorded entry order. `AssertCount<T>` counts one exact runtime type. `AssertPublished<T>` accepts a predicate. A recorded publication proves that it was attempted. Inspect the real `PublicationReport` or a subscriber-owned result to verify execution.

The buffer retains message references and defaults to 1,024 entries. Overflow evicts the oldest entry. `Snapshot()` returns a stable copy and `Clear()` releases retained payloads. Concurrent attempts are ordered by entry into the recording lock. Handling and predicates execute outside the lock.

[Working test examples](../tests/Sunmeat.Flux.Tests/RecorderTests.cs)
