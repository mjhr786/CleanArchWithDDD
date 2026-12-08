# When not to use DDD and Clean Architecture

> Question this answers: *is all this machinery worth it for my project?* Honest answer: often not.

This repository is deliberately *over-built* for an order-management demo so that every pattern can be seen working. That is right for a course and wrong for most applications. Use this page to decide what to take home.

## When it is overkill

| Situation | Why the patterns do not pay | What to do instead |
|---|---|---|
| **CRUD over a table** (admin screens, reference data) | There are no rules to protect, so there is no domain model to build. An aggregate with only getters and setters is an anemic model with extra steps. | Minimal API or MVC straight onto EF Core, validation attributes, done. |
| **Reporting and dashboards** | The work is queries, joins and aggregation. A repository that returns aggregates is the wrong shape. | Plain SQL or EF projections; views; a read database. We do this ourselves for the read side ([ADR-0008](08-decision-records/adr-0008-reads-bypass-the-aggregate.md)). |
| **Thin integration apps** (move data from A to B, map and forward) | The "domain" is somebody else's model. The risk is the integration, not the rules. | A pipeline or worker with explicit mapping, retries, idempotency. An anti-corruption layer is useful, aggregates are not. |
| **Prototypes and short-lived tools** | You will throw it away before the structure pays back. | One project, folders, no abstractions. |
| **A domain nobody can explain** | DDD needs conversations with people who know the business. Without them you model your guesses. | Learn the domain first, or keep the code simple. |
| **A tiny team that owns everything for a short time** | Many of the benefits are about coordinating people and keeping change cheap over years. | Revisit when the team or the lifetime grows. |

DDD pays when **the rules are complex and change often**, and when a wrong state is expensive: pricing, eligibility, state machines, money, stock, contracts.

## Signs of over-engineering

- A feature needs five files and every one is a pass-through.
- Interfaces with exactly one implementation and no test that needs the seam (a port to a *real* external boundary is different).
- Handlers that only call `repository.Add` and `Save`, wrapped in a command, validator, decorator and DTO.
- Aggregates with no invariants; "domain events" nobody consumes.
- Mapping layers between identical shapes.
- Architecture tests that guard a structure nobody would have broken.
- New joiners cannot find where a rule lives, because the rule is spread across many small pieces.
- "We might need to swap the database" justifying a layer, with no such plan.

A useful test: delete the abstraction in your head. If the code gets *shorter and no less safe*, it was not paying for itself.

## What each layer and abstraction costs here

All counts below are **non-blank, non-comment, non-brace code lines**, measured on the `AddOrderLine` feature as it stands. Re-count any time with the one-liner at the end of the section.

| Piece (one feature: *add a line to a draft order*) | File | Code lines |
|---|---|---|
| HTTP endpoint (route, OpenAPI metadata, bind, dispatch, map `Result`) | [AddOrderLine.cs (Api)](../src/Ordering.Api/Endpoints/Orders/AddOrderLine.cs) | 25 |
| Request and response records | [OrderRequests.cs](../src/Ordering.Api/Contracts/OrderRequests.cs), [OrderResponses.cs](../src/Ordering.Api/Contracts/OrderResponses.cs) | 2 |
| Command, validator and handler | [AddOrderLine.cs (Application)](../src/Ordering.Application/Orders/Commands/AddOrderLine.cs) | 34 |
| Domain behaviour and its rules | `Order.AddLine` in [Order.cs](../src/Ordering.Domain/Orders/Order.cs) | 29 |
| **Production code for the feature** | 4 files touched | **about 90** |
| Application handler tests (5 tests) | [CommandHandlerTests.cs](../tests/Ordering.Application.UnitTests/Orders/CommandHandlerTests.cs) | about 46 |
| Domain and API tests for the same behaviour | domain unit tests, [ProblemDetailsTests.cs](../tests/Ordering.Api.IntegrationTests/ProblemDetailsTests.cs) | more |

Where do those 90 lines go?

| Kind | Lines (approx.) | Share |
|---|---|---|
| **The business rules** (editable state, duplicate SKU, currency, order limit, total) | 12 | 13% |
| Looking things up and translating (order, quantity, catalog product, limits) | 15 | 17% |
| **Ceremony** that exists because of the architecture: endpoint metadata and mapping, command and validator types, `Result` plumbing, argument guards | about 60 | 70% |

So a feature costs roughly **seven lines of ceremony per line of business rule**. For a rule like INV-ORD-03 that is a good trade, because the aggregate guarantees it can never be bypassed. For "add a comment to a ticket" it would be a bad one.

What the ceremony *buys*:

| Abstraction | Cost | What it buys | Smell if you did not need it |
|---|---|---|---|
| Strongly typed ids ([ADR-0017](08-decision-records/adr-0017-strongly-typed-ids.md)) | one file each, converters, conversions at the edges | no swapped arguments | ids used in one place only |
| `Result` instead of exceptions ([ADR-0005](08-decision-records/adr-0005-result-for-expected-failures-exceptions-for-bugs.md)) | every call site checks `IsFailure` | failures visible in signatures, cheap | handlers that only forward `Result` |
| Command/handler/dispatcher/decorators ([ADR-0007](08-decision-records/adr-0007-explicit-dispatcher-and-decorator-pipeline.md)) | a type per use case plus a pipeline | cross-cutting concerns in one place, one use case = one test | one decorator, one handler |
| Repository + unit of work ([ADR-0006](08-decision-records/adr-0006-repository-interfaces-live-in-the-domain.md)) | interface, adapter, fake for tests | aggregates loaded and saved as a unit; fast tests | `GetAll()` returning `IQueryable` |
| Separate read side ([ADR-0008](08-decision-records/adr-0008-reads-bypass-the-aggregate.md)) | a second set of types | queries shaped for screens | one-to-one copy of the aggregate |
| ProblemDetails mapping ([ADR-0012](08-decision-records/adr-0012-error-mapping-and-problem-details.md)) | a table row per error code | consistent, documented errors | a single generic error |
| Outbox + inbox + saga ([ADR-0019](08-decision-records/adr-0019-transactional-outbox.md), [ADR-0022](08-decision-records/adr-0022-inbox-for-idempotent-consumers.md), [ADR-0016](08-decision-records/adr-0016-orchestrated-saga-inbox-and-timeout.md)) | two tables per context, a processor, a state machine | no lost or doubled messages between contexts | only one context, nobody else listens |
| Separate contexts and databases ([ADR-0023](08-decision-records/adr-0023-modular-monolith-with-a-database-per-context.md)) | duplicated base types, contracts, tests | extractable boundaries | one team, one table set, no pressure |
| Architecture tests ([architecture-tests.md](02-architecture/architecture-tests.md)) | rules, bad fixtures | structure that survives turnover | rules nobody would break |

To recount the feature yourself (PowerShell or bash):

```text
# non-blank lines of the endpoint and the application file
grep -vc '^\s*$' src/Ordering.Api/Endpoints/Orders/AddOrderLine.cs src/Ordering.Application/Orders/Commands/AddOrderLine.cs
```

## Applying the patterns to an existing (brownfield) .NET codebase

Do not rewrite. Introduce the patterns where they remove pain, one at a time.

1. **Characterization tests first.** Before touching anything, write tests that pin down what the code *currently does* (inputs and outputs, including the odd cases). They are your safety net; they may encode bugs, and that is fine until you decide to change them. Cover the one area you will change, not the whole system.
2. **Start with value objects.** Replace primitive obsession (`decimal price`, `string sku`, `Guid customerId`) with `Money`, `Sku`, typed ids. It is local, safe, makes illegal values unrepresentable, and needs no architecture change. See [entities-vs-value-objects.md](03-domain-layer/entities-vs-value-objects.md).
3. **Pick one aggregate with real rules** (the thing that has bugs about state or totals) and move its rules into it, keeping the old entry points as thin callers. See [aggregates-and-consistency-boundaries.md](03-domain-layer/aggregates-and-consistency-boundaries.md). Leave the other 95% of the system alone.
4. **Wrap the legacy database with an anti-corruption layer.** The legacy schema and stored procedures keep their shape; a repository and a translator present them as your model ([anti-corruption-layer.md](05-infrastructure/anti-corruption-layer.md)). You are then free to change either side.
5. **Strangle, do not replace.** Route new features (or one endpoint at a time) to the new code behind the same URL; the old code keeps serving the rest. Delete old paths when traffic and tests say they are dead.
6. **Add the plumbing only when the pain appears:** a use-case class when a controller gets fat; the outbox when you first lose a message; an inbox when you first see a duplicate; separate read models when queries fight aggregates.
7. **Enforce the new rules with a test as soon as there is a rule** (one architecture test is cheaper than many code reviews).
8. **Measure.** If a change did not reduce bug rate, review time or lead time for that area, stop spreading it.

## Team readiness

- **Domain access:** can you get an hour a week with someone who knows the business? Without it, skip DDD's strategic half.
- **Shared vocabulary:** is the team willing to name things in the business's words and rename when the language changes?
- **Skills and patience:** the patterns have a learning curve (Result, async messaging, eventual consistency). Budget for pairing and for a few "why is it like this" documents like this one.
- **Review culture:** rules are only as strong as the habit of testing them. Someone has to care about the architecture tests.
- **Operations maturity:** messaging, saga and multiple databases need monitoring and runbooks. If you cannot yet see a stuck outbox ([observability.md](06-presentation/observability.md)), do not add one.
- **Time horizon:** the investment pays over years of change. For a six-month project the payoff may never arrive.
- **Honest scope:** adopt the *tactical* patterns (value objects, small aggregates, Result) widely if they help; adopt the *distributed* ones (outbox, inbox, saga, separate databases) only for real boundaries.

## Common mistakes

- Treating the whole repository as a template. It is a catalogue.
- Starting with the infrastructure (events, saga, outbox) before there is a rule worth protecting.
- Splitting into contexts by technical layer or by team politics instead of by language.
- "Clean Architecture" as a folder structure with no dependency rule enforced.
- Measuring success by pattern count.

## Exercise for the reader

Pick a feature from a codebase you know. Count its code lines, mark which carry a business rule, and list which of the abstractions above it would need. Which two would you adopt first, and which test would you write before touching it?

## Related documents

[Retrospective](13-retrospective.md) · [Cheat sheet](10-cheat-sheet.md) · [Anemic vs rich domain model](03-domain-layer/anemic-vs-rich-domain-model.md) · [Modular monolith vs microservices](07-integration/modular-monolith-vs-microservices.md) · [ADR-0002](08-decision-records/adr-0002-clean-architecture-solution-layout.md)
