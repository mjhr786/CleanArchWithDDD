# Design review: the modular-monolith phase (Ordering + Inventory)

**Date:** 2026-12-08. **Scope:** everything under `src/` as of the last pushed commit (9,655 lines of production C#, two bounded contexts, two shared projects, the Api). **Stance:** skeptical principal architect. **Status:** findings only. *No code was changed for this review.*

## How this review was done (and its limits)

- I **read** the Domain, Application and Infrastructure code of both contexts, the Api endpoints and the composition code, and compared the two contexts file by file with `diff` after normalising the context names.
- I **did not run** anything for this review, and I did not write reproduction tests. Findings marked *by reading* are arguments from the code, not demonstrated failures. The build and the 552 tests were green when the phase was closed; this review is about design, not about red tests.
- Severity means "how much it will cost to leave it": **High** = a rule or a guarantee can break, or the cost grows with every feature; **Medium** = a second source of truth or a leaked layer; **Low** = smell or ceremony.
- Where a finding is a *known and documented trade-off*, I say so, and I still say whether I would accept it.

## Summary

| ID | Severity | Category | Finding |
|---|---|---|---|
| [R-01](#r-01-high-the-saga-re-derives-the-orders-life-cycle-outside-the-order) | High | Domain logic in Application | The saga re-derives the Order's life cycle outside the Order |
| [R-02](#r-02-high-events-raised-by-handlers-during-the-save-are-silently-dropped-by-reading) | High | Leaked abstraction / latent bug | Events raised by handlers during the save are silently dropped |
| [R-03](#r-03-high-stockitemreserverelease-are-public-so-a-documented-invariant-holds-only-by-convention) | High | DDD violation | `StockItem.Reserve`/`Release` are public, so INV-INV-06 holds only by convention |
| [R-04](#r-04-high-728-lines-are-copied-byte-for-byte-between-the-two-contexts) | High | Over-engineering (duplication) | 728 lines are copy-pasted byte for byte between the two contexts |
| [R-05](#r-05-medium-only-inventory-retries-concurrency-conflicts) | Medium | Inconsistency (a result of R-04) | Only Inventory retries concurrency conflicts |
| [R-06](#r-06-medium-the-read-side-re-implements-money-rounding-and-the-order-total) | Medium | Second source of truth | The read side re-implements Money rounding and the order total |
| [R-07](#r-07-medium-orderlimits-compares-bare-decimals-and-order-unwraps-money-to-compare-them) | Medium | Primitive obsession | `OrderLimits` compares bare decimals with no currency |
| [R-08](#r-08-medium-wire-contracts-flow-into-application-commands-and-the-process-manager) | Medium | Leaked abstraction | Wire contracts flow into Application commands and the process manager |
| [R-09](#r-09-medium-several-aggregates-per-transaction-with-no-upper-bound) | Medium | Transaction scope | Several aggregates per transaction, unbounded by anything |
| [R-10](#r-10-medium-the-dbcontext-calls-application-services-and-hosts-an-http-concern) | Medium | Leaked abstraction | The DbContext calls Application services and hosts an HTTP concern |
| [R-11](#r-11-medium-a-vertical-slice-nothing-calls-customer-pricing-policy-specifications) | Medium | Over-engineering / anemic smell | A vertical slice with no caller: Customer, pricing policy, specifications |
| [R-12](#r-12-low-seven-of-nine-ordering-domain-events-have-no-consumer) | Low | Over-engineering | Seven of nine Ordering domain events have no consumer |
| [R-13](#r-13-medium-two-writers-for-one-transition-the-manual-confirm-endpoint-and-the-saga) | Medium | DDD violation | Two writers for one transition: the manual Confirm endpoint vs the saga |
| [R-14](#r-14-low-validators-repeat-rules-that-value-objects-own) | Low | Application duplicates domain rules | Validators repeat rules that value objects own |
| [R-15](#r-15-low-inventory-smells) | Low | Smell | Inventory: a default switch arm, a duplicated status check, string statuses |
| [R-16](#r-16-low-replenish-returns-a-result-that-can-never-fail) | Low | Result theatre | `Replenish` returns a `Result` that can never fail |
| [R-17](#r-17-low-a-persisted-aggregate-is-defined-in-the-application-layer) | Low | Placement | A persisted aggregate is defined in the Application layer |

**Aggregates too large:** none found (see [the section below](#aggregates-too-large-none-found-the-opposite-risk-is-real)).
**Anemic models:** `Order` and the Inventory aggregates are rich; `Customer` is the one anemic class, and it has no caller ([R-11](#r-11-medium-a-vertical-slice-nothing-calls-customer-pricing-policy-specifications)).

---

## R-01 (High): the saga re-derives the Order's life cycle outside the Order

**Where:** [OrderFulfillmentProcess.cs:90-113](../../src/Ordering.Application/Fulfillment/OrderFulfillmentProcess.cs#L90-L113) (a `switch` on `order.Status`) and [OrderFulfillmentProcess.cs:176-192](../../src/Ordering.Application/Fulfillment/OrderFulfillmentProcess.cs#L176-L192) (`order.Status != OrderStatus.Submitted`, then `Confirmed or Shipped`).

**What:** the process manager decides what to do by reading `Order.Status` and encoding its own copy of the transition table: "Submitted can be confirmed; Confirmed or Shipped means somebody was faster; Draft, Cancelled or missing means release". The real table is in [OrderStateMachine.cs:13-20](../../src/Ordering.Domain/Orders/OrderStateMachine.cs#L13-L20). The class comment says "it never decides a business rule", but "which statuses count as 'still open for fulfilment'" **is** a business rule about the Order.

**Why it matters:** two tables must agree forever. The proof that they can drift is already in the code: the domain allows `Cancel` from `Confirmed` (state machine line 19), while `CancelOrderAsync` treats a Confirmed order as "not ours to cancel" (process line 182). That may be a deliberate policy, but nothing records it, and a new status (say `PaymentPending`) falls into the `default:` arm and silently triggers a stock release.

**Proposed fix:** let the aggregate answer, so the saga only maps the answer to a next step. For example an *Order.AcceptReservation(now)* that returns a small enum (`Confirmed`, `AlreadyConfirmed`, `NoLongerOpen`), and the same idea for cancellation. The `switch` on status disappears from Application and the state machine stays the only table. The saga tests then assert on outcomes, not on statuses.

**Cost:** about half a day; two new domain methods plus their tests; no schema change.

## R-02 (High): events raised by handlers during the save are silently dropped (*by reading*)

**Where:** [OrderingDbContext.cs:60-82](../../src/Ordering.Infrastructure/Persistence/OrderingDbContext.cs#L60-L82), and the same pattern in [InventoryDbContext.cs](../../src/Inventory.Infrastructure/Persistence/InventoryDbContext.cs) (its comment says it "works exactly like Ordering's").

**What:** `SaveChangesAsync` snapshots the tracked roots and their events (line 62-63), dispatches them once (line 68), then clears the events of the *snapshotted* roots (lines 78-81). If a handler mutates a tracked aggregate and that raises a new event, the event is added after the snapshot and then **cleared without ever being dispatched**. An aggregate that a handler *adds* is not in the snapshot at all, so its events are neither dispatched nor cleared.

**Why it matters:** it is latent today, because the only aggregate a handler touches ([OrderFulfillmentState.cs](../../src/Ordering.Application/Fulfillment/OrderFulfillmentState.cs)) raises no events. The first time someone gives it one, the event vanishes with no error, no log and no failing test. That is the worst class of bug: the outbox guarantee ("announced if and only if saved") breaks silently.

**Proposed fix:** dispatch in a loop until a pass finds no new events, with a hard bound (for example 10 passes) that throws, so a cycle fails loudly. Add a test with a handler that raises a second event. The design decision (events dispatched before commit, [ADR-0010](../08-decision-records/adr-0010-domain-events-dispatched-before-commit.md)) stays; only the loop is added.

**Cost:** small, but it must be done in both contexts, which is the argument of [R-04](#r-04-high-728-lines-are-copied-byte-for-byte-between-the-two-contexts).

## R-03 (High): `StockItem.Reserve`/`Release` are public, so a documented invariant holds only by convention

**Where:** [StockItem.cs:51](../../src/Inventory.Domain/Stock/StockItem.cs#L51) and [StockItem.cs:65](../../src/Inventory.Domain/Stock/StockItem.cs#L65); the invariant is stated in [StockReservation.cs:10-12](../../src/Inventory.Domain/Reservations/StockReservation.cs#L10-L12) and [StockReservationService.cs:84-86](../../src/Inventory.Domain/Reservations/StockReservationService.cs#L84-L86) (INV-INV-06: "a held reservation always has its stock reserved").

**What:** `StockReservation` makes its factory methods `internal` precisely so that only the domain service can create one. `StockItem` does not do the same for the two methods that change `Reserved`. Any handler can call `item.Reserve(q)` directly, increasing `Reserved` with **no reservation record** behind it. That stock can never be released, because nothing remembers who holds it.

**Why it matters:** this is the textbook "aggregate allows the invalid state its docs say is impossible". The domain service is the intended gatekeeper, and the compiler is not enforcing it. Today no such caller exists; tomorrow's "quick fix" handler is one line away.

**Proposed fix:** make `Reserve` and `Release` `internal` (the service is in the same assembly). The unit tests in `tests/Inventory.Domain.UnitTests` call them directly, so they either go through the service (better: it tests the real path) or the assembly gets an `InternalsVisibleTo` for the test project. Add an architecture rule "no public method on a StockItem changes `Reserved`" with a bad fixture, as the repository's standing rule requires.

**Cost:** an hour plus test updates.

## R-04 (High): 728 lines are copied byte for byte between the two contexts

**Where:** I normalised the context name and diffed the pairs. Twelve files have **zero** differences (728 lines in total), and three more differ by only 2 to 6 lines (`InputChecks`, `OutboxTypeRegistry`, `SqliteVersionTokens`). The twelve identical files are: [CommandDispatcher.cs](../../src/Ordering.Application/Messaging/CommandDispatcher.cs), [QueryDispatcher.cs](../../src/Ordering.Application/Messaging/QueryDispatcher.cs), [DomainEventDispatcher.cs](../../src/Ordering.Application/Messaging/DomainEventDispatcher.cs), [LoggingDecorators.cs](../../src/Ordering.Application/Messaging/Decorators/LoggingDecorators.cs), [ValidationDecorators.cs](../../src/Ordering.Application/Messaging/Decorators/ValidationDecorators.cs), [Result.cs](../../src/Ordering.Domain/Results/Result.cs), [Entity.cs](../../src/Ordering.Domain/Abstractions/Entity.cs), [AggregateRoot.cs](../../src/Ordering.Domain/Abstractions/AggregateRoot.cs), [ValueObject.cs](../../src/Ordering.Domain/Abstractions/ValueObject.cs), [OutboxProcessor.cs](../../src/Ordering.Infrastructure/Persistence/Outbox/OutboxProcessor.cs), [EfInbox.cs](../../src/Ordering.Infrastructure/Persistence/Inbox/EfInbox.cs) and [EfUnitOfWork.cs](../../src/Ordering.Infrastructure/Persistence/Repositories/EfUnitOfWork.cs), each with its twin under `Inventory.*`.

**What:** [ADR-0015](../08-decision-records/adr-0015-one-shared-contracts-project.md) was careful to *share only messages*, which is right for **domain** types (each context should own its `Quantity` and `Sku`). But the copy went further than domain types: the dispatcher, the pipeline decorators, the outbox processor and the unit of work are **plumbing with no business meaning**, and they were duplicated, not shared.

**Why it matters:** every fix has to be made twice and remembered twice. [R-02](#r-02-high-events-raised-by-handlers-during-the-save-are-silently-dropped-by-reading) is exactly such a fix; [R-05](#r-05-medium-only-inventory-retries-concurrency-conflicts) shows the contexts have *already* drifted. A reader also cannot tell which differences between the two copies are intentional, because the diff is the only way to find out.

**Proposed fix (decide, then record in an ADR):**

1. **Preferred:** a *Shared.Kernel* project (not named *Common*) holding only plumbing with no domain vocabulary: `Result`/`Error`, `Entity`/`AggregateRoot`/`ValueObject` bases, the dispatcher and decorator infrastructure, the outbox/inbox processors. Contexts keep their own value objects and aggregates. Add an architecture rule that the kernel references nothing and holds no `Order`/`Stock` word.
2. **Or** keep the copies deliberately (the "shared kernel is coupling" school) but make that a decision: an ADR, plus a test that fails when the twin files diverge unexpectedly. Today the copying is accidental in the eyes of a reader.

**Trade-off to state honestly:** a shared kernel couples the two contexts' release cadence. In a modular monolith in one repository that cost is small; if a context is ever extracted, the kernel travels with it as a package.

**Cost:** one to two days, mostly namespaces and test churn.

## R-05 (Medium): only Inventory retries concurrency conflicts

**Where:** [Inventory Pipelines.cs:8-27](../../src/Inventory.Application/Messaging/Pipelines.cs#L8-L27) lists `ConcurrencyRetry`; [Ordering Pipelines.cs](../../src/Ordering.Application/Messaging/Pipelines.cs) has no retry (and the Ordering tree has no retry decorator at all).

**What:** both contexts use the same manual `Version` token ([SqliteVersionTokens.cs](../../src/Ordering.Infrastructure/Persistence/SqliteSpecific/SqliteVersionTokens.cs)), but a conflict is retried in one and returned as a failure in the other. In Ordering the saga's `ApplyStockReserved` can collide with a user's cancel or the manual confirm; the command then fails with the conflict error, and only the message bus's own redelivery (if it applies) gets it another attempt. I did not trace that path end to end.

**Why it matters:** it is the "same problem, two answers" smell, and it is a direct product of [R-04](#r-04-high-728-lines-are-copied-byte-for-byte-between-the-two-contexts). I did not find a document that says Ordering *chose* not to retry.

**Proposed fix:** one pipeline definition in the shared kernel with the retry decorator on for commands that run in a message handler. If Ordering really should not retry user-facing commands, say so in the pipeline's comment, and keep it on for the saga's commands.

## R-06 (Medium): the read side re-implements Money rounding and the order total

**Where:** [OrderReadRepository.cs:71](../../src/Ordering.Infrastructure/ReadModel/OrderReadRepository.cs#L71) and [OrderReadRepository.cs:118](../../src/Ordering.Infrastructure/ReadModel/OrderReadRepository.cs#L118) hard-code `Math.Round(amount * quantity, 2, MidpointRounding.AwayFromZero)`; the domain's rule is [Money.cs:89](../../src/Ordering.Domain/Shared/Money.cs#L89), the total is [Order.cs:57-58](../../src/Ordering.Domain/Orders/Order.cs#L57-L58) and the currency [Order.cs:55](../../src/Ordering.Domain/Orders/Order.cs#L55).

**What:** the query side computes line totals, the order total and the currency from raw columns, with its own copy of the rounding rule and the "currency = first line" rule. The comment (ADR-0008, reads bypass the aggregate) justifies not loading an `Order`; it does not justify copying the arithmetic.

**Why it matters:** change the scale to 3 decimals, or the rounding mode, and the aggregate and the API disagree by a cent, and no test compares the two. Money bugs are the expensive kind.

**Proposed fix:** the projection should build `Money` (a value object, which is allowed on the read side) and call `UnitPrice.Multiply(quantity)`; or derive the line total and total with one shared static function that both sides call. Add one test that creates an order with awkward prices and asserts `OrderDto.Total == order.Total` for the same data.

## R-07 (Medium): `OrderLimits` compares bare decimals, and `Order` unwraps Money to compare them

**Where:** [OrderLimits.cs:14-34](../../src/Ordering.Domain/Orders/OrderLimits.cs#L14-L34), [Order.cs:119-120](../../src/Ordering.Domain/Orders/Order.cs#L119-L120), [Order.cs:160-161](../../src/Ordering.Domain/Orders/Order.cs#L160-L161) and [Order.cs:231](../../src/Ordering.Domain/Orders/Order.cs#L231).

**What:** the limit is "one number, read as in the order's currency" (the class comment admits it). `Order` pulls `.Amount` out of `Money` and compares decimals. 10,000 JPY and 10,000 EUR are the same limit.

**Why it matters:** it is documented as a simplification, but it sits exactly where the domain is supposed to be strongest (INV-ORD-04, money). It is also the only place `Order` abandons `Money` and does arithmetic on raw decimals, three times, with the same expression repeated.

**Proposed fix:** `OrderLimits` holds a `Money` (or a currency-keyed map) and exposes `IsExceededBy(Money)`; a different currency returns a failure instead of a wrong comparison. The three call sites collapse into one private method on `Order`.

## R-08 (Medium): wire contracts flow into Application commands and the process manager

**Where:** [FulfillmentCommands.cs:11](../../src/Ordering.Application/Fulfillment/FulfillmentCommands.cs#L11) and [:14](../../src/Ordering.Application/Fulfillment/FulfillmentCommands.cs#L14) (commands whose payload *is* the integration event), and [OrderFulfillmentProcess.cs:71](../../src/Ordering.Application/Fulfillment/OrderFulfillmentProcess.cs#L71), [:117](../../src/Ordering.Application/Fulfillment/OrderFulfillmentProcess.cs#L117) (process methods that take contract types).

**What:** the outbound side is protected: the process builds the published event by hand, so a domain refactor cannot change the contract (the stated reason in [OrderSubmittedEventHandler.cs](../../src/Ordering.Application/Orders/EventHandlers/OrderSubmittedEventHandler.cs)). The inbound side is not: Inventory's message shape (`Shared.Contracts.Inventory`) is used directly inside the process, including `message.Sku`, `message.Reason` and `message.CorrelationId`.

**Why it matters:** a versioned contract (`StockReservedIntegrationEvent` v2) would force edits in the saga, the commands, their validators and the tests. The same discipline that protects the outbound event should apply inbound. It is the *anti-corruption layer* idea applied to your own sibling context.

**Proposed fix:** the integration handler translates the message into a command with primitives or Ordering's own types (*orderId, correlation id, a reason code*), and the process works only with those. The translation is five lines per message.

## R-09 (Medium): several aggregates per transaction, with no upper bound

**Where:** [StockReservationService.cs:54-61](../../src/Inventory.Domain/Reservations/StockReservationService.cs#L54-L61) (N `StockItem`s plus one `StockReservation`), [OrderFulfillmentProcess.cs:90-101](../../src/Ordering.Application/Fulfillment/OrderFulfillmentProcess.cs#L90-L101) (`Order` plus `OrderFulfillmentState` plus an outbox row in one commit).

**What:** "modify one aggregate per transaction" is the DDD rule of thumb, and this code breaks it twice, knowingly. [ADR-0014](../08-decision-records/adr-0014-all-or-nothing-stock-reservation.md) accepts it for Inventory and the reasoning is sound (all-or-nothing is a real business requirement and both live in one database). What is *not* decided is the bound: an order can have many lines, so one reservation can lock and version-bump many hot stock rows.

**Why it matters:** with the optimistic `Version` token on every `StockItem`, a popular SKU turns many unrelated orders into conflict-and-retry traffic; the cost grows with lines per order times concurrency.

**Proposed fix:** cap lines per order in the domain (a rule in `OrderLimits`, with a message), state the bound in ADR-0014, and add a test that a reservation of the maximum line count succeeds under contention. For the Ordering side, record in ADR-0010 that "Order and its process state commit together" is deliberate.

## R-10 (Medium): the DbContext calls Application services and hosts an HTTP concern

**Where:** [OrderingDbContext.cs:30-33](../../src/Ordering.Infrastructure/Persistence/OrderingDbContext.cs#L30-L33) (takes `IDomainEventDispatcher` and `IClock`), [:45](../../src/Ordering.Infrastructure/Persistence/OrderingDbContext.cs#L45) (`IdempotencyKeys`), [:95-99](../../src/Ordering.Infrastructure/Persistence/OrderingDbContext.cs#L95-L99) (stamps `CreatedAt` for `Order` only), and [:87-88](../../src/Ordering.Infrastructure/Persistence/OrderingDbContext.cs#L87-L88) (synchronous `SaveChanges` disabled).

**What:** the persistence object resolves Application handlers during `SaveChanges`. A handler can then use the *same* DbContext (the saga does) while it is in the middle of saving. That works, but it is re-entrancy that every future handler author must understand. The "disable the sync overload" guard exists only because the dispatch is hidden inside the override. The idempotency table is an HTTP-edge concern ([ADR-0013](../08-decision-records/adr-0013-idempotency-keys-at-the-http-edge.md)) stored in the domain database.

**Why it matters:** the lowest layer knowing about the layer above it is the dependency direction the rest of the repository works hard to avoid. The adapter, not the context, is where Application and persistence meet.

**Proposed fix:** move "dispatch, then save, then clear" into [EfUnitOfWork.cs](../../src/Ordering.Infrastructure/Persistence/Repositories/EfUnitOfWork.cs), which already exists as the adapter for exactly this, and leave the DbContext as plain mapping plus the version bump. The sync-`SaveChanges` guard then becomes unnecessary. Leave the idempotency table where it is, but say in ADR-0013 that it shares the database for convenience.

## R-11 (Medium): a vertical slice nothing calls: Customer, pricing policy, specifications

**Where:** [Customer.cs](../../src/Ordering.Domain/Customers/Customer.cs), [OrderPricingPolicy.cs](../../src/Ordering.Domain/Orders/OrderPricingPolicy.cs), [LoyaltyTier.cs](../../src/Ordering.Domain/Customers/LoyaltyTier.cs), [PriceQuote.cs](../../src/Ordering.Domain/Orders/PriceQuote.cs), [Specification.cs](../../src/Ordering.Domain/Abstractions/Specification.cs), the three files under [Specifications/](../../src/Ordering.Domain/Orders/Specifications/), `IOrderRepository.ListAsync` ([IOrderRepository.cs:17](../../src/Ordering.Domain/Orders/IOrderRepository.cs#L17)), [CustomerRepository.cs](../../src/Ordering.Infrastructure/Persistence/Repositories/CustomerRepository.cs) and [CustomerConfiguration.cs](../../src/Ordering.Infrastructure/Persistence/Configurations/CustomerConfiguration.cs).

**What:** by search, nothing in `src/` outside the Domain and the repository registration calls `OrderPricingPolicy`, `ICustomerRepository` or `ListAsync(` (no match for `.ListAsync(` anywhere in `src/`). No command registers a customer or changes a tier. The only production writer of a `Customer` is the demo seeder. Consequently `CreateDraftOrder` does not check that the customer exists, and the pricing policy and its discount rates never influence a real price.

**Why it matters:** it is the model in its purest anemic form: `Rename` and `ChangeTier` carry no rule and raise no event. Worse, unused code *looks* authoritative to a learner: the docs teach "domain service" and "specification" through classes that no use case needs. YAGNI applies to teaching code too, because the reader assumes everything is load-bearing.

**Proposed fix, either of:**

1. **Wire it:** a `RegisterCustomer` use case, a customer-exists check in `CreateDraftOrder`, and the price quote used on `Submit` (the quote has to be part of the submitted event to matter).
2. **Or move it:** keep the pricing policy and the specifications as the worked examples they are, but mark them in the docs as "not used by a use case yet" and drop `ICustomerRepository`, the repository and the mapping until a use case needs them.

Option 1 is my recommendation: it removes the "customer may not exist" hole and gives a domain service a real caller.

## R-12 (Low): seven of nine Ordering domain events have no consumer

**Where:** [Orders/Events/](../../src/Ordering.Domain/Orders/Events/) (nine events). The only domain-event handlers in Ordering are [OrderSubmittedEventHandler.cs](../../src/Ordering.Application/Orders/EventHandlers/OrderSubmittedEventHandler.cs) and [OrderCancelledEventHandler.cs](../../src/Ordering.Application/Orders/EventHandlers/OrderCancelledEventHandler.cs).

**What:** `OrderDraftStarted`, `OrderLineAdded`, `OrderLineQuantityChanged`, `OrderLineRemoved`, `ShippingAddressSet`, `OrderConfirmed` and `OrderShipped` are raised, collected, dispatched through a reflection-based invoker and then ignored.

**Why it matters:** each costs an allocation and a dispatch per call, and, more importantly, each is part of the model a reader must understand. Events that nobody uses are also the ones that rot: their payload is never exercised by a consumer.

**Proposed fix:** keep the ones the ubiquitous language names as facts worth announcing (`OrderConfirmed`, `OrderShipped`) and say why; drop or document the line-level events as "audit trail, no consumer yet". Not urgent.

## R-13 (Medium): two writers for one transition, the manual Confirm endpoint and the saga

**Where:** [ConfirmOrder.cs:10-27](../../src/Ordering.Api/Endpoints/Orders/ConfirmOrder.cs#L10-L27) and the coping code at [OrderFulfillmentProcess.cs:103-106](../../src/Ordering.Application/Fulfillment/OrderFulfillmentProcess.cs#L103-L106).

**What:** since the saga was introduced, "Confirmed" means "Inventory reserved the stock". The public endpoint lets a caller confirm without a reservation. The process has a `case` to survive it, which is the symptom: the model has to defend itself against its own API.

**Why it matters:** it breaks the meaning of the status. A confirmed order with no reservation will be shipped with stock nobody holds. This is a *known gap* in the retrospective; I rate it Medium because the business meaning, not just the code, is wrong.

**Proposed fix:** remove the endpoint and the `ConfirmOrderCommand`, or restrict it to an operator route that goes through the saga (release, then reserve). Keep the Domain `Confirm` method: the saga needs it.

## R-14 (Low): validators repeat rules that value objects own

**Where:** [ReserveStockForOrder.cs:31-32](../../src/Inventory.Application/Stock/Commands/ReserveStockForOrder.cs#L31-L32) (`RequireText(..., 32)`, `RequireInRange(..., 1, 1_000_000)`), and the id-only validators such as [SubmitOrder.cs:11-19](../../src/Ordering.Application/Orders/Commands/SubmitOrder.cs#L11-L19) and [ConfirmOrder.cs:10-19](../../src/Ordering.Application/Orders/Commands/ConfirmOrder.cs#L10-L19).

**What:** Inventory's validator hard-codes a SKU length of 32 and a quantity ceiling of 1,000,000, but neither `Sku` nor `Quantity` states those limits (I searched both Sku classes: no length constant). So there are two rules in two layers, and the only one that is checked is the one in the wrong place. Separately, several commands carry ten-line validators that only check "the id is not the empty GUID", then a second time inside the value object.

**Why it matters:** the Ordering handlers do the right thing ("Quantity > 0 is deliberately NOT checked here", [AddOrderLine.cs:26](../../src/Ordering.Application/Orders/Commands/AddOrderLine.cs#L26)); Inventory does not follow its own convention.

**Proposed fix:** move the length and ceiling into `Sku.Create` and `Quantity.Create` and keep only payload-size guards in the validator. For id-only commands, let the validator be optional in the pipeline (no class), or keep it and accept the ceremony as the price of a uniform pipeline. I would accept either, but pick one.

## R-15 (Low): Inventory smells

- **A default arm that hides new cases:** [ReservationEventHandlers.cs:40](../../src/Inventory.Application/Stock/EventHandlers/ReservationEventHandlers.cs#L40) maps every failure other than `UnknownSku` to `InsufficientStock`. A third `ReservationFailure` would be mislabelled in the published contract with no compiler warning. Make the switch exhaustive and throw on the default.
- **A duplicated check:** [ReleaseStockForOrder.cs:36](../../src/Inventory.Application/Stock/Commands/ReleaseStockForOrder.cs#L36) tests `reservation.Status != Reserved` before calling `StockReservationService.Release`, which tests it again ([StockReservationService.cs:76](../../src/Inventory.Domain/Reservations/StockReservationService.cs#L76)). The handler's copy appears to exist to skip loading stock items for a reservation that holds nothing; if so, say so in a comment, otherwise delete it.
- **Statuses as strings in a DTO:** `ReservationOutcomeDto` carries `Status.ToString()` ([ReserveStockForOrder.cs:83-88](../../src/Inventory.Application/Stock/Commands/ReserveStockForOrder.cs#L83-L88)), so renaming an enum member changes a public shape.

## R-16 (Low): `Replenish` returns a `Result` that can never fail

**Where:** [StockItem.cs:79-86](../../src/Inventory.Domain/Stock/StockItem.cs#L79-L86). It always returns `Success`, but `OnHand += quantity.Value` can overflow `int` silently, which is the one real failure it has. Either guard the overflow (and return a failure, which makes the `Result` honest) or return `void`.

## R-17 (Low): a persisted aggregate is defined in the Application layer

**Where:** [OrderFulfillmentState.cs:38-90](../../src/Ordering.Application/Fulfillment/OrderFulfillmentState.cs#L38-L90).

**What:** a class with an identity, a transition table (`Move` with allowed-from lists), a version token and a repository, deriving from the *Domain's* `AggregateRoot`. The comment defends it ("coordination is an application concern") and I mostly agree: it is process state, not business state. But it is an aggregate in everything except the folder, and its transition table is the same kind of rule as [R-01](#r-01-high-the-saga-re-derives-the-orders-life-cycle-outside-the-order).

**Proposed fix:** accept it, but keep it honest: move it with the process to a `Process`/`Fulfillment` area, say in [ADR-0016](../08-decision-records/adr-0016-orchestrated-saga-inbox-and-timeout.md) that the Application layer may own *process* aggregates, and add an architecture rule that such types may not reference `Order` behaviour (only `OrderId`).

---

## Aggregates too large: none found; the opposite risk is real

- **Order** is the largest aggregate: a root, a bounded-by-limit list of lines, two value objects. It is loaded whole for every command, which is right for one aggregate protecting INV-ORD-01..13, and the lines are small value-like entities. Nothing in it needs to be split.
- **StockItem** is per SKU, the finest sensible grain; **StockReservation** is per order. Both are small by design.
- **OrderFulfillmentState** is correctly *outside* the Order. Putting saga state inside the aggregate would have been the "too large" mistake, and it was avoided.
- The risk is the other direction: the **transactions** span several small aggregates ([R-09](#r-09-medium-several-aggregates-per-transaction-with-no-upper-bound)). Small aggregates plus multi-aggregate transactions is a legitimate choice, but it moves the consistency boundary from the type to the unit of work, and that boundary needs an explicit, tested bound.

## What I would not touch

These were looked at critically and stand up:

- **`Order` as a rich aggregate:** no public setters, derived total and currency, result-returning behaviour, checks before mutation ([Order.cs:211-240](../../src/Ordering.Domain/Orders/Order.cs#L211-L240) mutates only after every check passed). The anemic-model smell is absent where it matters.
- **The outbox and inbox in the same transaction as the change.** The atomicity story is correct and tested, and the race test was mutation-checked.
- **Handlers as thin orchestration:** [SubmitOrder.cs](../../src/Ordering.Application/Orders/Commands/SubmitOrder.cs) is the model of it, and [AddOrderLine.cs](../../src/Ordering.Application/Orders/Commands/AddOrderLine.cs) keeps catalog price lookup in the handler and every rule in the aggregate.
- **No MediatR and no AutoMapper:** the hand-written dispatcher is more code than a library, but it is the lesson. See [R-04](#r-04-high-728-lines-are-copied-byte-for-byte-between-the-two-contexts) for the one real cost: it was written twice.
- **Reads bypassing the aggregate** (apart from [R-06](#r-06-medium-the-read-side-re-implements-money-rounding-and-the-order-total)), and the **all-or-nothing two-pass reservation** ([StockReservationService.cs:39-61](../../src/Inventory.Domain/Reservations/StockReservationService.cs#L39-L61)).

## Proposed order of work

1. **R-03** (an hour, closes a hole in a stated invariant) and **R-02** (small, and the longer it waits the more handlers depend on the behaviour).
2. **R-04** with its ADR, then **R-05** and **R-02 in the shared copy**, so each is fixed once.
3. **R-01** and **R-08** together: both reshape the process manager.
4. **R-06** and **R-07**: the money pair; do them in one change with a cross-check test.
5. **R-11** (wire or remove), **R-13** (remove the endpoint), **R-10**, **R-09**.
6. The Low items as they are touched.

Each fix needs, per the repository's rules, a test that fails first and an architecture rule with a bad fixture where the finding is about structure (R-03, R-04, R-17).

## Questions for you

These change the order above, and are yours to decide, not mine:

1. **R-04:** shared kernel, or deliberate copies recorded in an ADR?
2. **R-11:** wire the customer and pricing use cases, or remove the unused slice?
3. **R-13:** remove the manual Confirm endpoint now, or keep it as a teaching example of a conflicting writer?

## Related documents

- [Cheat sheet](../10-cheat-sheet.md) for the vocabulary used above (aggregate, domain service, process manager, outbox).
- [Retrospective](../13-retrospective.md): the shortcuts and gaps that were already known; R-11 and R-13 overlap with it.
- [ADR index](../08-decision-records/README.md): ADR-0010, 0014, 0015 and 0016 are the decisions this review challenges.
- [Keeping the docs honest](../12-keeping-docs-honest.md): this document's links are checked by `Docs.Tests`.
- [Docs index](../README.md)
