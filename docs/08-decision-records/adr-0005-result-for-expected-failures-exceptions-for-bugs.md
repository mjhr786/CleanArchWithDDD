# ADR-0005: `Result` for expected business failures, exceptions for programming errors

**Status:** Accepted

Related: [result-vs-exceptions.md](../03-domain-layer/result-vs-exceptions.md) (the full explanation with examples), [Result.cs](../../src/Ordering.Domain/Results/Result.cs), [Error.cs](../../src/Ordering.Domain/Results/Error.cs), [OrderErrors.cs](../../src/Ordering.Domain/Orders/OrderErrors.cs).

## Context

The aggregate rejects many requests for business reasons (see the "Violation" column in [aggregates-and-invariants.md](../01-strategic-design/aggregates-and-invariants.md)). We need one consistent way to report them, distinct from bugs.

## Decision

- Expected failures return `Result` / `Result<T>` carrying an [`Error`](../../src/Ordering.Domain/Results/Error.cs) (`Code`, `Description`).
- Programming errors (null arguments, empty ids, impossible enum values, misuse of `Result.Value`, cross-currency `Money` arithmetic, invalid configuration) **throw**.
- `Error.Code` equals the name used in the strategy doc; tests assert on the code.
- We write the ~60 lines ourselves rather than adding a library.

## Why

The method signature tells callers what can go wrong; failures are routine values, bugs fail loudly; the API layer can map codes to HTTP statuses mechanically; and domain tests read like rule statements.

## Alternatives considered

- **Exceptions for everything**: hidden control flow, try/catch at every call site, exception cost on normal paths.
- **`bool TryX(out Error)`**: poor fit for async and composition.
- **FluentResults / ErrorOr / OneOf**: not on the allowed dependency list; extra concepts to learn.
- **Notification pattern (collect many errors)**: useful for forms, but aggregates fail fast on the first broken rule, which is simpler and sufficient here.

## Trade-offs

- It is possible to ignore a returned `Result`. We rely on tests and review (a production codebase would add an analyzer).
- Only the first violated rule is reported, so a client may need several round trips.
- No `Bind`/`Map` combinators: explicit `if (r.IsFailure) return r;` is verbose but visible.

## What would change in production

- An analyzer or convention to force handling of returned results.
- Multi-error results for input validation at the API boundary (the Application layer may validate *shape* and collect many problems; the Domain still fails fast on invariants).
- Error codes published as part of the API contract, with localisation of descriptions.

## Common mistakes

- Using exceptions for rules ("order is empty") and catching `Exception` upstream.
- Returning `Result` for null arguments.
- Changing state before the last check, then returning a failure.
- Vague errors without stable codes.

## Related documents

[Result vs exceptions](../03-domain-layer/result-vs-exceptions.md) · [Aggregates and invariants](../01-strategic-design/aggregates-and-invariants.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md) · [ADR index](README.md)
