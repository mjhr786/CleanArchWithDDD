# Repositories and the unit of work

> Question this answers: *what does a repository return, why does it never return `IQueryable`, and why is there no `UnitOfWork` class wrapping the DbContext?*
> Builds on [ADR-0006](../08-decision-records/adr-0006-repository-interfaces-live-in-the-domain.md) (interfaces live in the Domain) and [use-cases-and-handlers.md](../04-application-layer/use-cases-and-handlers.md) (the unit-of-work decorator).

## Context

A command handler needs to load an aggregate, call a behaviour method and make the change permanent, without knowing about SQL. And a screen needs to show orders without paying for aggregates. Two different needs, two different shapes of code.

## Decision

**Write side** (aggregates in, aggregates out):

- [`IOrderRepository`](../../src/Ordering.Domain/Orders/IOrderRepository.cs) and [`ICustomerRepository`](../../src/Ordering.Domain/Customers/ICustomerRepository.cs) are declared in the Domain. [`OrderRepository`](../../src/Ordering.Infrastructure/Persistence/Repositories/OrderRepository.cs) and [`CustomerRepository`](../../src/Ordering.Infrastructure/Persistence/Repositories/CustomerRepository.cs) implement them over the DbContext.
- They return **whole aggregates** (`Order` with its lines) or a list of them for a **specification**. They have `Add`, no `Update` and no `Save`.
- They never return `IQueryable`. [`Repositories_and_read_adapters_never_expose_IQueryable`](../../tests/Ordering.Architecture.Tests/ProviderIsolationTests.cs) scans Domain, Application and Infrastructure; the rule is proven against a deliberately bad adapter ([`BadQueryableAdapter`](../../tests/Ordering.Architecture.Tests/Fixtures/BadInfrastructureTypes.cs)).

**Unit of work** (one command = one save = one transaction):

- The `OrderingDbContext` **is** the unit of work: it tracks every aggregate loaded or added in the request and writes them in a single transaction on `SaveChangesAsync`.
- [`EfUnitOfWork`](../../src/Ordering.Infrastructure/Persistence/Repositories/EfUnitOfWork.cs) only adapts that to the Application port [`IUnitOfWork`](../../src/Ordering.Application/Abstractions/IUnitOfWork.cs) (`CommitAsync` returning a `Result`) and translates `DbUpdateConcurrencyException` into [`ConcurrencyConflict`](../../src/Ordering.Application/Errors/ApplicationErrors.cs). The Application's [`UnitOfWorkCommandDecorator`](../../src/Ordering.Application/Messaging/Decorators/UnitOfWorkCommandDecorator.cs) calls it once, after the handler succeeded.

**Read side** is separate: [`OrderReadRepository`](../../src/Ordering.Infrastructure/ReadModel/OrderReadRepository.cs) in the `ReadModel` folder and namespace, projections only (see [ADR-0008](../08-decision-records/adr-0008-reads-bypass-the-aggregate.md)).

What happens inside `CommitAsync` is covered in [outbox-pattern.md](outbox-pattern.md) and [ADR-0010](../08-decision-records/adr-0010-domain-events-dispatched-before-commit.md): dispatch domain events, stamp, bump versions, one `SaveChanges`.

```mermaid
sequenceDiagram
    participant D as Command pipeline
    participant H as Handler
    participant R as OrderRepository
    participant C as OrderingDbContext (the unit of work)
    participant U as EfUnitOfWork
    D->>H: HandleAsync(command)
    H->>R: GetByIdAsync(id)
    R->>C: query + Include(Lines)  (order is now tracked)
    H->>H: order.Submit(...)  (aggregate decides)
    H-->>D: Result.Success
    D->>U: CommitAsync()
    U->>C: SaveChangesAsync()  (ONE transaction)
    C-->>U: saved / DbUpdateConcurrencyException
    U-->>D: Result.Success / Failure(ConcurrencyConflict)
```

## Why

- **No `IQueryable`.** A repository is the one place that knows *how* aggregates are fetched. An `IQueryable` handed outwards lets every caller add `Where`, `Include`, `OrderBy` and `ToList`, so query shape, loading strategy and even SQL cost spread across the code base; the repository becomes a thin pass-through to the DbContext and persistence knowledge leaks into handlers (and the Application would need an EF reference to compose it). Callers say **what** they want with a specification; the repository decides **how**.
- **No `Update`/`Save` on the repository.** The tracker already knows what changed; an `Update(order)` method invites "save after every line" and many transactions per command. One save per command is what makes a command atomic.
- **No custom `UnitOfWork` class around the DbContext.** `DbContext` already implements the pattern (change tracking plus atomic save). A second class holding the same methods adds a layer and nothing else. The port exists because the *Application* must not reference EF, not because the DbContext lacks the pattern. If the persistence technology changed, `EfUnitOfWork` is the single class to rewrite.
- **Aggregates, not rows.** The repository returns `Order` with all its lines because the aggregate is the consistency boundary (INV-ORD-11 spans the lines).

## Alternatives considered

- **Generic `IRepository<T>` with `IQueryable<T> Query()`.** Maximum flexibility, minimum design: it is a DbContext in disguise and gives up the ubiquitous language (`GetByIdAsync`, `ListAsync(spec)`).
- **Exposing `DbSet<T>` to handlers.** Same leak, plus an EF dependency in Application.
- **Repository per table.** `OrderLine` has no repository: lines are reachable only through their order, which is how the aggregate rule is kept at the persistence level.
- **Unit of work that saves in each repository method.** N transactions per command, no atomicity.

## Trade-offs

- Specifications must be translatable by EF; a new filter means a new specification class (small, testable, reusable).
- Loading the whole aggregate per command costs a join per request. Accepted; reads avoid it.
- The one-save-per-command rule means a handler cannot "save halfway and continue". That is the point.

## What would change in production

- A DbContext **pool** and a per-request timeout; read replicas for the read side.
- Retry policy for transient failures **around the whole command**, not around `SaveChanges` alone (re-running a handler is only safe when it re-reads).
- If a command needs to span two aggregates in one transaction, challenge the aggregate boundaries first; use a saga/process manager before using distributed transactions.

## Common mistakes

- **Calling `SaveChangesAsync` inside a repository or a handler.** Two transactions per command, and events dispatched twice.
- **Returning `IQueryable` "because the caller might want to filter".**
- **Sharing one DbContext across requests (singleton).** The tracker grows forever and concurrent requests corrupt each other's state. It is scoped for a reason.
- **Using the write repository for list screens**, loading 20 aggregates to display 20 totals.
- **Forgetting `Include` for the children** and calling a behaviour method on a half-loaded aggregate.

## Exercise for the reader

1. Add `ListAsync(new OrderPlacedByCustomerSpecification(customerId))` usage in a test: save three orders for one customer and one for another, then assert only three come back and **no SQL** string appears in the test. What does that tell you about the abstraction?
2. Write a failing architecture-test fixture where a repository method returns `Task<IQueryable<Order>>`. Which line of [`InfrastructureRules`](../../tests/Ordering.Architecture.Tests/Rules/InfrastructureRules.cs) catches the `Task<...>` wrapper?
3. Remove `.Include(order => order.Lines)` from `GetByIdAsync`. Which tests fail and what do the failures say? Then explain in one sentence why "a half-loaded aggregate" is worse than a slow one.

## Related documents

[ADR-0006](../08-decision-records/adr-0006-repository-interfaces-live-in-the-domain.md) · [Use cases and handlers](../04-application-layer/use-cases-and-handlers.md) · [ADR-0008](../08-decision-records/adr-0008-reads-bypass-the-aggregate.md) · [The transactional outbox](outbox-pattern.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)
