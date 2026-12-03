# Copilot instructions

- Treat `AGENTS.md` and `docs/architecture.md` as the project conventions and architectural source of truth.
- Keep the core `Sunmeat.Flux` package free of required DI, transport, logging, telemetry, and paid-service dependencies.
- Keep code, comments, exceptions, and commit messages in English; keep documentation available in English and Ukrainian.
- Use nullable reference types, deterministic builds, and centrally managed package versions. Do not lower compiler or analyzer safety to make a change pass.
- Prefer typed dispatch and allocation-conscious async APIs. Add benchmark evidence before making performance claims.
- Preserve explicit cancellation and error behavior. Do not add success-shaped fallbacks or silent event/handler failure handling.
- Add focused tests for behavioral changes; run the solution build and tests and update `PROGRESS.md` before each stage commit.
- Never publish to NuGet without the user's explicit permission.
