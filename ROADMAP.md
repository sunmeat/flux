# Roadmap

Flux targets local application messaging. The release scope is typed dispatch, bounded event publication, pipelines, Microsoft DI, streaming, source-generated registration, analyzers, structural diagnostics and test helpers.

## Extensions under consideration

Background execution, batch dispatch and transport adapters can be evaluated independently of the core.

## Durable delivery

Broker adapters and a transactional outbox/inbox require explicit persistence, acknowledgment, idempotency, ordering and retry semantics. Application-owned side effects remain outside local publication's transaction boundary. No broker adapter, scheduler or outbox is shipped.
