# Exercises

Twelve exercises, easiest first, each building on skills from the earlier ones. **There are no solutions on purpose**: the tests and architecture rules are the answer key. Work on a branch, run `dotnet test` often, and never weaken an existing test to make a change pass (if a test must change, say why).

How to use the guides:

- **Definition of done** is checkable. Do not stop before every item is true.
- **Guided by** names the tests and rules that should go red when you are wrong. If nothing goes red when you break something, add a test.
- Time estimates assume you have read the linked docs.

| # | Exercise | Skill | Time |
|---|---|---|---|
| 1 | Discount policy | domain service | 1 h |
| 2 | New value object `PhoneNumber` | value object, EF mapping | 1.5 h |
| 3 | Domain event plus in-process handler | events | 1 h |
| 4 | `OrderReturned` state | state machine, invariants | 2 h |
| 5 | A new read model and query | CQRS read side | 1.5 h |
| 6 | Break the dependency rule on purpose | architecture tests | 30 min |
| 7 | Idempotency-key expiry | HTTP edge, background work | 2 h |
| 8 | Replace the manual `Version` token | persistence | 2 h |
| 9 | Multi-instance outbox (design only) | messaging | 1.5 h |
| 10 | Integration event consumed by Inventory | contracts, saga | 2.5 h |
| 11 | A Notifications context | new bounded context | 4 h |
| 12 | Replace the in-memory bus (simulate extraction) | modular monolith | 4 h |

---

## 1. Add a discount policy (domain service)

**Brief.** Customers with a loyalty tier get a percentage off the order total (pick the tiers from [LoyaltyTier.cs](../src/Ordering.Domain/Customers/LoyaltyTier.cs)). Model it as a domain service next to [OrderPricingPolicy.cs](../src/Ordering.Domain/Orders/OrderPricingPolicy.cs).

**Hints.** The aggregate must not look anything up: pass the tier or the already-computed percentage in as an argument ([ADR-0004](08-decision-records/adr-0004-outside-values-enter-as-arguments.md)). Money has a currency and rounding rules; look at how line totals are rounded. Read [domain-services-and-specifications.md](03-domain-layer/domain-services-and-specifications.md).

**Definition of done**
- The discount is a pure function with its own unit tests (each tier, zero, rounding, currency preserved).
- An order can never end with a negative total, and the order limit still applies to the discounted total or the undiscounted one, as you documented.
- Domain has no new dependency.

**Guided by.** `Ordering.Domain.UnitTests` (pricing tests), [DomainModelRulesTests.cs](../tests/Ordering.Architecture.Tests/DomainModelRulesTests.cs) (no public setters), [LayerDependencyTests.cs](../tests/Ordering.Architecture.Tests/LayerDependencyTests.cs).

## 2. Add a value object `PhoneNumber` with EF mapping

**Brief.** Customers get an optional phone number. Invalid numbers must be unrepresentable.

**Hints.** Copy the shape of [Sku.cs](../src/Ordering.Domain/Shared/Sku.cs): private constructor, `Create` returning a `Result`, normalised value. Mapping goes in a value converter in [ValueConverters.cs](../src/Ordering.Infrastructure/Persistence/Converters/ValueConverters.cs) and the entity configuration; no EF types in the Domain. Read [persistence-ignorance-and-ef-mapping.md](05-infrastructure/persistence-ignorance-and-ef-mapping.md).

**Definition of done**
- Unit tests for valid, invalid, normalised and equal values.
- A round-trip integration test (save, reload in a fresh context, compare).
- The HTTP contract uses a plain `string`, not the value object.

**Guided by.** `Ordering.Infrastructure.IntegrationTests` round-trip tests, [ProviderIsolationTests.cs](../tests/Ordering.Architecture.Tests/ProviderIsolationTests.cs), `ContractTypesExposingDomainTypes` in [ApplicationRules.cs](../tests/Ordering.Architecture.Tests/Rules/ApplicationRules.cs).

## 3. Add a new domain event and an in-process handler

**Brief.** When a line's quantity changes by more than ten units, raise `LargeQuantityRequested`, and handle it by writing a log entry through [IApplicationLogger.cs](../src/Ordering.Application/Abstractions/IApplicationLogger.cs).

**Hints.** Events are raised by the aggregate, dispatched before the commit ([ADR-0010](08-decision-records/adr-0010-domain-events-dispatched-before-commit.md)). Look at how `OrderSubmitted` and its handler are registered (reflection in [ApplicationServiceCollectionExtensions.cs](../src/Ordering.Api/Composition/ApplicationServiceCollectionExtensions.cs)). A handler may only do work that rolls back.

**Definition of done**
- The event lives in an `.Events` namespace, is immutable, and carries only what a handler needs.
- A domain test proves the aggregate raises it (and does not for small changes).
- A handler test proves the log line; a failing handler aborts the command (test it).

**Guided by.** `Event_placement_rule...` in [RuleSelfTests.cs](../tests/Ordering.Architecture.Tests/RuleSelfTests.cs), `DomainEventDispatcherTests`, [domain-events.md](03-domain-layer/domain-events.md).

## 4. Add an `OrderReturned` state and its invariants

**Brief.** A shipped order can be returned within 14 days of shipping. Returned orders cannot be changed again.

**Hints.** Add the state and trigger to [OrderStateMachine.cs](../src/Ordering.Domain/Orders/OrderStateMachine.cs). The 14 days is an *outside value* (an argument), and "now" comes from the caller. Write the new invariant IDs (`INV-ORD-14`...) in [aggregates-and-invariants.md](01-strategic-design/aggregates-and-invariants.md). Decide: does a return publish anything to Inventory? (That is exercise 10.) New error codes need a row in the HTTP mapping and in the docs table, and a test enforces it ([ADR-0012](08-decision-records/adr-0012-error-mapping-and-problem-details.md)).

**Definition of done**
- Every old transition test still passes; new tests cover each legal and illegal transition from every state.
- Persistence stores the new status (string) and reloads it.
- An endpoint returns the right status code (422 for rule, 409 for state) with a documented problem type.

**Guided by.** `StateMachineTests`, [ErrorHttpMapping.cs](../src/Ordering.Api/Http/ErrorHttpMapping.cs) enforcement test in `Ordering.Api.IntegrationTests`, [ApiLayerTests.cs](../tests/Ordering.Architecture.Tests/ApiLayerTests.cs).

## 5. Add a read model and a query

**Brief.** "Top products": for a date range, the ten SKUs with the most units ordered (submitted orders only).

**Hints.** A query handler must not load aggregates ([ADR-0008](08-decision-records/adr-0008-reads-bypass-the-aggregate.md)). Add a method to [IOrderReadRepository.cs](../src/Ordering.Application/Abstractions/IOrderReadRepository.cs), implement it with a projection in [OrderReadRepository.cs](../src/Ordering.Infrastructure/ReadModel/OrderReadRepository.cs). Beware SQLite and decimals: [sqlite-vs-production-database.md](05-infrastructure/sqlite-vs-production-database.md). Sort deterministically (ties).

**Definition of done**
- A query record, handler, DTO, endpoint and `.http` scenario.
- The change tracker is empty after the query (test it).
- No Domain type appears in the DTO or the endpoint signature.

**Guided by.** `Query_handler_rule...` in [RuleSelfTests.cs](../tests/Ordering.Architecture.Tests/RuleSelfTests.cs), the read-side tests in `Ordering.Infrastructure.IntegrationTests`, [ApiLayerTests.cs](../tests/Ordering.Architecture.Tests/ApiLayerTests.cs).

## 6. Break the dependency rule on purpose

**Brief.** Make each of these mistakes, one at a time, and write down which test fails and what its message says: (a) reference `Microsoft.EntityFrameworkCore` from `Ordering.Domain`; (b) use `DbContext` in an endpoint; (c) add a `ProjectReference` from `Ordering.Application` to `Inventory.Domain`; (d) put a class in `Shared.Contracts` that is not a record; (e) call `UseSqlite` outside `SqliteSpecific`.

**Hints.** Read [architecture-tests.md](02-architecture/architecture-tests.md) first and predict the failing test *before* you run it. Revert after each experiment.

**Definition of done**
- A table of five rows: mistake → failing test → one-sentence reason.
- At least one mistake you predicted wrongly, with the explanation of why.
- Everything reverted; `dotnet test` is green.

**Guided by.** [LayerDependencyTests.cs](../tests/Ordering.Architecture.Tests/LayerDependencyTests.cs), [ProjectReferenceTests.cs](../tests/Ordering.Architecture.Tests/ProjectReferenceTests.cs), [ModularMonolithTests.cs](../tests/Ordering.Architecture.Tests/ModularMonolithTests.cs), [ProviderIsolationTests.cs](../tests/Ordering.Architecture.Tests/ProviderIsolationTests.cs).

## 7. Add an expiry policy for idempotency keys

**Brief.** Stored idempotency records older than a configurable time (default 24 hours) are ignored for replay and deleted by a background job.

**Hints.** Read [idempotency.md](06-presentation/idempotency.md) and [ADR-0013](08-decision-records/adr-0013-idempotency-keys-at-the-http-edge.md). Time comes from `IClock`, never `DateTime.UtcNow`. Look at how [FulfillmentTimeoutService.cs](../src/Ordering.Infrastructure/Messaging/FulfillmentTimeoutService.cs) exposes a `RunOnceAsync` so tests need no timer. What happens to a request with an expired key that is retried: is it a new request?

**Definition of done**
- Option class bound from configuration; documented default.
- Tests with a fake clock: replay inside the window, no replay after it, deletion removes only expired rows.
- No `Task.Delay` in tests.

**Guided by.** `Ordering.Api.IntegrationTests` idempotency tests, `Ordering.Infrastructure.IntegrationTests`, [LayerDependencyTests.cs](../tests/Ordering.Architecture.Tests/LayerDependencyTests.cs) (Infrastructure must not know the Api).

## 8. Replace SQLite's manual `Version` token with a different strategy

**Brief.** Replace the integer bump in [SqliteVersionTokens.cs](../src/Ordering.Infrastructure/Persistence/SqliteSpecific/SqliteVersionTokens.cs) with another detection strategy that still works on SQLite, for example a GUID token regenerated on each change, or a hash of the row's values. Keep the concurrency tests green.

**Hints.** Read [optimistic-concurrency.md](05-infrastructure/optimistic-concurrency.md) and [ADR-0020](08-decision-records/adr-0020-manual-version-concurrency-token.md). The rule "a changed child changes the root" must still hold. Everything provider-specific stays in `SqliteSpecific` with the `// PROVIDER-SPECIFIC (SQLite)` marker.

**Definition of done**
- The conflict test (two contexts, second save fails) passes, and so does "child-only change bumps the root".
- You wrote down one scenario where your strategy is weaker than an integer version (hint: think about token reuse and ordering).
- No change to Domain or Application.

**Guided by.** Concurrency tests in `Ordering.Infrastructure.IntegrationTests`, `Inventory` race test in [InventoryConcurrencyTests.cs](../tests/Integration.Tests/InventoryConcurrencyTests.cs), [ProviderIsolationTests.cs](../tests/Ordering.Architecture.Tests/ProviderIsolationTests.cs) (marker check).

## 9. Make the outbox processor multi-instance safe (design only)

**Brief.** Write a one-page design (as a new ADR draft) for running three processors against one outbox table. Explain the claiming strategy; write no code.

**Hints.** Read [outbox-pattern.md](05-infrastructure/outbox-pattern.md) and the "several instances" section. Compare: `SKIP LOCKED` batches, a lease column (`LockedBy`, `LockedUntil`), partitioning by key, one elected leader. Think about crash after claim, ordering per aggregate, poison rows and clock skew in leases.

**Definition of done**
- A table comparing at least three strategies (correctness, ordering, complexity, SQLite support).
- A chosen strategy with the exact claim query in pseudocode and the failure case it must survive (a processor dies holding a claim).
- A list of the tests you would write, including the one that proves two processors never send the same row concurrently.

**Guided by.** [OutboxProcessor.cs](../src/Ordering.Infrastructure/Persistence/Outbox/OutboxProcessor.cs) and its `ProcessOnceAsync` tests, [ADR-0019](08-decision-records/adr-0019-transactional-outbox.md), [ADR template](08-decision-records/README.md).

## 10. Add an integration event consumed by Inventory

**Brief.** When an order that was confirmed is cancelled we already release stock. Now add a *new* flow: when an order is `Shipped`, Inventory converts its reservation into a permanent deduction (`OnHand` goes down, `Reserved` goes down).

**Hints.** New record in `Shared.Contracts/Ordering` ([ADR-0015](08-decision-records/adr-0015-one-shared-contracts-project.md)), a type name in both [OutboxTypeRegistry.cs](../src/Ordering.Infrastructure/Persistence/Outbox/OutboxTypeRegistry.cs) files, a handler in Inventory, an inbox-protected subscription ([InventoryMessageSubscriptions.cs](../src/Inventory.Infrastructure/Messaging/InventoryMessageSubscriptions.cs)). Decide what a duplicate and an out-of-order `OrderShipped` (before the reservation exists, after a release) must do, and write those tests first. New Inventory invariants get `INV-INV-nn` ids.

**Definition of done**
- Happy path, duplicate, and out-of-order scenarios in `Integration.Tests`, with explicit delivery steps and no delays.
- Inventory's domain test proves the new invariant (cannot deduct more than reserved).
- Neither context references the other; contracts remain records only.

**Guided by.** [FulfillmentFlowTests.cs](../tests/Integration.Tests/FulfillmentFlowTests.cs), [InboxAndDeliveryTests.cs](../tests/Integration.Tests/InboxAndDeliveryTests.cs), [ModularMonolithTests.cs](../tests/Ordering.Architecture.Tests/ModularMonolithTests.cs).

## 11. Add a Notifications bounded context consuming `OrderConfirmed`

**Brief.** A third context, `Notifications`, records "an e-mail would be sent" for each confirmed order. There is no mail server: store the intended message in its own SQLite database.

**Hints.** Ordering has the domain event `OrderConfirmed`, but no integration event yet: publish one from the `Order` side through the outbox. Copy the shape of Inventory (Domain/Application/Infrastructure), but ask first what you really need: a full domain model for a log of messages is probably over-engineering ([when-not-to-use-ddd.md](09-when-not-to-use-ddd.md)). Add the context to the composition root, give it its own database, inbox and `SqliteSpecific` namespace. Add the new projects to the architecture tests' allowed lists.

**Definition of done**
- Duplicate `OrderConfirmed` produces one notification row.
- No project references between Notifications and the other contexts; only contracts and messaging.
- Provider isolation, marker, and layering tests cover the new projects, each rule proven against a bad fixture.
- You wrote down which of Inventory's pieces you did *not* copy, and why.

**Guided by.** [ProjectReferenceTests.cs](../tests/Ordering.Architecture.Tests/ProjectReferenceTests.cs), [ModularMonolithTests.cs](../tests/Ordering.Architecture.Tests/ModularMonolithTests.cs), [ADR-0023](08-decision-records/adr-0023-modular-monolith-with-a-database-per-context.md).

## 12. Replace the in-memory bus with a file-based or HTTP adapter

**Brief.** Simulate extracting Inventory into its own process. Implement an `IIntegrationEventBus` adapter that carries messages between two processes, either by files in a shared folder (one JSON file per message, a poller on the other side) or by a tiny HTTP endpoint (`POST /messages`). Run Ordering and Inventory as two hosts, or two hosts in one test.

**Hints.** Read [modular-monolith-vs-microservices.md](07-integration/modular-monolith-vs-microservices.md) (extraction checklist). Messages already carry stable type names; you need a registry to deserialize them on the receiving side. Think about: at-least-once (what if the receiver is down), duplicate delivery (the inbox is already there), a poison file, and the receiving side acknowledging only after commit. Use only the BCL (`System.Net.Http`, `System.IO`); no new packages.

**Definition of done**
- The full happy path and the "insufficient stock" path pass across the adapter in an automated test.
- Kill-and-restart scenario: stop the receiver, publish, start it, order still confirms exactly once.
- Neither context's code changed (only composition and the new adapter).
- A paragraph on what this simulation cannot show about a real broker.

**Guided by.** [MessageBusTests.cs](../tests/Integration.Tests/MessageBusTests.cs), [FlowFactory.cs](../tests/Integration.Tests/Support/FlowFactory.cs), [ModularMonolithTests.cs](../tests/Ordering.Architecture.Tests/ModularMonolithTests.cs).

## Common mistakes

- Starting to code before the tests that describe done.
- "Fixing" a failing architecture test by loosening it. Ask what the rule protects.
- Copying Inventory's structure for a context that has no rules.
- Letting an exercise leak a new dependency (check [ProjectReferenceTests.cs](../tests/Ordering.Architecture.Tests/ProjectReferenceTests.cs)).

## Related documents

[Cheat sheet](10-cheat-sheet.md) · [Docs index](README.md) · [Architecture tests](02-architecture/architecture-tests.md) · [Keeping docs honest](12-keeping-docs-honest.md) · [Retrospective](13-retrospective.md)
