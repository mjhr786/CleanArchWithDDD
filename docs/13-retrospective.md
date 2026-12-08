# Retrospective

An honest look back at building this repository, written for the next person who builds something similar. Opinions are marked as opinions.

## What was easy

- **The tactical domain model.** Value objects, strongly typed ids, a state machine and an aggregate with invariants are small, local and testable. The domain unit tests were the fastest, most reliable feedback in the whole project. ([entities-vs-value-objects.md](03-domain-layer/entities-vs-value-objects.md))
- **`Result` instead of exceptions.** Once the convention was fixed ([ADR-0005](08-decision-records/adr-0005-result-for-expected-failures-exceptions-for-bugs.md)), it spread without friction and made error handling at the HTTP edge a table lookup.
- **A hand-written dispatcher and decorators.** A few dozen lines replace a library, and stepping through them in a debugger teaches more than reading documentation ([ADR-0007](08-decision-records/adr-0007-explicit-dispatcher-and-decorator-pipeline.md)).
- **Architecture tests.** NetArchTest plus a little reflection turned most "rules" into failing tests quickly, and the habit of writing a deliberately bad fixture (see [RuleSelfTests.cs](../tests/Ordering.Architecture.Tests/RuleSelfTests.cs)) is how you know a rule can fail at all.
- **Hexagonal ports with fakes.** Hand-written fakes were easier to read than mocking code.

## What was hard

- **Making persistence ignorant of EF while keeping a rich model.** Private constructors, field access for collections, shadow properties, owned types, converters: every one is a small compromise, and each had to be documented ([persistence-ignorance-and-ef-mapping.md](05-infrastructure/persistence-ignorance-and-ef-mapping.md)).
- **SQLite as a stand-in for a real database.** Decimals and `DateTimeOffset` need conversions to sort and sum correctly, there is no row version, and one connection serialises everything, so real concurrency cannot be shown. The most dangerous failures are quiet ones ([sqlite-vs-production-database.md](05-infrastructure/sqlite-vs-production-database.md)).
- **Changing our mind on events.** The first design dispatched domain events after the commit. It did not survive contact with the outbox, which needs the message written *in* the transaction. Reversing it meant changing the unit-of-work port, the decorator, the dispatcher and many tests ([ADR-0009](08-decision-records/adr-0009-domain-events-dispatched-after-commit.md) → [ADR-0010](08-decision-records/adr-0010-domain-events-dispatched-before-commit.md)). Lesson: when two patterns interact, prototype the interaction before committing to either.
- **Testing asynchronous, distributed behaviour deterministically.** The answer was to make every step explicit (publish the outbox, deliver the bus, move the clock) and never wait. Emulating a race on a single connection needed test-only hooks, and a mutation check (disable the version bump, watch the race test fail) to prove the test was honest ([FlowFactory.cs](../tests/Integration.Tests/Support/FlowFactory.cs)).
- **Idempotency and ordering.** Every message handler must have a defined outcome for duplicates, late messages and messages that arrive in the wrong order. Writing those cases down first is the difficult part; the code that follows is short ([inbox-idempotency.md](07-integration/inbox-idempotency.md)).
- **Keeping the docs true.** Several phases of changes move names and flows. Only a test ([keeping docs honest](12-keeping-docs-honest.md)) made this sustainable.

## What I would change

1. **Decide the event/outbox interaction on day one** (see above), and write the reversal-prone ADRs *after* a spike, not before.
2. **Start with the saga's failure cases** in the first Inventory sketch: duplicates and timeouts changed the design of the aggregate (one reservation per order) more than the happy path did.
3. **Share less accidental duplication.** Two contexts each copy the base types, dispatcher, outbox, inbox and version-token code on purpose ([bounded-context-integration.md](07-integration/bounded-context-integration.md)). A bug fix needs applying twice. A small, stable, well-tested "building blocks" package would be reasonable if the duplication hurt; I would still keep it out of the Domain projects.
4. **Make the manual `Confirm` endpoint disappear** once the saga confirms orders; it is a leftover that now mostly returns 409.
5. **Give Inventory an HTTP surface and health check** so the second context is observable on its own.
6. **Write the cost table earlier.** Counting the lines of ceremony per feature ([when-not-to-use-ddd.md](09-when-not-to-use-ddd.md)) would have kept a few decisions honest sooner.
7. **Use real migrations** instead of `EnsureCreated`; the missing tooling was an environment constraint, not a design choice.

## What is most likely over-engineering for a typical line-of-business app

My opinion, most to least likely to be wasted:

| Pattern | Why it is probably too much | When it earns its keep |
|---|---|---|
| **Outbox + inbox + saga + a database per context** | Three moving parts and two tables per context to solve a problem a single database transaction solves for free. | Two or more real systems that must agree, with failures you cannot afford to lose. |
| **Separate bounded contexts as separate project sets** | Duplicated base types, contracts, tests, wiring. | Genuinely different languages and teams, or a planned extraction. |
| **A custom dispatcher with decorators** | One `IOrderService` per use case would do. | Many use cases that share cross-cutting rules. |
| **Strongly typed ids everywhere** | A file and a converter per id. | Methods taking several ids of different kinds, which is exactly where the bugs hide. |
| **A separate read model and DTO layer** | Duplicates shapes while queries are still simple. | Screens whose data fights the aggregate shape. |
| **Anti-corruption layer for a stand-in** | We wrote one for an in-memory fake. | A real, messy external API. |
| **Architecture tests with bad fixtures** | Extra code to maintain. | A team larger than the number of people who read every pull request. |
| **`Result` for everything** | Verbose at call sites. | Expected failures that are part of the business story. |
| **Specification pattern** | Few reusable rules here. | Rules reused across queries, validation and policies. |

Patterns that I would take to *any* project: value objects for money, quantities and identifiers; small aggregates with real invariants; explicit time and limits as arguments; optimistic concurrency; one error-to-HTTP table.

## Next steps (not implemented here)

- **A real broker** (RabbitMQ, Azure Service Bus, Kafka). Replace the in-memory bus behind `IIntegrationEventBus`; add publisher confirms, dead-letter queues, per-key ordering; re-run the saga tests against it ([exercise 12](11-exercises.md), [extraction checklist](07-integration/modular-monolith-vs-microservices.md)).
- **Observability with OpenTelemetry.** The correlation id already crosses contexts; turn it into traces (`Activity`), metrics for outbox lag, consumer lag and dead letters, and structured logs exported to a collector ([observability.md](06-presentation/observability.md)).
- **Event sourcing for one aggregate.** `StockItem` is a good candidate: its history (reserved, released, replenished) is valuable and the rules are simple. Start with one aggregate and a projection; do not convert the whole system.
- **A CI pipeline.** Restore, `dotnet build -warnaserror`, `dotnet test` (including architecture and docs tests), publish test results and a formatted-code check on every pull request; later add a database provider matrix (SQLite plus the production database) to catch provider-specific behaviour.
- **Production database and migrations**, an inbox/outbox retention job, multi-instance outbox claiming ([exercise 9](11-exercises.md)), authentication and authorization, and a real Catalog.

## Common mistakes in using this repository

- Reading it as a template rather than as a catalogue.
- Skipping the "Common mistakes" and "Exercise" sections, which hold much of the learning.
- Copying the distributed patterns into a single-service app because they look professional.

## Exercise for the reader

Write your own "what would I remove" list for a project you maintain, using the table above as a template. Which row would you delete first, and what evidence would make you put it back?

## Related documents

[Cheat sheet](10-cheat-sheet.md) · [When not to use DDD](09-when-not-to-use-ddd.md) · [Exercises](11-exercises.md) · [Docs index](README.md) · [ADR index](08-decision-records/README.md)
