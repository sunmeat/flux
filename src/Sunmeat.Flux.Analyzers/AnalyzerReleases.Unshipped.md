# Unshipped

## New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
FLUX001 | Sunmeat.Flux | Error | Multiple handlers in a closed request registry.
FLUX002 | Sunmeat.Flux | Warning | Missing handler in a closed request registry.
FLUX003 | Sunmeat.Flux | Warning | Unsupported handler shape in a direct registration.
FLUX004 | Sunmeat.Flux | Error | Message has conflicting request/response contracts.
FLUX005 | Sunmeat.Flux | Warning | Handler does not forward cancellation.
FLUX006 | Sunmeat.Flux | Warning | Handler type is generic, inaccessible, or not constructible.
FLUX007 | Sunmeat.Flux | Error | Generated handler registrations are repeated.
FLUX008 | Sunmeat.Flux | Warning | Dispatch awaitable is not observed.
FLUX009 | Sunmeat.Flux | Warning | Singleton handler captures a known scoped dependency.
FLUX010 | Sunmeat.Flux | Warning | Handler directly dispatches its own message type.
