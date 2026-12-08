# Ports and adapters (hexagonal architecture)

> Question this answers: *how does the Application layer talk to the database, the clock, the catalog and the message bus without knowing any of them?*
> Builds on [clean-architecture-overview.md](../02-architecture/clean-architecture-overview.md) and [ADR-0006](../08-decision-records/adr-0006-repository-interfaces-live-in-the-domain.md).

## Context

The use cases need a lot from the outside world: load and save orders, read the time, look up a price, publish events, write logs. If handlers called EF Core, `DateTime.UtcNow`, an HTTP client and a broker SDK directly, three things would go wrong: they could not be unit-tested without those systems, SQLite (and every other technology) would leak into the layers that [CLAUDE.md](../../CLAUDE.md) says must not know it, and swapping any of them would mean editing business code.

## Decision

The application is a **hexagon**: the business core in the middle, **ports** on its boundary, **adapters** outside plugging into the ports.

- A **port** is an interface owned by the core, named in the core's language for what it *needs* ("give me the current time"), never after a technology.
- A **driving (primary) adapter** *calls* the application (an HTTP endpoint calls `ICommandDispatcher`).
- A **driven (secondary) adapter** is *called by* the application (the SQL repository implements `IOrderRepository`).
- Dependencies point **inwards**: adapters reference the core; the core never references an adapter ([architecture tests](../../tests/Ordering.Architecture.Tests/LayerDependencyTests.cs) enforce it).

```mermaid
flowchart LR
    subgraph Driving["Driving adapters (call the application)"]
        HTTP["HTTP endpoints<br/>Ordering.Api"]
        TESTS["Tests<br/>(also a driver!)"]
    end

    subgraph Hexagon["The hexagon: Ordering.Application + Ordering.Domain"]
        direction TB
        IN1(["ICommandDispatcher"]):::port
        IN2(["IQueryDispatcher"]):::port
        CORE{{"Handlers, decorators, event handlers<br/><br/>Domain: Order, Money, Result, specifications"}}
        OUT1(["IOrderRepository<br/>ICustomerRepository"]):::port
        OUT2(["IOrderReadRepository"]):::port
        OUT3(["IUnitOfWork"]):::port
        OUT4(["IClock<br/>IOrderLimitsProvider"]):::port
        OUT5(["ICatalogPriceProvider"]):::port
        OUT6(["IIntegrationEventPublisher"]):::port
        OUT7(["IApplicationLogger<br/>IDatabaseProbe"]):::port
        IN1 --> CORE
        IN2 --> CORE
        CORE --> OUT1
        CORE --> OUT2
        CORE --> OUT3
        CORE --> OUT4
        CORE --> OUT5
        CORE --> OUT6
        CORE --> OUT7
    end

    subgraph Driven["Driven adapters (called by the application)"]
        EF["EF Core + SQLite repositories,<br/>unit of work, read projections"]
        CLOCK["SystemClock,<br/>OrderLimitsProvider"]
        CAT["CatalogPriceProvider<br/>+ anti-corruption layer"]
        BUS["Outbox writer + poller<br/>(in-memory bus)"]
        LOG["MicrosoftApplicationLogger,<br/>DatabaseProbe"]
    end

    HTTP --> IN1
    HTTP --> IN2
    TESTS --> IN1
    OUT1 --> EF
    OUT2 --> EF
    OUT3 --> EF
    OUT4 --> CLOCK
    OUT5 --> CAT
    OUT6 --> BUS
    OUT7 --> LOG

    classDef port fill:#e6f2ff,stroke:#1f6feb,color:#000
```

### Every port, who defines it, who implements it

| Port | Defined in | Why it exists | Adapter |
|---|---|---|---|
| [`ICommandDispatcher`](../../src/Ordering.Application/Messaging/ICommandDispatcher.cs), [`IQueryDispatcher`](../../src/Ordering.Application/Messaging/IQueryDispatcher.cs) | Application | The single door in (driving) | [`CommandDispatcher`](../../src/Ordering.Application/Messaging/CommandDispatcher.cs) itself; called by Api endpoints |
| [`IOrderRepository`](../../src/Ordering.Domain/Orders/IOrderRepository.cs), [`ICustomerRepository`](../../src/Ordering.Domain/Customers/ICustomerRepository.cs) | **Domain** ([ADR-0006](../08-decision-records/adr-0006-repository-interfaces-live-in-the-domain.md)) | Load and add whole aggregates | [`OrderRepository`](../../src/Ordering.Infrastructure/Persistence/Repositories/OrderRepository.cs), [`CustomerRepository`](../../src/Ordering.Infrastructure/Persistence/Repositories/CustomerRepository.cs) |
| [`IOrderReadRepository`](../../src/Ordering.Application/Abstractions/IOrderReadRepository.cs) | Application | Read model returning DTOs ([cqrs-explained.md](cqrs-explained.md)) | [`OrderReadRepository`](../../src/Ordering.Infrastructure/ReadModel/OrderReadRepository.cs) |
| [`IUnitOfWork`](../../src/Ordering.Application/Abstractions/IUnitOfWork.cs) | Application | "Commit everything this request changed, atomically" (domain events are dispatched inside the save, [ADR-0010](../08-decision-records/adr-0010-domain-events-dispatched-before-commit.md)) | [`EfUnitOfWork`](../../src/Ordering.Infrastructure/Persistence/Repositories/EfUnitOfWork.cs) over [`OrderingDbContext`](../../src/Ordering.Infrastructure/Persistence/OrderingDbContext.cs) |
| [`IClock`](../../src/Ordering.Application/Abstractions/IClock.cs) | Application | Time as an input, so tests are deterministic | [`SystemClock`](../../src/Ordering.Infrastructure/Time/SystemClock.cs) (exists) |
| [`IOrderLimitsProvider`](../../src/Ordering.Application/Abstractions/IOrderLimitsProvider.cs) | Application | The configured value of INV-ORD-04 | [`OrderLimitsProvider`](../../src/Ordering.Infrastructure/OrderLimitsProvider.cs) (configuration) |
| [`ICatalogPriceProvider`](../../src/Ordering.Application/Abstractions/ICatalogPriceProvider.cs) | Application | Ordering does not own prices; anti-corruption seam to Catalog | [CatalogPriceProvider](../../src/Ordering.Infrastructure/AntiCorruption/CatalogPriceProvider.cs) (in-memory Catalog stand-in) |
| [`IIntegrationEventPublisher`](../../src/Ordering.Application/Abstractions/IIntegrationEventPublisher.cs) | Application | Tell other contexts ([domain-events-vs-integration-events.md](domain-events-vs-integration-events.md)) | [OutboxIntegrationEventPublisher](../../src/Ordering.Infrastructure/Persistence/Outbox/OutboxIntegrationEventPublisher.cs) (writes the outbox row) |
| [`IApplicationLogger`](../../src/Ordering.Application/Abstractions/IApplicationLogger.cs) | Application | Logging without a logging package | [`MicrosoftApplicationLogger`](../../src/Ordering.Api/Composition/MicrosoftApplicationLogger.cs) (exists) |
| [`IDatabaseProbe`](../../src/Ordering.Application/Abstractions/IDatabaseProbe.cs) | Application | Health check (from the skeleton phase) | [`DatabaseProbe`](../../src/Ordering.Infrastructure/Persistence/DatabaseProbe.cs) (exists) |

`IOrderLimitsProvider` is a port we added to the four named in the brief: the limit is configuration, so it must enter through a port, exactly like time ([ADR-0004](../08-decision-records/adr-0004-outside-values-enter-as-arguments.md)). `IApplicationLogger` exists because Application may not reference a logging package.

### Two small tricks worth noticing

- **`IServiceProvider` is the only container-shaped thing Application touches**, and it is part of the base class library. The dispatcher asks it for handlers; the Api's real container answers. No DI package is referenced ([`ServiceProviderExtensions`](../../src/Ordering.Application/Messaging/ServiceProviderExtensions.cs)).
- **Wiring lives in the Api**, not the Application ([`AddApplication`](../../src/Ordering.Api/Composition/ApplicationServiceCollectionExtensions.cs)), because choosing concrete classes is composition. [`ApplicationCompositionTests`](../../tests/Ordering.Api.IntegrationTests/ApplicationCompositionTests.cs) builds the real container with stubs for the unfinished ports and proves every command has a handler and a validator.

## Why

- **Testability.** Every port has a fake of a few lines in [Fakes.cs](../../tests/Ordering.Application.UnitTests/Support/Fakes.cs). The 74 Application tests need no database, no network, no clock, no mocking library.
- **Swappable technology.** SQLite today, another database tomorrow: write a new adapter; handlers and the Domain do not change ([ADR-0001](../08-decision-records/adr-0001-sqlite-instead-of-postgres.md)).
- **The core owns the language.** `ICatalogPriceProvider.FindAsync(ProductId)` returns *our* `CatalogProduct`; the Catalog's vocabulary stays on the other side of the adapter.

## Alternatives considered

- **Handlers use `DbContext` and `HttpClient` directly.** Less code today; no unit tests without infrastructure, and the isolation rules in CLAUDE.md become impossible.
- **Port interfaces next to their adapters (in Infrastructure).** Then Application must reference Infrastructure: the dependency rule is inverted.
- **One fat `IInfrastructure` interface.** Easy to inject, impossible to fake sensibly, and it hides what each use case actually needs.
- **A generic `IRepository<T>`.** See ADR-0006.

## Trade-offs

- Every external capability costs an interface, a fake, and an adapter.
- A port that is too close to the technology (`IDbContext`) is a technology in disguise; too abstract and the adapter becomes the real decision-maker. Sizing ports to *what the use case needs* is judgement, not a formula.
- Ports in two places: repositories in the Domain, everything else in Application. The rule is "a port that speaks only domain language and aggregates belongs to the Domain; one that speaks use-case language (DTOs, publishing, time) belongs to the Application".

## Common mistakes

- **Naming a port after its technology** (`ISqliteOrderStore`, `IRabbitPublisher`). Name what the application needs. An architecture test already polices SQLite names ([ProviderIsolationTests](../../tests/Ordering.Architecture.Tests/ProviderIsolationTests.cs)).
- **Leaking adapter types through the port** (`IQueryable`, `DbSet`, `HttpResponseMessage`).
- **Putting logic in an adapter.** An adapter translates and delegates; a business rule inside `EfOrderRepository` is invisible to the Domain tests.
- **Registering adapters in the Application layer.** Only the composition root knows which adapter is in use.
- **Forgetting that tests are a driving adapter too.** If your test has to reach around the dispatcher to do something, your driving port is missing a capability.

## Exercise for the reader

1. Write `InMemoryIntegrationEventPublisher`, a driven adapter that stores published events in a list and exposes them. Which existing fake does it resemble? Why might you want it *outside* the test project?
2. Add a port `INotificationSender` that e-mails the customer when an order ships. Where do the interface, the domain-event handler, and the adapter go? Which architecture rules would catch you if you put the SMTP code in the handler?
3. Look at `IOrderLimitsProvider`. Could it have been a plain constructor parameter (`decimal maxTotal`) on the handlers instead? Argue both sides, then check what ADR-0004 says about configuration that can change while the app runs.

## Related documents

[ADR-0006](../08-decision-records/adr-0006-repository-interfaces-live-in-the-domain.md) · [Clean Architecture overview](../02-architecture/clean-architecture-overview.md) · [CQRS explained: what we did, what more exists, and when not to](cqrs-explained.md) · [ADR-0010](../08-decision-records/adr-0010-domain-events-dispatched-before-commit.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)
