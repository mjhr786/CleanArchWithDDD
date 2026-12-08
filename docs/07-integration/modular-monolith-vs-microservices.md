# Modular monolith versus microservices

We built **two contexts that behave like two services but deploy as one**. This document says what that gives and costs, and how to take the next step.

## What we have

- One process ([Ordering.Api](../../src/Ordering.Api/Program.cs) hosts Ordering *and* Inventory), one deployment, one set of logs.
- Separate projects per layer per context, separate databases, no references between the contexts, messages in a contracts project ([bounded-context-integration.md](bounded-context-integration.md)).
- An asynchronous bus and an outbox/inbox, so the **runtime behaviour** is already the distributed one: eventual consistency, duplicates, reordering, timeouts ([saga-and-eventual-consistency.md](saga-and-eventual-consistency.md)).

## Trade-offs

| | Modular monolith (here) | Microservices |
|---|---|---|
| Deploy | one unit, one pipeline | N units, N pipelines, versioning between them |
| Calls between contexts | in-process bus, microseconds | network: latency, timeouts, partial failure |
| Refactoring across contexts | compiler helps (but the architecture tests forbid shortcuts) | contracts versioned, coordinated releases |
| Scaling | all or nothing | scale the hot service only |
| Fault isolation | a crash takes everything down | a failing service degrades, doesn't always stop others |
| Team autonomy | shared repo, shared release | independent teams and cadence |
| Operations cost | low | high (service discovery, tracing, brokers, per-service databases) |
| Consistency | still eventual between contexts, by design | eventual, always |

The honest summary: **start modular, extract when a concrete pressure (scale, team, release cadence, fault isolation) justifies the operations bill.** A monolith without boundaries cannot be extracted; a monolith with boundaries *can*, which is what the architecture tests protect.

## What the structure already gives for extraction

- No project references between contexts (enforced), so there is nothing to untangle.
- All inter-context communication goes through `IIntegrationEventBus` and records; replacing the in-memory bus is a composition-root change.
- Each context owns its database; no query crosses.
- Idempotent consumers and the outbox already assume the network misbehaves.
- Configuration is already per context.

## Extraction checklist (Inventory → its own service)

1. **Freeze the contract.** Version the events in `Shared.Contracts` (`.v1`), add contract tests, and publish them as a package (or split to *Inventory.Contracts*, see [ADR-0015](../08-decision-records/adr-0015-one-shared-contracts-project.md)).
2. **Add a real broker adapter** implementing `IIntegrationEventBus`/subscriptions; keep the in-memory one for tests. Choose delivery guarantees (at least once, per-key ordering by order id).
3. **Create a host project** (*Inventory.Host*) with its own `Program.cs`: it calls `AddInventoryApplication` and `AddInventoryInfrastructure` and the broker subscriptions. Move the Inventory configuration section there.
4. **Move the database** to the service's own server; run its migrations there; point its connection string at it. No data in Ordering's database belongs to Inventory (it never did).
5. **Remove the references** from `Ordering.Api` to `Inventory.*`; keep only the contracts and the broker adapter.
6. **Make the outbox processors multi-instance safe** (`SKIP LOCKED`/leases), and add an inbox cleanup job.
7. **Add observability across the boundary:** propagate `CorrelationId` into trace context (it is already in every message), dashboards for outbox lag, consumer lag and dead letters.
8. **Add HTTP/gRPC endpoints** for Inventory *queries* only if a read needs them; never share tables.
9. **Run both versions side by side** (strangler): publish to both, compare, switch.
10. **Re-run the saga tests against the broker** (duplicates, reordering, crash, timeout): the cases are already written.

## What we deliberately did not simulate

Network latency and loss, schema evolution under two live versions, authentication between services, a durable broker (our in-memory bus loses queued messages on restart; the outbox protects only the sending side).

## Common mistakes

- Extracting first and finding the boundaries afterwards: you get a distributed monolith with all the costs.
- Splitting by technical layer ("an API service, a data service").
- Sharing the database "temporarily" between extracted services.
- Treating a synchronous HTTP call between services as equivalent to the old method call: it now has timeouts and failure modes the code never handled.
- Skipping idempotency because "the broker is reliable": reliable brokers deliver at least once.

## Exercise for the reader

Write the failing scenario for step 2 on paper: the broker delivers `OrderSubmitted` to two Inventory instances at once. Which two mechanisms in the code you just read prevent a double reservation, and in which order do they act?

## Related documents

[Bounded-context integration: Ordering talks to Inventory](bounded-context-integration.md) · [Saga and eventual consistency: submitting an order](saga-and-eventual-consistency.md) · [ADR-0015](../08-decision-records/adr-0015-one-shared-contracts-project.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)
