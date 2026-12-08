# ADR-0013: Idempotency keys at the HTTP edge, settled by a unique constraint

**Status:** Accepted

Related: [idempotency.md](../06-presentation/idempotency.md), [IdempotencyFilter.cs](../../src/Ordering.Api/Idempotency/IdempotencyFilter.cs), [IIdempotencyStore.cs](../../src/Ordering.Application/Abstractions/IIdempotencyStore.cs), [EfIdempotencyStore.cs](../../src/Ordering.Infrastructure/Persistence/Idempotency/EfIdempotencyStore.cs), [IdempotencyTests.cs](../../tests/Ordering.Api.IntegrationTests/IdempotencyTests.cs), [IdempotencyStoreTests.cs](../../tests/Ordering.Infrastructure.IntegrationTests/IdempotencyStoreTests.cs).

## Context

Clients retry `POST`. `POST /orders` would create a second order; `POST .../submit` would fail the state machine with a 409 for something that had succeeded. The client needs the *original answer*. Two concurrent requests with the same key must not both run.

## Decision

- Support an optional **`Idempotency-Key`** header on `POST /orders` and `POST /orders/{id}/submit`.
- Implement it as an **endpoint filter** in the Api, with a **port** (`IIdempotencyStore`, defined in Application) and an **EF adapter** in Infrastructure writing the `IdempotencyKeys` table.
- The key is the **primary key**: a claim is a single `INSERT`; the unique constraint decides the winner of a race. After a failed insert the store *asks the table* whether the key exists, instead of recognising a provider error code, so nothing in it is SQLite-specific.
- A request is fingerprinted by `METHOD path` plus the **bound request contracts** (canonical JSON), SHA-256. Same key + different fingerprint = **422** `IdempotencyKeyReuse`. Same key + first still running = **409** `IdempotencyRequestInProgress` (+ `Retry-After`).
- Stored and replayed: status, content type, `Location`, body (with `Idempotency-Replayed: true`). **Not stored:** `5xx` and `409` (not final); an exception releases the claim. A claim older than `Idempotency:InProgressTimeout` is taken over.

## Why

- A **filter** is opt-in per endpoint, runs after parameter binding (so it can hash the bound contract, not raw bytes), and leaves endpoint code untouched.
- The **port lives in Application** because Infrastructure may not depend on the Api; the caller is the Api, but the *adapter* must be reachable through an inward-pointing interface.
- A **unique constraint** is the only race-free way to pick one winner among simultaneous requests. A check-then-insert has a gap by construction.
- Asking the table avoids provider-specific exception codes and works the same on every relational database.

## Alternatives considered

| Alternative | Why not |
|---|---|
| Rely on the domain's own idempotence (second submit is rejected) | Does not help `POST /orders`; returns an error for a success. Kept as the last line of defence. |
| Middleware for all POSTs | Cannot see bound contracts; applies where it was not designed. |
| Check, then insert, inside a transaction | The gap remains under common isolation levels. |
| In-memory dictionary | Lost on restart; wrong with two instances. |
| Idempotency row in the same transaction as the command | Better (atomic) but the response is not known inside the save; recorded as the production upgrade. |
| Parse `SqliteException.SqliteErrorCode == 19` to detect duplicates | Puts SQLite knowledge into a generic adapter. |

## Trade-offs

- Claim, command and completion are three separate transactions. A crash between commit and completion leaves a committed order and an unfinished key; the timeout takeover re-runs the request and the **domain** rejects the duplicate (the client sees a 409). Correct data, slightly confusing answer.
- Keys are global and never expire in this implementation.
- Replays are snapshots.

## What would change in production

- Per-caller scoping: primary key `(UserId, Key)`.
- Retention: delete keys after about 24 hours with a scheduled job.
- Write the idempotency row in the command's own transaction.
- Metrics (replays, in-progress conflicts), response-size limit, replayed-header allow-list.

## Common mistakes

- Generating a new key for every retry (defeats the feature) or one key for several different operations (422).
- Detecting duplicates with `SELECT` first and `INSERT` second.
- Storing server errors as final answers.
- Forgetting that replay returns the *old* body.

## Exercise for the reader

Per-user scoping is missing. Which three places must change to make the key `(userId, key)`: the entity, its configuration, and what else? Write the failing integration test first: two different callers use the same key for different orders, and neither may see the other's response.

## Related documents

[Idempotency: making a retried POST safe](../06-presentation/idempotency.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md) · [ADR index](README.md)
