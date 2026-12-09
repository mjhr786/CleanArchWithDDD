# Documentation index

This folder explains **why** the code is shaped the way it is. It is written for a .NET developer learning DDD and Clean Architecture, so every document points at real files and classes in this repo rather than generic theory. Standing project rules live in [../CLAUDE.md](../CLAUDE.md); the project overview and quick start are in the [root README](../README.md).

## Environment constraint

The project runs with **only the .NET SDK and NuGet packages**: no Docker, no external services, no global tools. The database is **SQLite** (`Microsoft.EntityFrameworkCore.Sqlite`), and integration tests use SQLite in-memory with a shared open connection. PostgreSQL appears in the docs only as the *production alternative* that each SQLite compromise is compared with. Domain and Application know nothing about SQLite. See [ADR-0001](08-decision-records/adr-0001-sqlite-instead-of-postgres.md) and [sqlite-vs-production-database.md](05-infrastructure/sqlite-vs-production-database.md).

## Prerequisites

- Comfortable with C# and .NET. The course was written for a developer with 12+ years of experience who is new to DDD.
- The **.NET 10 SDK** (`dotnet --version`) and a text editor. Nothing else is installed or needed.
- Basic EF Core, ASP.NET Core Minimal APIs, dependency injection and xUnit. Prior DDD, messaging or CQRS knowledge is *not* needed.
- Helpful: keep the repository open in an editor; every document links to the file it explains.

## How the time estimates work

*Reading* is the document's word count at about 180 words per minute (technical text, rounded to 5 minutes). *Hands-on* is the time to do the document's own "Exercise for the reader" or to open the linked code and run the linked tests. Real time varies; treat the numbers as a planning aid.

## Recommended reading order

Read modules 01 to 07 in order, and inside a module follow the table order. Modules 08 to 13 are reference and reflection. Use the [cheat sheet](10-cheat-sheet.md) whenever you need to find a pattern again.

### 01 Strategic design

**Prerequisites:** general software experience.

| Document | About | Reading | Hands-on |
|---|---|---|---|
| [how-to-read-this-section.md](01-strategic-design/how-to-read-this-section.md) | How to read this section (for N-tier / CRUD developers) | 5 min | 10 min |
| [domain-overview.md](01-strategic-design/domain-overview.md) | Domain overview: Ordering | 5 min | 10 min |
| [ubiquitous-language.md](01-strategic-design/ubiquitous-language.md) | Ubiquitous language: Ordering | 10 min | 10 min |
| [event-storming.md](01-strategic-design/event-storming.md) | Event storming: Ordering (big picture) | 10 min | 20 min |
| [bounded-contexts-and-context-map.md](01-strategic-design/bounded-contexts-and-context-map.md) | Bounded contexts and context map | 5 min | 10 min |
| [aggregates-and-invariants.md](01-strategic-design/aggregates-and-invariants.md) | Aggregates and invariants | 10 min | 10 min |

**Module total:** about 45 min reading + 1 h 10 min hands-on.

**After this module you will be able to** run an event-storming session for a small domain, write a ubiquitous-language glossary, draw a context map with relationship types, and name the invariants an aggregate must protect before writing any code.

### 02 Architecture

**Prerequisites:** module 01 (at least *how to read*), basic .NET project structure.

| Document | About | Reading | Hands-on |
|---|---|---|---|
| [clean-architecture-overview.md](02-architecture/clean-architecture-overview.md) | Clean Architecture overview | 5 min | 10 min |
| [solution-structure.md](02-architecture/solution-structure.md) | Solution structure | 5 min | 10 min |
| [architecture-tests.md](02-architecture/architecture-tests.md) | Architecture tests | 10 min | 25 min |

**Module total:** about 20 min reading + 45 min hands-on.

**After this module you will be able to** explain and apply the dependency rule, lay out a solution into Domain, Application, Infrastructure and a composition root, and turn a structural rule into a failing test (and prove the test can fail).

### 03 Domain layer

**Prerequisites:** module 02, C# records and immutability.

| Document | About | Reading | Hands-on |
|---|---|---|---|
| [entities-vs-value-objects.md](03-domain-layer/entities-vs-value-objects.md) | Entities vs value objects | 5 min | 10 min |
| [aggregates-and-consistency-boundaries.md](03-domain-layer/aggregates-and-consistency-boundaries.md) | Aggregates and consistency boundaries | 5 min | 10 min |
| [result-vs-exceptions.md](03-domain-layer/result-vs-exceptions.md) | Result vs exceptions | 5 min | 10 min |
| [domain-events.md](03-domain-layer/domain-events.md) | Domain events | 5 min | 10 min |
| [domain-services-and-specifications.md](03-domain-layer/domain-services-and-specifications.md) | Domain services and specifications | 5 min | 10 min |
| [anemic-vs-rich-domain-model.md](03-domain-layer/anemic-vs-rich-domain-model.md) | Anemic vs rich domain model | 5 min | 10 min |

**Module total:** about 30 min reading + 1 h 00 min hands-on.

**After this module you will be able to** model value objects and strongly typed ids, design a small aggregate with a state machine, choose between `Result` and exceptions, raise domain events, and unit-test rules without any infrastructure.

### 04 Application layer

**Prerequisites:** module 03, dependency injection basics.

| Document | About | Reading | Hands-on |
|---|---|---|---|
| [use-cases-and-handlers.md](04-application-layer/use-cases-and-handlers.md) | Use cases and handlers | 10 min | 20 min |
| [cqrs-explained.md](04-application-layer/cqrs-explained.md) | CQRS explained: what we did, what more exists, and when not to | 5 min | 10 min |
| [validation-strategy.md](04-application-layer/validation-strategy.md) | Validation strategy: three levels | 5 min | 10 min |
| [ports-and-adapters.md](04-application-layer/ports-and-adapters.md) | Ports and adapters (hexagonal architecture) | 5 min | 10 min |
| [domain-events-vs-integration-events.md](04-application-layer/domain-events-vs-integration-events.md) | Domain events vs integration events | 5 min | 10 min |

**Module total:** about 30 min reading + 1 h 00 min hands-on.

**After this module you will be able to** write a command and handler that only orchestrate, build a dispatcher with a decorator pipeline, separate reads from writes, place validation at the right level, and define ports in your own words.

### 05 Infrastructure

**Prerequisites:** module 04, EF Core and transactions.

| Document | About | Reading | Hands-on |
|---|---|---|---|
| [persistence-ignorance-and-ef-mapping.md](05-infrastructure/persistence-ignorance-and-ef-mapping.md) | Persistence ignorance and the EF Core mapping | 10 min | 10 min |
| [repository-and-unit-of-work.md](05-infrastructure/repository-and-unit-of-work.md) | Repositories and the unit of work | 5 min | 10 min |
| [optimistic-concurrency.md](05-infrastructure/optimistic-concurrency.md) | Optimistic concurrency | 5 min | 20 min |
| [outbox-pattern.md](05-infrastructure/outbox-pattern.md) | The transactional outbox | 10 min | 20 min |
| [anti-corruption-layer.md](05-infrastructure/anti-corruption-layer.md) | The anti-corruption layer (Catalog adapter) | 5 min | 10 min |
| [sqlite-vs-production-database.md](05-infrastructure/sqlite-vs-production-database.md) | SQLite here, a server database in production | 5 min | 10 min |

**Module total:** about 40 min reading + 1 h 20 min hands-on.

**After this module you will be able to** map a rich model with EF Core without polluting the Domain, implement repositories and a unit of work, detect lost updates, write a transactional outbox, wrap an external model in an anti-corruption layer, and list what changes on a real database.

### 06 Presentation

**Prerequisites:** modules 04 and 05, Minimal APIs and HTTP status codes.

| Document | About | Reading | Hands-on |
|---|---|---|---|
| [request-lifecycle.md](06-presentation/request-lifecycle.md) | The life of one request: `POST /api/v1/orders/{id}/submit` | 15 min | 30 min |
| [thin-endpoints-fat-domain.md](06-presentation/thin-endpoints-fat-domain.md) | Thin endpoints, fat domain | 10 min | 10 min |
| [error-handling-and-problem-details.md](06-presentation/error-handling-and-problem-details.md) | Error handling and ProblemDetails | 10 min | 10 min |
| [idempotency.md](06-presentation/idempotency.md) | Idempotency: making a retried POST safe | 10 min | 10 min |
| [observability.md](06-presentation/observability.md) | Observability: correlation ids, logs and health checks | 10 min | 10 min |

**Module total:** about 55 min reading + 1 h 10 min hands-on.

**After this module you will be able to** write thin Minimal API endpoints, map every failure to RFC 9457 problem details from one table, make a POST safe to retry, and give a service correlation ids and meaningful health checks.

### 07 Integration

**Prerequisites:** modules 05 and 06.

| Document | About | Reading | Hands-on |
|---|---|---|---|
| [bounded-context-integration.md](07-integration/bounded-context-integration.md) | Bounded-context integration: Ordering talks to Inventory | 5 min | 10 min |
| [saga-and-eventual-consistency.md](07-integration/saga-and-eventual-consistency.md) | Saga and eventual consistency: submitting an order | 5 min | 25 min |
| [inbox-idempotency.md](07-integration/inbox-idempotency.md) | Inbox and idempotent consumers | 5 min | 20 min |
| [multi-database-on-sqlite.md](07-integration/multi-database-on-sqlite.md) | One database per context, on SQLite | 5 min | 10 min |
| [modular-monolith-vs-microservices.md](07-integration/modular-monolith-vs-microservices.md) | Modular monolith versus microservices | 5 min | 10 min |

**Module total:** about 25 min reading + 1 h 15 min hands-on.

**After this module you will be able to** connect two bounded contexts through published contracts, design a saga with compensation and a timeout, make consumers idempotent, test asynchronous flows deterministically, and plan the extraction of a module into a service.

**Modules 01 to 07 together:** about 4 h 05 min reading and 7 h 40 min hands-on, before the exercises.

### Reference and reflection (08 to 13)

| Document | About | Reading | Hands-on |
|---|---|---|---|
| [README.md](08-decision-records/README.md) | Index of 23 architecture decision records, each linking to the code it governs | 5 min | 0 min |
| [09-when-not-to-use-ddd.md](09-when-not-to-use-ddd.md) | Honest limits, the measured cost of one feature, brownfield adoption | 10 min | 15 min |
| [10-cheat-sheet.md](10-cheat-sheet.md) | Every pattern: purpose, location in this repo, smell when misused | 5 min | 15 min |
| [11-exercises.md](11-exercises.md) | Twelve progressive exercises without solutions | 10 min | 25 h (all twelve; 1 to 4 h each) |
| [12-keeping-docs-honest.md](12-keeping-docs-honest.md) | How the docs tests keep links and type names true | 5 min | 15 min |
| [13-retrospective.md](13-retrospective.md) | What was easy, hard, over-engineered; next steps | 5 min | 15 min |
| [14-interview-questions.md](14-interview-questions.md) | Interview preparation: about 65 questions with short answers, follow-ups and code proof; style comparison, SOLID, context-map patterns, contrast glossary | 45 min | 2 h (say the answers aloud) |
| [reviews/review-modular-monolith.md](reviews/review-modular-monolith.md) | Skeptical design review of Ordering + Inventory: 17 findings with file/line, why, fix (no code changed) | 20 min | 30 min |
| [reviews/review-interview-readiness.md](reviews/review-interview-readiness.md) | Can a reader answer DDD / Clean Architecture interview questions? 12 findings: stale spots, missing comparisons and vocabulary | 15 min | 20 min |

**After modules 08 to 13 you will be able to** decide which patterns a given project actually needs, justify each with an ADR, recognise over-engineering, and keep documentation and code in agreement.

## If you only have 2 hours

Five documents, in this order, then 30 minutes in the code and a run. The reading is about 40 min; with the code session that is roughly 70 minutes, which leaves time for one or two exercises.

| # | Document | Why this one | Reading |
|---|---|---|---|
| 1 | [how-to-read-this-section.md](01-strategic-design/how-to-read-this-section.md) | CRUD versus DDD on one worked example: what changes in how you think | 5 min |
| 2 | [clean-architecture-overview.md](02-architecture/clean-architecture-overview.md) | The dependency rule and the layers: the skeleton everything else hangs on | 5 min |
| 3 | [request-lifecycle.md](06-presentation/request-lifecycle.md) | One request through every layer, with the file and the architecture rule at each step | 15 min |
| 4 | [saga-and-eventual-consistency.md](07-integration/saga-and-eventual-consistency.md) | What happens when two contexts must agree without a shared transaction | 5 min |
| 5 | [09-when-not-to-use-ddd.md](09-when-not-to-use-ddd.md) | When to leave most of this out: the cost per feature and how to start small | 10 min |

Then, 30 minutes:

1. Open [Order.cs](../src/Ordering.Domain/Orders/Order.cs) and read `AddLine`; run `dotnet test tests/Ordering.Domain.UnitTests`.
2. Run `dotnet test tests/Ordering.Architecture.Tests`, then break a rule on purpose ([exercise 6](11-exercises.md)).
3. Run the API and click through the happy path in [ordering.http](../src/Ordering.Api/requests/ordering.http) (see [root README](../README.md)); the order ends up **Confirmed** by the Inventory saga a few seconds after submit.

Keep the [cheat sheet](10-cheat-sheet.md) open as your map.

## Read the code in this order

Read each file with its test beside it. One line says why.

| # | File | Why now |
|---|---|---|
| 1 | [Money.cs](../src/Ordering.Domain/Shared/Money.cs) | The smallest complete value object: immutable, self-validating, equality by value |
| 2 | [OrderId.cs](../src/Ordering.Domain/Orders/OrderId.cs) | A strongly typed id in ten lines |
| 3 | [Result.cs](../src/Ordering.Domain/Results/Result.cs) | The failure-as-value type every layer returns |
| 4 | [Order.cs](../src/Ordering.Domain/Orders/Order.cs) | The aggregate root: invariants, events, the only way to change an order |
| 5 | [OrderStateMachine.cs](../src/Ordering.Domain/Orders/OrderStateMachine.cs) | Legal transitions in one table |
| 6 | [StateMachineTests.cs](../tests/Ordering.Domain.UnitTests/Orders/StateMachineTests.cs) | What a pure domain test looks like: no mocks, no database |
| 7 | [CommandDispatcher.cs](../src/Ordering.Application/Messaging/CommandDispatcher.cs) and [Pipelines.cs](../src/Ordering.Application/Messaging/Pipelines.cs) | The mediator we wrote ourselves and the single place decorator order lives |
| 8 | [AddOrderLine.cs](../src/Ordering.Application/Orders/Commands/AddOrderLine.cs) | One use case: command, validator, handler. Orchestrates, never decides |
| 9 | [IUnitOfWork.cs](../src/Ordering.Application/Abstractions/IUnitOfWork.cs) | A port, named for what the application needs |
| 10 | [OrderingDbContext.cs](../src/Ordering.Infrastructure/Persistence/OrderingDbContext.cs) | Where domain events are dispatched inside the save |
| 11 | [OrderConfiguration.cs](../src/Ordering.Infrastructure/Persistence/Configurations/OrderConfiguration.cs) | How a rich model maps to tables without touching the Domain |
| 12 | [SqliteVersionTokens.cs](../src/Ordering.Infrastructure/Persistence/SqliteSpecific/SqliteVersionTokens.cs) | The provider-specific code, isolated and marked |
| 13 | [OutboxIntegrationEventPublisher.cs](../src/Ordering.Infrastructure/Persistence/Outbox/OutboxIntegrationEventPublisher.cs) and [OutboxProcessor.cs](../src/Ordering.Infrastructure/Persistence/Outbox/OutboxProcessor.cs) | The two halves of the outbox: write in the transaction, deliver later |
| 14 | [AddOrderLine.cs (Api)](../src/Ordering.Api/Endpoints/Orders/AddOrderLine.cs) and [ErrorHttpMapping.cs](../src/Ordering.Api/Http/ErrorHttpMapping.cs) | A thin endpoint and the one error table |
| 15 | [Program.cs](../src/Ordering.Api/Program.cs) | The composition root: the only place that knows everything |
| 16 | [IntegrationEvent.cs](../src/Shared.Contracts/IntegrationEvent.cs) and [OrderSubmittedIntegrationEvent.cs](../src/Shared.Contracts/Ordering/OrderSubmittedIntegrationEvent.cs) | The published language between contexts |
| 17 | [StockReservationService.cs](../src/Inventory.Domain/Reservations/StockReservationService.cs) | The all-or-nothing reservation (the documented exception to one aggregate per transaction) |
| 18 | [OrderFulfillmentProcess.cs](../src/Ordering.Application/Fulfillment/OrderFulfillmentProcess.cs) | The saga as one readable class |
| 19 | [InboxIntegrationEventHandler.cs](../src/Ordering.Application/Messaging/Decorators/InboxIntegrationEventHandler.cs) | Idempotent consumption as a decorator |
| 20 | [FulfillmentFlowTests.cs](../tests/Integration.Tests/FulfillmentFlowTests.cs) | The whole distributed flow, tested without waiting |
| 21 | [ModularMonolithTests.cs](../tests/Ordering.Architecture.Tests/ModularMonolithTests.cs) | The boundaries as failing tests |

## Decision records

All 23 records, with status and date, are indexed in [08-decision-records/README.md](08-decision-records/README.md). Each follows **Context, Decision, Why, Alternatives considered, Consequences (older records call it Trade-offs), Common mistakes**, plus *What would change in production* where the teaching version simplifies.

Rules for every document here: link to real files with relative paths, and never link to a file that does not exist ([docs tests](12-keeping-docs-honest.md) enforce it).

## Running it

```text
dotnet restore
dotnet build
dotnet test
dotnet run --project src/Ordering.Api      then open http://localhost:5080/health/ready
```

Details, the SQLite file locations and how to reset the database: [root README](../README.md).

## Related documents

[Root README](../README.md) · [Cheat sheet](10-cheat-sheet.md) · [Exercises](11-exercises.md) · [ADR index](08-decision-records/README.md)
