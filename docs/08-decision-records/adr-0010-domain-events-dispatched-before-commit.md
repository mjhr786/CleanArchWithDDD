# ADR-0010: Domain events are dispatched inside the save, before the commit

**Status:** Accepted. **Supersedes decisions 1 and 2 of [ADR-0009](adr-0009-domain-events-dispatched-after-commit.md)** (decisions 3 and 4 of ADR-0009, separate integration events and in-order handlers, still stand).

Related: [OrderingDbContext.cs](../../src/Ordering.Infrastructure/Persistence/OrderingDbContext.cs), [IUnitOfWork.cs](../../src/Ordering.Application/Abstractions/IUnitOfWork.cs), [UnitOfWorkCommandDecorator.cs](../../src/Ordering.Application/Messaging/Decorators/UnitOfWorkCommandDecorator.cs), [DomainEventDispatcher.cs](../../src/Ordering.Application/Messaging/DomainEventDispatcher.cs), [OutboxIntegrationEventPublisher.cs](../../src/Ordering.Infrastructure/Persistence/Outbox/OutboxIntegrationEventPublisher.cs), [outbox-pattern.md](../05-infrastructure/outbox-pattern.md).

## Context

ADR-0009 dispatched events **after** the commit and logged handler failures. It named its own weakness: a crash between commit and publish loses the integration event, and a failing handler leaves the order saved but unannounced. It also listed the cure: a transactional outbox, which needs the integration event to be written **in the same transaction as the aggregate**. A handler that runs after the commit cannot do that. Either the order of operations changes or the outbox is not a real outbox.

## Decision

1. **Domain events are dispatched inside `SaveChangesAsync`, before anything is written.** [`OrderingDbContext`](../../src/Ordering.Infrastructure/Persistence/OrderingDbContext.cs) collects the events of every tracked aggregate root, dispatches them through the Application's [`IDomainEventDispatcher`](../../src/Ordering.Application/Messaging/IDomainEventDispatcher.cs), then stamps/versions the entities, then performs **one** `SaveChanges`. Whatever the handlers added to the context (an outbox row) is part of that same save and therefore of the same transaction. Events are cleared from the aggregates only after the save succeeded.
2. **A handler failure aborts the command.** [`DomainEventDispatcher`](../../src/Ordering.Application/Messaging/DomainEventDispatcher.cs) no longer catches: an exception propagates, nothing has been written yet, so nothing needs rolling back, and the pipeline's logging decorator records a crash. The aggregate change and the handler's work succeed or fail together.
3. **The port changes shape.** `IUnitOfWork` loses `DequeueDomainEvents` and keeps one method, `Task<Result> CommitAsync(...)`; the unit-of-work decorator is now "run the handler, then commit" and no longer knows events exist. A failed commit result (for example `ConcurrencyConflict`) is returned as the command's failure.
4. **Rule for domain-event handlers:** they run inside the transaction, so they may only do things that roll back (write rows through the same context). They must **not** call a broker, send e-mail, or call another service. The only thing that leaves the process is the outbox processor, after the commit.
5. Synchronous `SaveChanges` is disabled (it would skip dispatch).

The Application unit tests keep their meaning with a [`FakeUnitOfWork`](../../tests/Ordering.Application.UnitTests/Support/Fakes.cs) that does what the real one does: dispatch inside `CommitAsync`, then commit ([UseCaseFlowTests](../../tests/Ordering.Application.UnitTests/Orders/UseCaseFlowTests.cs): the integration event is published *inside* the commit, not after it).

## Why

- **It is the only way the outbox can be atomic.** Order change and message row in one transaction is the entire value of the pattern.
- **Failure semantics become honest.** Before: "command succeeded, but the announcement may have silently failed". Now: either both happened or the caller gets an error and can retry the whole command.
- **No lost events.** The event is durable as soon as the order is.
- **Simpler pipeline.** The decorator no longer coordinates events; persistence owns the mechanics of persistence.

## Alternatives considered

- **Keep dispatch after the commit and add a second `SaveChanges` for the outbox.** Two transactions: the very gap we are closing.
- **Dispatch from the unit-of-work decorator, before `CommitAsync`.** Keeps the Application in charge, but then the decorator needs to know which aggregates are tracked (the `Dequeue` method we removed) and handlers' writes still need the port to save them. More surface for the same effect. Tests would still pass with the fake, which is a warning sign: the guarantee belongs to the component that owns the transaction.
- **EF `SaveChangesInterceptor`.** Equivalent, with the logic outside the DbContext class; the override is easier to read in a teaching repo and keeps the order of steps in one method.
- **Rethrow-or-swallow per handler policy.** Complexity without a use case.

## Trade-offs

- **Handlers must be safe to roll back** and cheap: they now add latency inside the transaction and lengthen the write lock.
- Events raised by a handler on *another* aggregate during dispatch are not re-dispatched (single pass). A real system loops until no new events appear.
- The persistence class now depends on an Application interface (`IDomainEventDispatcher`) and a clock port. Allowed by the dependency rule (inward), but the DbContext does more than "talk to the database".
- Testing the guarantee needs a real transaction, so it lives in [OutboxTests](../../tests/Ordering.Infrastructure.IntegrationTests/OutboxTests.cs) (SQLite in memory), not in the fast unit tests.

## What would change in production

- Loop dispatch until the tracked aggregates raise no new events, with a depth limit.
- Metrics on dispatch time per event type; a budget for handlers in the transaction.
- If some reaction truly must run after the commit (it cannot be undone and is not an integration message), model it as another outbox message rather than reintroducing after-commit dispatch.

## Common mistakes

- **Sending e-mail or calling a broker inside a domain-event handler.** The transaction may still roll back; the message is already out.
- **Calling `SaveChangesAsync` inside a handler.** That commits the order before the other handlers ran and splits the transaction.
- **Assuming events are cleared at dispatch.** They are cleared after a successful save, so a failed save leaves them on the (discarded) aggregates.
- **Forgetting that the sync overload skips all of this**; it now throws.

## Exercise for the reader

1. Write a handler for `OrderLineAdded` that throws. Call the `AddOrderLine` command through the real pipeline and describe what the database contains afterwards. Why is no explicit `ROLLBACK` needed?
2. Move the dispatch call *after* `base.SaveChangesAsync` in `OrderingDbContext` and run the tests. Which fail, and which of ADR-0009's problems has just returned?
3. Make the dispatcher loop until no new events appear. What test proves it terminates, and what is your depth limit?

## Related documents

[ADR-0009](adr-0009-domain-events-dispatched-after-commit.md) · [The transactional outbox](../05-infrastructure/outbox-pattern.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md) · [ADR index](README.md)
