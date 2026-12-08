# Use cases and handlers

> Question this answers: *what is a handler for, what belongs in it, and what must stay in the domain?*
> Builds on [aggregates-and-consistency-boundaries.md](../03-domain-layer/aggregates-and-consistency-boundaries.md) (the rules live in `Order`) and [clean-architecture-overview.md](../02-architecture/clean-architecture-overview.md) (the Application layer wraps the Domain).

## Context

The Domain knows the rules ("a submitted order cannot be edited") but nothing about the world: it cannot load an order from a database, ask the catalog for a price, read the clock, save, or tell Inventory. Something has to **coordinate** all that around a single business action. That "something" is the **use case**, and in our code each use case is one command (or query) plus one handler, in one file under [Orders/Commands](../../src/Ordering.Application/Orders/Commands/) or [Orders/Queries](../../src/Ordering.Application/Orders/Queries/).

## Decision

1. **One command = one use case = one handler.** `SubmitOrderCommand` is handled by [`SubmitOrderCommandHandler`](../../src/Ordering.Application/Orders/Commands/SubmitOrder.cs). The nine commands are `CreateDraftOrder`, `AddOrderLine`, `ChangeOrderLineQuantity`, `RemoveOrderLine`, `SetOrderShippingAddress` (not in the first list, but required: without it INV-ORD-10 makes `Submit` impossible), `SubmitOrder`, `ConfirmOrder`, `ShipOrder`, `CancelOrder`.
2. **A handler orchestrates; it does not decide.** The recipe is always the same:
   1. load the aggregate through its repository port (or return `OrderNotFound`),
   2. translate primitives from the command into domain types (`Quantity.Create`, `ShippingAddress.Create`),
   3. fetch anything the domain needs from outside through a **port** (price from `ICatalogPriceProvider`, limit from `IOrderLimitsProvider`, time from `IClock`) and pass it **as an argument** ([ADR-0004](../08-decision-records/adr-0004-outside-values-enter-as-arguments.md)),
   4. make **one** call on the aggregate and return its `Result` (failures pass through unchanged, [ADR-0005](../08-decision-records/adr-0005-result-for-expected-failures-exceptions-for-bugs.md)).
3. **Handlers never save and never publish.** Saving and event dispatch are cross-cutting, so they happen in a decorator, once per command ([UnitOfWorkCommandDecorator](../../src/Ordering.Application/Messaging/Decorators/UnitOfWorkCommandDecorator.cs)).
4. **Cross-cutting behaviour is a decorator pipeline**, wired in one place, [`Pipelines`](../../src/Ordering.Application/Messaging/Pipelines.cs):

   ```text
   Logging( Validation( UnitOfWork( handler ) ) )          // commands
   Logging( Validation( handler ) )                        // queries: nothing to commit
   ```

   The mechanism (dispatcher and decorators) is in [ADR-0007](../08-decision-records/adr-0007-explicit-dispatcher-and-decorator-pipeline.md).

### What belongs where

| Question | Owner | Example in this repo |
|---|---|---|
| Is the **request well-formed**? (ids not empty, text not absurdly long, page in range) | Validator, run by the validation decorator | [`AddOrderLineCommandValidator`](../../src/Ordering.Application/Orders/Commands/AddOrderLine.cs) |
| Does the thing the request **points at exist**? | Handler | `OrderNotFound`, `ProductNotFound` |
| What is the **price** of this product right now? | Port, called by the handler | `ICatalogPriceProvider` |
| What **time** is it? What is the **limit**? | Port, called by the handler, passed to the aggregate | `IClock`, `IOrderLimitsProvider` |
| May this order be **submitted**? Is it empty? Over the limit? | **Aggregate** | `Order.Submit` |
| Make it **permanent** | Unit-of-work decorator | `IUnitOfWork.CommitAsync` |
| Tell other contexts | Domain-event handler, inside the save; delivered later by the outbox ([ADR-0010](../08-decision-records/adr-0010-domain-events-dispatched-before-commit.md)) | [`OrderSubmittedEventHandler`](../../src/Ordering.Application/Orders/EventHandlers/OrderSubmittedEventHandler.cs) |
| Log it | Logging decorator | [`LoggingCommandDecorator`](../../src/Ordering.Application/Messaging/Decorators/LoggingDecorators.cs) |

A quick test for any line you are about to write in a handler: *if a second entry point (a background job, an import, an admin tool) called the aggregate directly, would this line still run?* If the answer is no and it is a business rule, it is in the wrong place.

## The fat-handler anti-example

This is what the same use case looks like when the handler decides. It is **not code in this repo**; it is the shape we are avoiding:

```csharp
// ANTI-EXAMPLE: a "fat" handler. Everything works, and the design is wrong.
public async Task<IActionResult> Handle(SubmitOrderCommand cmd)
{
    var order = await _db.Orders.Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == cmd.OrderId);
    if (order is null) return NotFound();

    if (order.Status != "Draft") return Conflict("Only drafts can be submitted");     // rule 1
    if (order.Lines.Count == 0) return BadRequest("Order is empty");                   // rule 2
    if (order.ShippingAddress is null) return BadRequest("Address required");          // rule 3
    var total = order.Lines.Sum(l => l.UnitPrice * l.Quantity);
    if (total > _config.MaxOrderTotal) return BadRequest("Too expensive");             // rule 4

    order.Status = "Submitted";                                                        // state changed from outside
    await _db.SaveChangesAsync();
    await _bus.Publish(new OrderSubmitted { OrderId = order.Id });                     // forgot: dispatch only if saved? retry? twice?
    return Ok();
}
```

Why it is wrong, concretely:

- **The rules are not in the order, so they are only enforced here.** `ConfirmOrderHandler`, a nightly import job, and a support tool each have to remember rules 1 to 4. The first one that forgets creates an order that violates INV-ORD-01 and nothing stops it. This is exactly the bug walked through in [anemic-vs-rich-domain-model.md](../03-domain-layer/anemic-vs-rich-domain-model.md).
- **It cannot be tested without a database and a bus.** Our real `Submit` rules are tested in microseconds by [`Invariants_01_to_05`](../../tests/Ordering.Domain.UnitTests/Orders/Invariants/Invariants_01_to_05.cs) with no fakes at all.
- **It mixes five responsibilities** (loading, rules, persistence, messaging, HTTP status codes), so any change to one risks the others. Note the HTTP types: the handler now cannot be reused from a message consumer.
- **The save/publish order is accidental.** If `Publish` throws, the order is submitted but nobody knows; if the two were swapped, Inventory could reserve stock for an order that failed to save.

The thin version in this repo is [`SubmitOrderCommandHandler`](../../src/Ordering.Application/Orders/Commands/SubmitOrder.cs): load, `order.Submit(limits.Current, clock.UtcNow)`, return. Its tests ([`CommandHandlerTests`](../../tests/Ordering.Application.UnitTests/Orders/CommandHandlerTests.cs)) need only a few lines each because there is almost nothing in it to get wrong.

## The order of decorators is behaviour

The three decorators are independent classes; what changes the system's behaviour is **the order** in [`Pipelines.ForCommands`](../../src/Ordering.Application/Messaging/Pipelines.cs). The first factory in the list is the outermost wrapper: the request travels inwards, the result travels back out.

```mermaid
flowchart LR
    R([request]) --> L["Logging<br/>(outermost)"] --> V["Validation"] --> U["UnitOfWork"] --> H["Handler"]
    H -. result .-> U -. result .-> V -. result .-> L -. result .-> O([caller])
```

[`DecoratorOrderTests`](../../tests/Ordering.Application.UnitTests/Messaging/DecoratorOrderTests.cs) wires the same three decorators in different orders and asserts what changes:

| Order | What happens | Test |
|---|---|---|
| **Logging, Validation, UnitOfWork** (ours) | A request rejected by validation is logged as a warning with `ValidationFailed`; neither handler nor unit of work runs. | `Logging_outermost_sees_requests_that_validation_rejected` |
| Validation, **Logging**, UnitOfWork | Rejected requests never reach the logger: they are **invisible** in the logs. | `Logging_inside_validation_never_hears_about_rejected_requests` |
| **Logging, Validation, UnitOfWork** and the commit throws | The logger records `ERROR ... crashed`. | `Logging_outermost_records_a_failed_commit_as_a_crash` |
| UnitOfWork, **Logging** | The handler succeeded, then the commit threw outside the logger: the log says `succeeded` for a request that failed. **The log lies.** | `Logging_inside_the_unit_of_work_reports_success_for_a_request_whose_commit_failed` |

Rules of thumb that follow:

1. **Logging outermost**, so it observes everything that happens, including failures of the decorators inside it.
2. **Validation before unit of work**, so a malformed request never reaches code that loads or saves anything.
3. **Unit of work innermost**, so it wraps exactly the handler: commit right after the use case (the adapter dispatches the domain events inside that commit).

## Why

- **One reason to change per class.** Add caching or authorization later by adding one decorator; no handler changes.
- **The business rule has one home** (the aggregate), so every entry point gets it for free.
- **Handlers stay readable as documentation.** Open any file in [Orders/Commands](../../src/Ordering.Application/Orders/Commands/) and the use case is ten lines.

## Alternatives considered

- **Domain logic in handlers (transaction script).** Perfectly reasonable for CRUD; wrong for a domain with invariants, as the anti-example shows.
- **Application services with many methods (`OrderService.Submit/Confirm/Ship...`).** The classic layout. Works, but the class grows without bound, its constructor takes every dependency of every use case, and cross-cutting behaviour needs per-method boilerplate. One handler per use case keeps each file small.
- **Cross-cutting code inside each handler (`try/catch`, `SaveChanges`, log lines).** Repeated nine times, forgotten on the tenth.
- **MediatR pipeline behaviours.** Same idea, excluded by [CLAUDE.md](../../CLAUDE.md) (licensing, hidden magic). Writing our own shows how little magic there is.

## Trade-offs

- More types (command, validator, handler per use case) than one service method.
- The pipeline order is a convention guarded by tests, not by the compiler: swapping two lines in `Pipelines` compiles fine.
- A handler that only forwards to one aggregate method can look like pointless ceremony. It earns its place by being the single place that knows about ports.

## Common mistakes

- **Putting a business rule in a handler** ("if status is not Draft..."). It belongs in the aggregate.
- **Calling `SaveChanges` or publishing events from a handler.** Breaks "one command, one atomic commit" and the after-commit guarantee.
- **Letting the client send the price.** The handler asks the catalog; clients lie, and prices change.
- **Catching exceptions in a handler to turn them into results.** Expected failures are already `Result`s; an exception is a bug or an outage and should reach the logging decorator.
- **Returning domain objects from a handler** (an `Order`). Return ids, `Unit`, or DTOs; an architecture test checks the public contract ([RuleSelfTests](../../tests/Ordering.Architecture.Tests/RuleSelfTests.cs)).
- **Adding a decorator without deciding its position**, then discovering in production that it does not see failures.

## Exercise for the reader

1. Add an **authorization** decorator that rejects a command when the acting customer is not the order's customer. Where in the list does it go: before or after validation? Write the test that proves your answer using [`TraceDecoratorFactory`](../../tests/Ordering.Application.UnitTests/Messaging/MessagingTestDoubles.cs).
2. `ConfirmOrderCommandHandler` and `ShipOrderCommandHandler` are nearly identical. Resist the urge to merge them into a generic handler, then write down what you would lose (hint: each command is a distinct *business intention* with its own validator and, later, its own permissions).
3. Implement the fat handler above in a scratch file and write the test for "empty order". Count the fakes you need, then compare with `SubmitOrder_on_an_empty_draft_returns_EmptyOrder_and_raises_no_event`.

## Related documents

[Aggregates and consistency boundaries](../03-domain-layer/aggregates-and-consistency-boundaries.md) · [Clean Architecture overview](../02-architecture/clean-architecture-overview.md) · [ADR-0004](../08-decision-records/adr-0004-outside-values-enter-as-arguments.md) · [ADR-0005](../08-decision-records/adr-0005-result-for-expected-failures-exceptions-for-bugs.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)
