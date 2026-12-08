# ADR-0014: Multi-SKU reservation is all-or-nothing in one transaction (StockReservation aggregate)

**Status:** Accepted.

Related: [StockReservation.cs](../../src/Inventory.Domain/Reservations/StockReservation.cs), [StockReservationService.cs](../../src/Inventory.Domain/Reservations/StockReservationService.cs), [StockItem.cs](../../src/Inventory.Domain/Stock/StockItem.cs), [ReserveStockForOrder.cs](../../src/Inventory.Application/Stock/Commands/ReserveStockForOrder.cs), [ConcurrencyRetryCommandDecorator.cs](../../src/Inventory.Application/Messaging/Decorators/ConcurrencyRetryCommandDecorator.cs), [FulfillmentFlowTests.cs](../../tests/Integration.Tests/FulfillmentFlowTests.cs), [InventoryConcurrencyTests.cs](../../tests/Integration.Tests/InventoryConcurrencyTests.cs).

## Context

An order has several lines; each line is a different SKU; each SKU is its own `StockItem` aggregate (its own consistency boundary, identified by `Sku`). The business rule is "reserve all of it or none of it". The aggregate rule from [aggregates-and-consistency-boundaries.md](../03-domain-layer/aggregates-and-consistency-boundaries.md) is "one aggregate per transaction". The two collide.

## Decision

**Option (a):** a `StockReservation` aggregate per order (its id *is* the order id) records the outcome, and the handler updates **all affected `StockItem`s and the `StockReservation` in the same database transaction**. This is a *documented, deliberate exception* to "one aggregate per transaction", confined to one Domain service ([`StockReservationService`](../../src/Inventory.Domain/Reservations/StockReservationService.cs)) and one command.

- The service makes **two passes**: first it checks every line against the loaded items; only if all lines fit does it reserve. A failing line therefore changes nothing (INV-INV-05).
- A failed reservation is stored too (status `Failed`, with reason and SKU) and is a **successful command**: the answer "no" is announced to Ordering as `StockReservationFailed`.
- One reservation per order (INV-INV-07), so a redelivered request returns the first answer.
- Each `StockItem` carries its own `Version` token, so two orders racing for the same SKU cannot both win. The loser gets a concurrency conflict; the explicit retry decorator re-runs the handler on fresh data; on the second run the stock is gone and the outcome is a clean `Failed`.

## Why

- The invariant "all lines or none" is a business rule that would otherwise be visible to other readers half-done. One transaction removes every intermediate state.
- The check and the change use the same loaded data, so there is no window between "is there enough?" and "take it".
- It is simple to read and simple to test (`Two_orders_competing_for_the_last_unit_end_with_exactly_one_confirmed_and_one_cancelled`).

## Alternatives considered

**(b) Reserve each SKU independently, compensate with releases if one fails.** Each step is a normal one-aggregate transaction, and it scales to stores where SKUs live in different databases. But between steps a half-reserved order is visible, other orders can be refused stock that is about to be given back, and the compensation itself can fail and needs its own retry and its own saga. It is the right shape when the aggregates cannot share a transaction; here they can (one database).

**One giant `Inventory` aggregate.** Correct and hopeless: every order would conflict with every other.

## Trade-offs

- A transaction touching N rows: conflicts are more likely when orders share hot SKUs, and the retry decorator spends attempts. We cap retries ([`ConcurrencyRetryOptions`](../../src/Inventory.Application/Messaging/Decorators/ConcurrencyRetryCommandDecorator.cs), default 3) and fail with `ConcurrencyRetriesExhausted` rather than loop forever.
- The exception to the one-aggregate rule is a smell to keep small: it lives in a single domain service, nowhere else.
- This design only works while all SKUs live in **one database**. Moving stock into per-warehouse stores means option (b).

## Common mistakes

- Loading items one at a time inside the loop and reserving as you go: the first lines are already changed when the third fails.
- Treating "not enough stock" as an exception or as a command failure that rolls back: the *rejection must be stored*, or the redelivered request would be evaluated again against different stock and give a different answer.
- Retrying on a business failure. Only a concurrency conflict is retried ([`A_business_failure_is_never_retried`](../../tests/Integration.Tests/InventoryConcurrencyTests.cs)).

## What would change in production

- **High contention (flash sale on one SKU):** optimistic retries collapse into a retry storm. Real systems serialise per hot SKU (a queue or partition per SKU, so one worker updates a counter), use an atomic conditional update (`UPDATE ... SET reserved = reserved + n WHERE on_hand - reserved >= n`, which is race-free without a version check), or pre-allocate stock in buckets. The aggregate stays the same; only how conflicts are avoided changes.
- Reservations **expire** (a hold of N minutes, released by a job) so abandoned carts do not lock stock forever. We release only on cancel/failure/timeout of the order.
- Multi-warehouse allocation means option (b) with a saga of its own.

## Exercise for the reader

Switch to option (b): reserve each line in its own command, publish a `LineReserved` event and release the earlier lines when one fails. Which of the integration tests now needs a *wait* between steps, and what new state do you need to store so the compensation survives a crash?

## Related documents

[Aggregates and consistency boundaries](../03-domain-layer/aggregates-and-consistency-boundaries.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md) · [ADR index](README.md)
