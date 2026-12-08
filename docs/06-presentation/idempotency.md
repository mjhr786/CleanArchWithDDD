# Idempotency: making a retried POST safe

> Question this answers: *a client sends `POST .../submit`, the connection drops, and it does not know whether the order was submitted. What may it do?*
> Related: [ADR-0013](../08-decision-records/adr-0013-idempotency-keys-at-the-http-edge.md), [outbox-pattern.md](../05-infrastructure/outbox-pattern.md), [request-lifecycle.md](request-lifecycle.md).

## Context

HTTP clients retry: timeouts, mobile networks, impatient users, proxies. A retried `GET` is harmless. A retried `POST` may run twice.

Some of our operations protect themselves. Submitting twice fails the state machine (`InvalidStateTransition`, 409) and changes nothing. That is **safe but unhelpful**: the client's retry returns an *error* for an operation that actually succeeded, and the client cannot tell "my first request worked" from "someone else submitted it". Others do not protect themselves at all: `POST /orders` makes a **second order** every time.

The answer is an **`Idempotency-Key`** header: the client invents a unique key per *intended* operation and sends the same key on every retry. The server runs the operation once and answers every retry with the original response.

## Decision

- The header is **opt-in** and supported on `POST /orders` ([CreateOrder](../../src/Ordering.Api/Endpoints/Orders/CreateOrder.cs)) and `POST /orders/{id}/submit` ([SubmitOrder](../../src/Ordering.Api/Endpoints/Orders/SubmitOrder.cs)). No header, no change in behaviour.
- It is implemented as an **endpoint filter**, [IdempotencyFilter](../../src/Ordering.Api/Idempotency/IdempotencyFilter.cs), attached with one line (`AddEndpointFilter<IdempotencyFilter>()`). The endpoint code does not know it exists.
- The memory is a table, `IdempotencyKeys`, behind a port, [IIdempotencyStore](../../src/Ordering.Application/Abstractions/IIdempotencyStore.cs), implemented by [EfIdempotencyStore](../../src/Ordering.Infrastructure/Persistence/Idempotency/EfIdempotencyStore.cs) (row: [IdempotencyRecord](../../src/Ordering.Infrastructure/Persistence/Idempotency/IdempotencyRecord.cs); mapping: [IdempotencyRecordConfiguration](../../src/Ordering.Infrastructure/Persistence/Configurations/IdempotencyRecordConfiguration.cs)).
- **Fingerprint** of a request = SHA-256 of `METHOD path` plus the **bound request body** serialized canonically. Hashing the bound object (not raw bytes) means extra whitespace or a different property order in the client's JSON is still "the same request". The path carries the order id, so the same key for another order is a different request.

| Same key, and... | Result |
|---|---|
| first time | the request runs; its response is stored |
| same request, first one finished | **replay**: same status, body, `Content-Type` and `Location`, plus `Idempotency-Replayed: true`. The handler does **not** run, so no second outbox message. |
| same request, first one still running | **409** `IdempotencyRequestInProgress`, with `Retry-After: 1` |
| **different** request | **422** `IdempotencyKeyReuse`. Reusing a key for something else is a client bug; running the new request would be wrong and replaying the old answer would be misleading |
| key empty, longer than 200 characters or with control characters | **400** `InvalidIdempotencyKey` |

What is stored: `5xx` responses and `409` responses are **not** stored; the claim is released so a retry runs again. They are not final answers (the database may have been down; the 409 may be a [concurrency conflict](../05-infrastructure/optimistic-concurrency.md) that a retry resolves). Every other response, including `4xx` rejections, is final and is replayed.

## Sequence diagram

```mermaid
sequenceDiagram
    autonumber
    participant C1 as Client (request A)
    participant C2 as Client (retry or duplicate B)
    participant F as IdempotencyFilter
    participant S as IdempotencyKeys table
    participant E as SubmitOrder endpoint + handler

    Note over C1,E: 1. First request
    C1->>F: POST /orders/42/submit, Idempotency-Key: K
    F->>F: hash = SHA256(POST path + body)
    F->>S: INSERT (K, hash, CreatedOn)  [primary key = K]
    S-->>F: inserted (claim won)
    F->>E: next()
    E-->>F: 200 + order JSON
    F->>S: UPDATE K SET status, body, CompletedOn
    F-->>C1: 200 + order JSON

    Note over C2,E: 2. Replay (A finished earlier)
    C2->>F: POST /orders/42/submit, Idempotency-Key: K
    F->>S: INSERT (K, hash)
    S-->>F: unique violation
    F->>S: SELECT K
    S-->>F: row, hash equal, CompletedOn set
    F-->>C2: 200 + stored JSON, Idempotency-Replayed: true  (endpoint not called)

    Note over C1,C2: 3. Concurrent duplicate (B arrives while A is still running)
    C1->>F: A: POST submit, Key K
    F->>S: INSERT (K, hash)
    S-->>F: inserted (A wins the race)
    C2->>F: B: POST submit, Key K
    F->>S: INSERT (K, hash)
    S-->>F: unique violation (B loses)
    F->>S: SELECT K
    S-->>F: row, hash equal, not completed
    F-->>C2: 409 IdempotencyRequestInProgress, Retry-After: 1
    F->>E: A continues: next()
    E-->>F: 200
    F->>S: UPDATE K (completed)
    F-->>C1: 200
```

## The race condition, and why a unique constraint solves it

The obvious implementation is a **check, then act**:

```text
if (!store.Exists(key)) {      // A checks: no.   B checks: no.   <- both pass
    run();                      // A runs.         B runs.         <- the order is submitted twice
    store.Save(key, response);
}
```

Between the check and the write there is a gap, and two simultaneous requests fit in it. No amount of care closes that gap in application code; the only party that can serialize two writers is the **database**.

So the claim is a single `INSERT` whose primary key is the idempotency key (see [IdempotencyRecordConfiguration](../../src/Ordering.Infrastructure/Persistence/Configurations/IdempotencyRecordConfiguration.cs)). The database lets exactly one insert through; the other gets a unique-constraint violation, which `EfIdempotencyStore.BeginAsync` turns into "somebody else owns this key". There is no window: *deciding who wins is the insert itself*.

Two details make it portable and robust:

- The store does **not** parse a SQLite error code to recognise a duplicate. After any failed insert it **asks the table**: "does this key exist?". If yes, it was a duplicate; if not, the failure was something else (database down) and is thrown. That keeps SQLite-specific knowledge out of the store: nothing in it lives under `SqliteSpecific`, because nothing in it is SQLite-specific.
- The test [IdempotencyStoreTests](../../tests/Ordering.Infrastructure.IntegrationTests/IdempotencyStoreTests.cs) plays the second request from a second scope while the first claim is open and proves it gets `InProgress`. (A real two-thread race is not reproduced in a test: an in-memory SQLite connection is shared and not thread-safe, and the unique constraint is the database's guarantee, not ours.)

### What if the first request dies?

If the process crashes after claiming the key but before storing a response, the row stays "in progress" forever, and the client would be stuck behind a ghost. Two protections:

- An exception inside the request **releases** the claim ([IdempotencyFilter](../../src/Ordering.Api/Idempotency/IdempotencyFilter.cs), `catch` then `ReleaseAsync`).
- A claim older than `Idempotency:InProgressTimeout` (default 60 s, see [IdempotencyOptions](../../src/Ordering.Infrastructure/Persistence/Idempotency/IdempotencyOptions.cs)) counts as abandoned; the next request deletes exactly that claim and takes the key over. Test: `A_claim_that_never_completed_is_taken_over_after_the_timeout`.

## Alternatives considered

| Alternative | Why not |
|---|---|
| Rely on the domain only (second submit fails the state machine) | Correct but returns an error for a success; does nothing for `POST /orders`. We keep that as the **last line of defence**. |
| Check-then-act with a transaction | Under SQLite's default isolation, and under read-committed elsewhere, the gap remains. The constraint is the fix, not the transaction. |
| Store the key inside the command's own transaction (atomic with the order change) | The stronger design (see below); it needs the response to be known inside the save. |
| An in-memory cache of keys | Lost on restart, and wrong with two server instances. |
| `PUT` with a client-chosen id instead of `POST` | A good REST answer for creation; does not help `submit`. |

## Trade-offs

- **Two writes per request** (claim, then complete) in separate small transactions, **not** atomic with the order change. A crash between the order commit and `CompleteAsync` leaves a committed order with an unfinished key. The timeout takeover then re-runs the request, and the *domain* rejects the duplicate (a 409 the client sees on its retry). Correct data, slightly confusing answer. Putting the key row in the same transaction as the command removes that gap.
- Replays are **byte-identical snapshots**: if the order has changed since, the replay still shows the original answer. That is the contract of idempotency.
- Only the status, `Content-Type`, `Location` and body are replayed, not arbitrary headers.
- The body is kept as text in the table. For large responses you would store a reference.

## What would change in production

- **Key expiry:** a cleanup job deleting rows older than, say, 24 hours (clients retry within minutes, not weeks). Today rows live forever.
- **Per-user scoping:** the key must be unique **per caller** (`(UserId, Key)` as the primary key). Without authentication here, one global namespace lets caller X replay caller Y's response if they guess a key. Never ship that.
- **Atomic with the command:** write the idempotency row in the same transaction as the aggregate and the outbox row.
- **Response size limits** and an explicit allow-list of replayed headers.
- Metrics on replays and on `InProgress` conflicts.

## Common mistakes

- Generating the key on the **server** or on every attempt. The key identifies the *intent*: the client creates it once and reuses it on every retry.
- Using a key that is not unique across intents (for example the order id for both "submit" and "cancel"). Different requests with one key get 422.
- Treating the replay as a bug because the body is "old". It is the point.
- Storing 5xx responses. The client would then be told "your request failed" forever, even after the outage ended.
- Doing check-then-act in application code instead of letting a unique constraint decide.
- Forgetting the scoping by user in a real system (see above).

## Exercise for the reader

1. Run the three idempotency scenarios in [ordering.http](../../src/Ordering.Api/requests/ordering.http). Which response header tells you a body was replayed? Check the application log: how many `OrderSubmitted` outbox messages exist after the replay?
2. In `EfIdempotencyStore.BeginAsync`, replace the "ask the table after a failed insert" logic with "check first, then insert". Which test in [IdempotencyStoreTests](../../tests/Ordering.Infrastructure.IntegrationTests/IdempotencyStoreTests.cs) still passes? Explain why it still *cannot* prove the race is closed.
3. Move the `5xx`-not-stored rule out of the filter by storing everything. Which test in [IdempotencyTests](../../tests/Ordering.Api.IntegrationTests/IdempotencyTests.cs) fails, and what would a real client experience?

## Related documents

[ADR-0013](../08-decision-records/adr-0013-idempotency-keys-at-the-http-edge.md) · [The transactional outbox](../05-infrastructure/outbox-pattern.md) · [The life of one request: POST /api/v1/orders/{id}/submit](request-lifecycle.md) · [Optimistic concurrency](../05-infrastructure/optimistic-concurrency.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)
