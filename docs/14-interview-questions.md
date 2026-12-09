# Interview preparation: DDD and Clean Architecture

> Question this answers: *if someone asks me this in an interview, what do I say, what will they ask next, and where in this repo can I point to proof?*
> Use it **after** modules 01 to 07. Each answer is short enough to say aloud in about a minute; the links are the evidence.

## How to use this page

1. Read an answer, close the page, say it aloud, then open the "Prove it" link and find the code. An answer you can back with a real file is worth more than a perfect definition.
2. Use the four-beat shape every strong answer has: **definition → why it exists → trade-off → example** (the example is the part this repo gives you).
3. Be willing to say **"it depends, and here is what it depends on"**. Interviewers for senior roles test judgement, not recitation. Part 7 collects the honest "we bent the rule here" answers.

**Contents:** [Part 1: Strategic design](#part-1-strategic-design) · [Part 2: Tactical design](#part-2-tactical-design) · [Part 3: Clean Architecture and its relatives](#part-3-clean-architecture-and-its-relatives) · [Part 4: Application and infrastructure](#part-4-application-and-infrastructure) · [Part 5: Distributed concerns](#part-5-distributed-concerns) · [Part 6: Testing](#part-6-testing) · [Part 7: Judgement and trick questions](#part-7-judgement-and-trick-questions) · [Part 8: Contrast glossary](#part-8-contrast-glossary) · [Part 9: Rapid fire](#part-9-rapid-fire) · [Part 10: Further reading](#part-10-further-reading)

---

## Part 1: Strategic design

### Q1. What is Domain-Driven Design, in one minute?
**Answer.** An approach for software whose *business rules are complicated and change*. It has two halves. **Strategic** design decides *where the boundaries are*: a shared language with the business (ubiquitous language), the sub-areas of the business (subdomains) and the model boundaries in code (bounded contexts). **Tactical** design decides *how to model inside one boundary*: entities, value objects, aggregates, domain events, domain services, repositories. The goal is a model that speaks the business's language and cannot be put into an invalid state.
**Follow-up.** "Is it a framework?" No: it is a way of thinking plus a vocabulary; no library is needed (this repo uses none for it).
**Prove it.** [domain-overview.md](01-strategic-design/domain-overview.md), [how-to-read-this-section.md](01-strategic-design/how-to-read-this-section.md).

### Q2. What is the ubiquitous language and why does it matter?
**Answer.** One vocabulary, agreed with domain experts, used in conversation, documents **and code names**. If the business says "submit an order" the method is `Order.Submit`, not `UpdateStatus(2)`. It matters because translation between "business words" and "code words" is where requirements get lost. It is **per bounded context**: "Product" means a catalogue entry in Catalog, a price snapshot on an order line in Ordering and a SKU with a quantity in Inventory.
**Follow-up.** "What if the developers and the business disagree on a word?" Treat it as a modelling signal: either two contexts, or one concept that needs a better name; change the code to follow.
**Prove it.** [ubiquitous-language.md](01-strategic-design/ubiquitous-language.md); the state machine and errors in [OrderErrors.cs](../src/Ordering.Domain/Orders/OrderErrors.cs) use business words.

### Q3. What are core, supporting and generic subdomains?
**Answer.** A **subdomain** is a part of the *business* (problem space). **Core** is what makes the company different and where it should invest its best people and a rich model. **Supporting** is necessary but not differentiating; simple code or a modest model is enough. **Generic** is solved the same way everywhere (identity, payments, tax), so **buy or use a library**; do not model it yourself. Here: Ordering is core, Catalog and Inventory are supporting, Payments and Identity are generic.
**Follow-up.** "Does the classification ever change?" Yes: Inventory would become core for a company competing on fulfilment speed. Classify by *strategy*, not by technical difficulty.
**Prove it.** [domain-overview.md](01-strategic-design/domain-overview.md).

### Q4. Subdomain vs bounded context: what is the difference?
**Answer.** A subdomain lives in the **problem space** (how the business is divided); a bounded context lives in the **solution space** (how *our model* is divided). Ideally they line up one to one, but they need not: a legacy system may have one context covering three subdomains (a "big ball of mud"), or one subdomain may be modelled by two contexts.
**Follow-up.** "How do you find context boundaries?" Listen for the same word meaning different things, for different rules about the same thing, and for different rates of change; run an event storming session and look for clusters around different vocabulary.
**Prove it.** [event-storming.md](01-strategic-design/event-storming.md), [bounded-contexts-and-context-map.md](01-strategic-design/bounded-contexts-and-context-map.md).

### Q5. What is a bounded context, concretely?
**Answer.** An explicit boundary inside which one model and one language are consistent. It is first a **linguistic and model** boundary, only secondarily a deployment one. In code it is usually a module or project set with its own domain types, its own persistence and a published interface. Here each context (Ordering, Inventory) has Domain, Application and Infrastructure projects, its **own database** and its own outbox and inbox.
**Follow-up.** "Is a bounded context a microservice?" No. A context is a model boundary; a microservice is a deployment boundary. One context may be several services (rare), and one deployable may host several contexts (this repo: a **modular monolith**).
**Prove it.** [ADR-0023](08-decision-records/adr-0023-modular-monolith-with-a-database-per-context.md), [ModularMonolithTests.cs](../tests/Ordering.Architecture.Tests/ModularMonolithTests.cs).

### Q6. List the context-mapping patterns.
**Answer.** The relationships between two contexts:

| Pattern | Meaning | Who holds power | Used here? |
|---|---|---|---|
| **Partnership** | Two teams succeed or fail together and coordinate changes | Equal | No. |
| **Shared Kernel** | A small model both teams own and change jointly | Equal, tightly coupled | No for domain types. The shared projects hold only messages and a bus abstraction ([ADR-0015](08-decision-records/adr-0015-one-shared-contracts-project.md)). |
| **Customer-Supplier** | Downstream (customer) can negotiate what upstream (supplier) provides | Upstream, but listens | Catalog to Ordering (price lookup). |
| **Conformist** | Downstream accepts upstream's model as is | Upstream | Identity to Ordering (`CustomerId` only). |
| **Anti-Corruption Layer** | Downstream translates upstream's model into its own | Downstream protects itself | Catalog prices into Ordering; each side of the message exchange. |
| **Open Host Service** | Upstream publishes a stable, general protocol (often REST) for many consumers | Upstream | No (rejected as overhead in one process). |
| **Published Language** | A documented, shared interchange format (events, schemas) | Neutral | The records in [Shared.Contracts](../src/Shared.Contracts/IntegrationEvent.cs). |
| **Separate Ways** | No integration; each solves its own need | None | Catalog and Inventory share only an identifier (SKU). |

**Follow-up.** "Which would you choose when you cannot influence the upstream team?" Conformist if their model is fine, otherwise an ACL.
**Prove it.** [bounded-contexts-and-context-map.md](01-strategic-design/bounded-contexts-and-context-map.md), [anti-corruption-layer.md](05-infrastructure/anti-corruption-layer.md).

### Q7. What is an anti-corruption layer and where is it in this code?
**Answer.** A translation boundary that stops another model's concepts leaking into yours. The port is defined by *our* needs ([ICatalogPriceProvider.cs](../src/Ordering.Application/Abstractions/ICatalogPriceProvider.cs)); the adapter calls the external client and translates its shape into ours ([CatalogTranslator.cs](../src/Ordering.Infrastructure/AntiCorruption/CatalogTranslator.cs), [CatalogPriceProvider.cs](../src/Ordering.Infrastructure/AntiCorruption/CatalogPriceProvider.cs)). It translates and never decides: business rules stay in the aggregate.
**Follow-up.** "Is an ACL just an adapter?" Every ACL is an adapter, but not every adapter is an ACL: an ACL exists specifically to protect a *model* from a foreign model.
**Prove it.** [ADR-0021](08-decision-records/adr-0021-anti-corruption-layer-for-catalog-prices.md).

### Q8. Why not share a `Money` or `Product` class between contexts?
**Answer.** A shared domain type couples release cycles and forces both contexts to agree on one model, which is exactly what bounded contexts exist to avoid. Each context owns its types ([Quantity](../src/Ordering.Domain/Shared/Quantity.cs) in Ordering and [Quantity](../src/Inventory.Domain/Stock/Quantity.cs) in Inventory are separate classes). Only primitive-only messages cross the boundary.
**Follow-up.** "Isn't that duplication?" Yes, deliberately. Duplicated *concepts* with different rules are cheaper than a coupled one. Duplicated *technical plumbing* is a different matter (see [Q54](#q65-whats-wrong-with-this-codebase-be-honest)).
**Prove it.** [ADR-0015](08-decision-records/adr-0015-one-shared-contracts-project.md).

### Q9. What is event storming?
**Answer.** A workshop where domain experts and developers put **domain events** (orange notes, past tense: *OrderSubmitted*) on a long timeline, then add commands, actors, policies ("whenever X then Y") and aggregates, and mark hot spots (disagreements). Clusters of events and vocabulary suggest aggregates and bounded contexts.
**Prove it.** [event-storming.md](01-strategic-design/event-storming.md).

### Q10. Why start with the core domain?
**Answer.** It is where the business value and the complexity are, so a good model pays back most there. Generic subdomains should be bought; supporting ones kept simple. Starting with a supporting context would spend the best effort on the least differentiating code.
**Prove it.** This repo modelled Ordering in depth first and left Catalog as an in-memory stand-in ([InMemoryCatalogHttpClient.cs](../src/Ordering.Infrastructure/AntiCorruption/InMemoryCatalogHttpClient.cs)).

---

## Part 2: Tactical design

### Q11. Entity vs value object?
**Answer.** An **entity** is defined by identity that persists while its attributes change (an `Order` stays the same order after you add a line). A **value object** is defined only by its values, is **immutable**, validates itself on creation and has value equality (`Money 10 USD` equals any other `Money 10 USD`). Entities answer "which one?"; value objects answer "what is it?".
**Follow-up.** "Is `OrderLine` an entity?" Yes, it has an id and its quantity changes, but it exists only inside `Order`, and its constructor is `internal`, so only the root creates it. "Why not make `Money` a record?" `with` expressions bypass validation, and `default(Money)` would skip the factory.
**Prove it.** [entities-vs-value-objects.md](03-domain-layer/entities-vs-value-objects.md), [Entity.cs](../src/Ordering.Domain/Abstractions/Entity.cs), [ValueObject.cs](../src/Ordering.Domain/Abstractions/ValueObject.cs), [Money.cs](../src/Ordering.Domain/Shared/Money.cs).

### Q12. What is an aggregate? What is the aggregate root?
**Answer.** A cluster of objects treated as **one consistency boundary**: every invariant that spans objects inside it is true after every operation, within one transaction. The **root** is the only member outsiders may hold a reference to; every change goes through it, so it can enforce the rules. `Order` is the root; `OrderLine` is reachable only through it.
**Follow-up.** "What is an invariant?" A rule that must always be true (a submitted order has at least one line). It is different from *validation* of input, which checks a request before it reaches the model.
**Prove it.** [aggregates-and-consistency-boundaries.md](03-domain-layer/aggregates-and-consistency-boundaries.md), [aggregates-and-invariants.md](01-strategic-design/aggregates-and-invariants.md) (INV-ORD-01 to 13), [Order.cs](../src/Ordering.Domain/Orders/Order.cs).

### Q13. How big should an aggregate be?
**Answer.** As small as the invariants allow. Rules of thumb (Vernon): model **true invariants** inside the boundary; **reference other aggregates by id**; **one aggregate per transaction**; use **eventual consistency** between aggregates. Big aggregates mean big transactions, more concurrency conflicts and slow loads. `Order` holds only its lines and refers to the customer by `CustomerId`; stock is a different aggregate in a different context.
**Follow-up.** "How do you know it is too big?" Concurrent users collide on it, or you load most of it to change one field.
**Prove it.** [ADR-0018](08-decision-records/adr-0018-small-aggregates-reference-by-id.md).

### Q14. Why reference other aggregates by id and not by object?
**Answer.** An object reference drags the other aggregate into this one's consistency boundary, transaction, load cost and mental model, and invites changing two aggregates in one operation. An id keeps the boundary explicit and lets each aggregate be loaded, saved and versioned independently.
**Prove it.** `Order.CustomerId` ([Order.cs](../src/Ordering.Domain/Orders/Order.cs)), strongly typed ids in [ADR-0017](08-decision-records/adr-0017-strongly-typed-ids.md).

### Q15. Why strongly typed ids?
**Answer.** `AddLine(Guid orderId, Guid productId)` compiles with the arguments swapped; `AddLine(OrderId, ProductId)` does not. They are `readonly record struct`s wrapping a `Guid`, so no allocation and free equality. Cost: conversions at the edges and EF value converters. They must not leak into HTTP or message contracts, which use plain `Guid`.
**Prove it.** [OrderId.cs](../src/Ordering.Domain/Orders/OrderId.cs).

### Q16. Domain service vs application service?
**Answer.** A **domain service** holds *business logic* that does not naturally belong to one entity or value object, usually because it needs several aggregates. It is stateless, in the Domain, and speaks the ubiquitous language. An **application service** (here: a command handler) holds *no business rules*; it orchestrates: load aggregates, call the domain, save, return a result. Test: if a domain expert would recognise the rule, it is domain; if it is "load this, call that, commit", it is application.
**Follow-up.** "Where would a discount calculation go?" If it needs the order and the customer's loyalty tier, in a domain service ([OrderPricingPolicy.cs](../src/Ordering.Domain/Orders/OrderPricingPolicy.cs)). A rule needing only the order goes in `Order`.
**Prove it.** [domain-services-and-specifications.md](03-domain-layer/domain-services-and-specifications.md), [StockReservationService.cs](../src/Inventory.Domain/Reservations/StockReservationService.cs).

### Q17. What is a factory in DDD?
**Answer.** Where creation is non-trivial, it is separated from the object's use so the object is *born valid*. It can be a **static factory method on the aggregate** (`Order.StartDraft` validates ids and raises the first event, and the constructor is private), a value object's `Create` returning a `Result`, or a separate factory class when creation needs outside data. It is not the GoF "Abstract Factory".
**Prove it.** [Order.cs](../src/Ordering.Domain/Orders/Order.cs) `StartDraft`; [Quantity.cs](../src/Ordering.Domain/Shared/Quantity.cs) `Create`.

### Q18. What is a repository, and why is its interface in the Domain?
**Answer.** A **collection-like** abstraction for loading and storing **whole aggregates** (one per aggregate root). The interface is in the Domain, written in domain terms, because the domain *needs* it; the implementation is infrastructure (Dependency Inversion). It has no `Update`: tracked changes are committed by the unit of work. It returns aggregates, never `IQueryable`, because a leaked query lets callers bypass the aggregate and couples them to the ORM.
**Follow-up.** "Is a repository over EF Core redundant? DbContext already is one." It is a repository and a unit of work, but exposing it to the Application ties every handler to EF types, makes handlers hard to test without a database and lets query logic spread. The abstraction costs little and keeps the rule "aggregates in, aggregates out". For pure reads, skip it and use the read model.
**Prove it.** [ADR-0006](08-decision-records/adr-0006-repository-interfaces-live-in-the-domain.md), [IOrderRepository.cs](../src/Ordering.Domain/Orders/IOrderRepository.cs), [OrderRepository.cs](../src/Ordering.Infrastructure/Persistence/Repositories/OrderRepository.cs).

### Q19. What is a specification?
**Answer.** A named, reusable business rule ("an order that is still open") that can be checked in memory *and* translated to a query, so the rule is written once. Combine with `And`, `Or`, `Not`. Smell: one-use specifications, or expressions the database cannot translate.
**Prove it.** [Specification.cs](../src/Ordering.Domain/Abstractions/Specification.cs), [OpenOrderSpecification.cs](../src/Ordering.Domain/Orders/Specifications/OpenOrderSpecification.cs).

### Q20. Domain event vs integration event?
**Answer.**

| | Domain event | Integration event |
|---|---|---|
| Audience | Inside one bounded context | Other contexts or systems |
| Shape | Rich domain types, can change freely | **Primitive-only**, versioned, a public contract |
| Delivery | In-process, synchronous, **inside the same transaction** (before commit) | Asynchronous, via **outbox**, at least once |
| Handler may | Do work that rolls back with the command | Cope with duplicates, delay and reordering |
| Lives in | Domain project | [Shared.Contracts](../src/Shared.Contracts/IntegrationEvent.cs) |

**Follow-up.** "Why not publish the domain event itself?" It would turn every internal refactoring into a breaking change for other teams.
**Prove it.** [domain-events-vs-integration-events.md](04-application-layer/domain-events-vs-integration-events.md), [ADR-0010](08-decision-records/adr-0010-domain-events-dispatched-before-commit.md).

### Q21. Anemic vs rich domain model?
**Answer.** Anemic: classes are bags of getters and setters and the rules live in "services"; any caller can create an invalid object. Rich: the object **owns its behaviour and protects its invariants** (private setters, behaviour methods returning a result). Fowler calls anemic an anti-pattern because it keeps the cost of OO with none of the benefit. It is *not* wrong for CRUD without rules.
**Prove it.** [anemic-vs-rich-domain-model.md](03-domain-layer/anemic-vs-rich-domain-model.md).

### Q22. Exceptions or `Result` for business failures?
**Answer.** **Expected** failures (insufficient stock, order not editable) are part of normal business flow, so they are **values**: `Result` / `Result<T>` with an `Error` code that appears in the method signature. **Exceptions** are for **bugs** (null argument, impossible state, infrastructure failure). Reasons: failures are visible in signatures, cheap, and trivially mapped to HTTP statuses. Cost: every call site checks the result.
**Follow-up.** "Does `Money.Add` return a `Result` for mixed currencies?" No: mixing currencies is a *caller bug* because `Order` checks currency first, so reaching the throw means a programming error.
**Prove it.** [ADR-0005](08-decision-records/adr-0005-result-for-expected-failures-exceptions-for-bugs.md), [Result.cs](../src/Ordering.Domain/Results/Result.cs).

### Q23. Why is time (or a limit) passed in as an argument?
**Answer.** `Order.Submit(limits, now)` never calls `DateTime.UtcNow` or reads configuration, so a domain test needs no clock fake or settings and is deterministic. The domain stays pure; the Application layer supplies `IClock` and `IOrderLimitsProvider`.
**Prove it.** [ADR-0004](08-decision-records/adr-0004-outside-values-enter-as-arguments.md).

### Q24. Why a state machine for the order status?
**Answer.** Legal transitions live in **one table** instead of `if (status == ...)` scattered across methods, so the process can be read, changed and tested in one place. Status has a private setter; only behaviour methods fire triggers.
**Prove it.** [OrderStateMachine.cs](../src/Ordering.Domain/Orders/OrderStateMachine.cs).

### Q25. Why are totals derived rather than stored?
**Answer.** A stored total can disagree with the lines (two sources of truth). A derived total cannot. Store a value only when it is a *snapshot* the business wants frozen: the line's unit price is stored deliberately (INV-ORD-08) so a later catalogue price change does not rewrite history.
**Prove it.** [OrderLine.cs](../src/Ordering.Domain/Orders/OrderLine.cs), INV-ORD-08 and 11.

### Q26. How do you keep the domain free of EF Core?
**Answer.** Domain classes have private constructors, no public setters, no attributes. All mapping is in `IEntityTypeConfiguration` classes in Infrastructure; EF reaches private members by convention, and bookkeeping such as `Version` and `CreatedAt` are **shadow properties** that do not exist on the class. This is **persistence ignorance**. Cost: more mapping code and learning EF's private-member support.
**Prove it.** [persistence-ignorance-and-ef-mapping.md](05-infrastructure/persistence-ignorance-and-ef-mapping.md), [OrderConfiguration.cs](../src/Ordering.Infrastructure/Persistence/Configurations/OrderConfiguration.cs).

### Q27. Where does validation belong?
**Answer.** Three levels, each with a different job. (1) **Shape** (is this a valid GUID, is the string non-empty?) in the Application layer before any work ([InputChecks.cs](../src/Ordering.Application/Validation/InputChecks.cs)). (2) **Existence and cross-object facts** in the handler (does the order exist?). (3) **Business rules** in the Domain (is the order editable?). The same rule must not appear at all three levels.
**Prove it.** [validation-strategy.md](04-application-layer/validation-strategy.md).

### Q28. What is a DDD "module"?
**Answer.** A cohesive grouping of related domain concepts inside a context (namespace or folder: `Orders`, `Customers`). It is chosen by meaning, not by technical type; folders named `Entities`, `Services` are the anti-example. Here the Domain is split by business concept (`Orders`, `Customers`, `Shared`).
**Prove it.** [src/Ordering.Domain/](../src/Ordering.Domain/Orders/Order.cs) layout.

### Q29. How is consistency kept *between* aggregates?
**Answer.** **Immediate consistency inside** one aggregate (one transaction), **eventual consistency between** aggregates and contexts: one aggregate raises an event, another reacts in a later step, possibly in a later transaction. If a business rule really demands atomicity across two things, they probably belong in the same aggregate.
**Prove it.** [saga-and-eventual-consistency.md](07-integration/saga-and-eventual-consistency.md).

---

## Part 3: Clean Architecture and its relatives

### Q30. State the dependency rule.
**Answer.** **Source-code dependencies point inwards only.** An inner layer (Domain) must not mention anything declared in an outer layer (Application, Infrastructure, Api). At *run time* control still flows outwards (Api to Application to database); at *compile time* the arrow is reversed with an interface owned by the inner layer. That reversal is the whole trick.
**Prove it.** [clean-architecture-overview.md](02-architecture/clean-architecture-overview.md), [LayerDependencyTests.cs](../tests/Ordering.Architecture.Tests/LayerDependencyTests.cs).

### Q31. Draw the layers and say what goes in each.
**Answer.** **Domain** (entities, value objects, aggregates, domain events, domain services, repository *interfaces*; no dependencies). **Application** (use cases: commands, queries, handlers; ports for the clock, unit of work, read side, message publishing; depends on Domain). **Infrastructure** (adapters: EF Core, SQLite, outbox, ACL clients, health checks; depends on Application and Domain). **Api / composition root** (HTTP endpoints, DI wiring; depends on all of them to connect them).
**Prove it.** [solution-structure.md](02-architecture/solution-structure.md), [Program.cs](../src/Ordering.Api/Program.cs).

### Q32. Dependency Inversion vs Dependency Injection vs Inversion of Control?
**Answer.** Three different things at three levels.

| Term | What it is | Example here |
|---|---|---|
| **Dependency Inversion Principle** (the "D" in SOLID) | A **design principle**: high-level policy must not depend on low-level detail; both depend on an abstraction, and the abstraction is **owned by the high-level side** | `IOrderRepository` is declared in the Domain; Infrastructure implements it |
| **Dependency Injection** | A **technique**: an object receives its collaborators (usually through the constructor) instead of creating them | Every handler takes its ports in its constructor |
| **Inversion of Control** | A **broad idea**: a framework or container calls your code instead of you calling it | The DI container builds the object graph; ASP.NET calls the endpoint |
| **IoC container** | A **tool** that does the wiring | Used only in the composition root, [Program.cs](../src/Ordering.Api/Program.cs) |

You can use a DI container and still violate DIP (injecting a concrete `SqlOrderRepository` that the domain references). DIP is about *who owns the interface*.
**Follow-up.** "Is service locator OK?" Not in handlers: it hides dependencies. The Application layer takes only `IServiceProvider` inside the pipeline factories, which is composition code, not business code.
**Prove it.** [ports-and-adapters.md](04-application-layer/ports-and-adapters.md), [Pipelines.cs](../src/Ordering.Application/Messaging/Pipelines.cs).

### Q33. Walk through SOLID using this repo.
**Answer.**

| Principle | One-line meaning | Example here |
|---|---|---|
| **S**ingle Responsibility | One reason to change | One handler per use case; one `IEntityTypeConfiguration` per entity; endpoints only bind and map |
| **O**pen/Closed | Extend without editing | Add a cross-cutting concern as a decorator in [Pipelines.cs](../src/Ordering.Application/Messaging/Pipelines.cs) without touching a handler |
| **L**iskov Substitution | Subtypes honour the base contract | The in-memory test fakes and the EF repository are interchangeable behind `IOrderRepository`; any `ValueObject` compares by components |
| **I**nterface Segregation | Small, role-specific interfaces | `IClock`, `IInbox`, `IUnitOfWork`, `IOrderReadRepository` instead of one "data service" |
| **D**ependency Inversion | Depend on abstractions owned by the policy side | Repository and port interfaces in the inner layers |

**Follow-up.** "Which one does Clean Architecture rest on?" Dependency Inversion.

### Q34. Clean vs Onion vs Hexagonal vs layered: what is the difference?
**Answer.** The first three are **the same core idea**: dependencies point at the domain, infrastructure is a replaceable detail. They differ in vocabulary and emphasis.

| Style | Origin | Core picture | Distinctive point | Where it shows here |
|---|---|---|---|---|
| **Layered / N-tier** | Classic | Presentation, Business, Data, **dependencies point down** to the database | Simple; the model tends to follow the schema | The contrast in [clean-architecture-overview.md](02-architecture/clean-architecture-overview.md) |
| **Hexagonal** (Ports and Adapters) | Alistair Cockburn, 2005 | The application inside; **ports** (interfaces) on its edge; **adapters** outside, *driving* (HTTP) and *driven* (database) | Symmetry: UI and database are both just adapters | `IOrderRepository` (driven port), endpoints (driving adapter) |
| **Onion** | Jeffrey Palermo, 2008 | Concentric rings: Domain Model, Domain Services, Application Services, outer infrastructure/UI | Names the inner rings of the domain explicitly | Domain, then Application, then Infrastructure |
| **Clean** | Robert C. Martin, 2012 | Entities, Use Cases, Interface Adapters, Frameworks | Synthesis plus the **dependency rule** stated as one sentence; use cases as first-class | Commands and handlers as use cases |
| **Vertical Slice** | Jimmy Bogard, popular in .NET | Organise by **feature**, each slice has its own path from endpoint to data | Low ceremony; lets each feature choose its own style | The feature folders under `Orders/Commands` follow it *inside* the Application layer |

**Follow-up.** "When would you choose vertical slices over this?" Many independent, mostly-CRUD features and a team that values speed: slices avoid layers that only pass data through. When rules are rich and shared across features, keep a protected domain core and slice the use cases (the hybrid used here).
**Prove it.** [ports-and-adapters.md](04-application-layer/ports-and-adapters.md), [ADR-0002](08-decision-records/adr-0002-clean-architecture-solution-layout.md).

### Q35. Are DDD and Clean Architecture the same thing?
**Answer.** **No: they are independent and complementary.** DDD is about *modelling the business* (language, boundaries, aggregates). Clean Architecture is about *dependency direction* so that model (or any business logic) is not tied to frameworks.

| | Clean Architecture **yes** | Clean Architecture **no** |
|---|---|---|
| **DDD yes** | This repo | DDD model in a classic layered stack (works, but the model tends to absorb persistence concerns) |
| **DDD no** | Clean layering around an anemic or transaction-script model (works, little to protect) | A CRUD app (fine for simple needs) |

They fit because Clean Architecture gives the domain model a protected place to live.
**Prove it.** [anemic-vs-rich-domain-model.md](03-domain-layer/anemic-vs-rich-domain-model.md), [09-when-not-to-use-ddd.md](09-when-not-to-use-ddd.md).

### Q36. What is a port and what is an adapter?
**Answer.** A **port** is an interface owned by the application or domain that says what it needs ("give me today's price", "save this unit of work") in its own words and **never in technology words** (`IDatabaseProbe`, not `ISqliteChecker`). An **adapter** implements it using a concrete technology. *Driving* adapters call into the app (HTTP endpoint); *driven* adapters are called by it (repository, clock).
**Prove it.** [Abstractions/](../src/Ordering.Application/Abstractions/IClock.cs), [ports-and-adapters.md](04-application-layer/ports-and-adapters.md).

### Q37. What is the composition root?
**Answer.** The **one place** that knows every concrete type and wires them together; usually the application entry point. Only there is the DI container used. Everything else receives dependencies through constructors. The Application layer here has no container reference at all; registration is in the Api.
**Prove it.** [Program.cs](../src/Ordering.Api/Program.cs), [ApplicationServiceCollectionExtensions.cs](../src/Ordering.Api/Composition/ApplicationServiceCollectionExtensions.cs).

### Q38. How do you make sure the architecture is not violated?
**Answer.** Folders do not stop a `using`. Use **project references** (compiler-enforced) and **architecture tests** (NetArchTest) that fail the build: Domain references nothing; Application does not reference Infrastructure or EF; endpoints do not touch the database; Ordering and Inventory do not reference each other. A rule is not trusted until a **deliberately bad fixture** proves the test can fail.
**Prove it.** [architecture-tests.md](02-architecture/architecture-tests.md), [RuleSelfTests.cs](../tests/Ordering.Architecture.Tests/RuleSelfTests.cs).

### Q39. Why not MediatR or AutoMapper?
**Answer.** A project decision, not a criticism: both moved to commercial licences, and a mediator hides control flow behind reflection. A small explicit dispatcher plus decorator pipeline is about 100 lines, steppable in a debugger and teaches the mechanics. Manual mapping costs typing but is compile-checked and obvious. In a real team, using MediatR is perfectly reasonable.
**Prove it.** [ADR-0007](08-decision-records/adr-0007-explicit-dispatcher-and-decorator-pipeline.md), [CommandDispatcher.cs](../src/Ordering.Application/Messaging/CommandDispatcher.cs).

### Q40. Why map between layers? Why not return domain objects from the API?
**Answer.** Domain types change for business reasons; HTTP contracts must stay stable for clients. Returning the aggregate exposes internals and couples clients to the model. The Api has its own request and response records and hand-written mapping; reads use DTOs built by the read model.
**Prove it.** [OrderMappings.cs](../src/Ordering.Api/Contracts/OrderMappings.cs).

---

## Part 4: Application and infrastructure

### Q41. What is a use case / command handler?
**Answer.** One user intent = one command (or query) type + one handler. The handler **orchestrates**: load the aggregate, make **one** domain call, return a `Result`; it does not contain business rules and does not call `Save`. A good handler fits on a screen, e.g. [SubmitOrderCommandHandler](../src/Ordering.Application/Orders/Commands/SubmitOrder.cs): `GetById`, null check, `order.Submit(...)`.
**Prove it.** [use-cases-and-handlers.md](04-application-layer/use-cases-and-handlers.md).

### Q42. What are the decorators doing, and why does their order matter?
**Answer.** Cross-cutting concerns wrap each handler like nested function calls: `Logging( Validation( UnitOfWork( handler ) ) )`. **Logging outermost** so it sees rejected requests and commit failures; **validation before** the unit of work so malformed input is rejected before anything loads; **unit of work innermost** so the commit happens right after the use case. The order is defined in exactly one place.
**Prove it.** [Pipelines.cs](../src/Ordering.Application/Messaging/Pipelines.cs), [DecoratorOrderTests.cs](../tests/Ordering.Application.UnitTests/Messaging/DecoratorOrderTests.cs).

### Q43. CQS vs CQRS vs Event Sourcing?
**Answer.** Three different ideas that are often confused.

| Term | Level | Meaning | In this repo |
|---|---|---|---|
| **CQS** (Meyer) | Method | A method either **changes state** or **returns data**, not both | Mostly followed; commands return `Result` only |
| **CQRS** (Young) | Model | **Separate models** for writing and reading; they may still share one database | Yes, lightweight: handlers use aggregates, queries use a read port with projections, no shared model |
| **Event Sourcing** | Storage | State is the **append-only sequence of events**; current state is a fold over them | **No.** State is stored normally; events are announced, not stored as truth |

CQRS does not need event sourcing, and event sourcing is usually paired with CQRS because rebuilding state to answer queries is slow.
**Follow-up.** "Why not event sourcing here?" Heavy: versioning old events forever, projections, rebuilds, and the team must learn it; the domain has no strong audit-history need.
**Prove it.** [cqrs-explained.md](04-application-layer/cqrs-explained.md), [ADR-0008](08-decision-records/adr-0008-reads-bypass-the-aggregate.md).

### Q44. Why do queries bypass the aggregate?
**Answer.** Aggregates exist to protect rules on **writes**. A read has no rules to protect and needs a shape for a screen (joins, paging, totals), so loading an aggregate is wasteful and forces the aggregate to expose data it should not. The read side projects straight from the database into DTOs.
**Prove it.** [OrderReadRepository.cs](../src/Ordering.Infrastructure/ReadModel/OrderReadRepository.cs).

### Q45. What is the unit of work and where does the transaction start and end?
**Answer.** It commits everything one command changed **atomically**. Handlers never call `Save`; the unit-of-work decorator commits once after a successful handler. A failed `Result` commits nothing. Inside the save, domain events are dispatched first so the handlers' writes (for example outbox rows) join the same transaction.
**Prove it.** [UnitOfWorkCommandDecorator.cs](../src/Ordering.Application/Messaging/Decorators/UnitOfWorkCommandDecorator.cs), [OrderingDbContext.cs](../src/Ordering.Infrastructure/Persistence/OrderingDbContext.cs), [repository-and-unit-of-work.md](05-infrastructure/repository-and-unit-of-work.md).

### Q46. Dispatch domain events before or after commit?
**Answer.** It is a trade-off. **After commit:** handlers see committed data but a crash between commit and dispatch loses the event. **Before commit, inside the save (our choice):** handler writes and the aggregate commit or roll back **together**, so a domain-event handler can do any work that rolls back, and the only thing that must survive a crash (the cross-context message) is written as an outbox row in the same transaction. Consequence: domain-event handlers must not call brokers or e-mail.
**Prove it.** [ADR-0010](08-decision-records/adr-0010-domain-events-dispatched-before-commit.md) (supersedes part of [ADR-0009](08-decision-records/adr-0009-domain-events-dispatched-after-commit.md)).

### Q47. How do you detect lost updates?
**Answer.** **Optimistic concurrency**: each aggregate carries a version token; the `UPDATE` includes `WHERE Version = @loaded`; zero rows affected means somebody else saved first. **Pessimistic** locking holds a lock while the user thinks; optimistic assumes conflicts are rare and handles them when they occur. SQLite has no automatic row-version type, so a manual `Version` is bumped on every save (provider-specific code, isolated). The EF exception is translated into an Application error and never reaches upper layers; HTTP returns **409**.
**Follow-up.** "Do you retry?" Safe for idempotent, message-driven commands (Inventory has a retry decorator with configured options); for user-facing commands, show the conflict and let the user decide.
**Prove it.** [optimistic-concurrency.md](05-infrastructure/optimistic-concurrency.md), [ADR-0020](08-decision-records/adr-0020-manual-version-concurrency-token.md), [EfUnitOfWork.cs](../src/Ordering.Infrastructure/Persistence/Repositories/EfUnitOfWork.cs).

### Q48. What is the transactional outbox and what problem does it solve?
**Answer.** The **dual-write problem**: you cannot atomically update the database *and* publish to a broker. If you save then publish, a crash loses the message; if you publish then save, you announce something that never happened. The outbox writes the message as **a row in the same transaction** as the change, and a background processor reads unsent rows and publishes them, marking them sent. Result: **at-least-once** delivery, never "saved but never announced" or the reverse.
**Follow-up.** "What if the processor publishes and crashes before marking the row?" The message is sent again, so **consumers must be idempotent** (the inbox).
**Prove it.** [outbox-pattern.md](05-infrastructure/outbox-pattern.md), [ADR-0019](08-decision-records/adr-0019-transactional-outbox.md), [OutboxProcessor.cs](../src/Ordering.Infrastructure/Persistence/Outbox/OutboxProcessor.cs).

### Q49. What is the inbox and why do you need it?
**Answer.** The consumer-side twin of the outbox. Before handling a message the consumer checks a table of **processed message ids**; the handling and the "processed" row commit **in the same transaction**, with the message id as primary key. A duplicate hits the key and is ignored. Since brokers deliver at least once, this gives **effectively-once processing**.
**Prove it.** [inbox-idempotency.md](07-integration/inbox-idempotency.md), [ADR-0022](08-decision-records/adr-0022-inbox-for-idempotent-consumers.md), [EfInbox.cs](../src/Ordering.Infrastructure/Persistence/Inbox/EfInbox.cs).

### Q50. How do you make an HTTP POST safe to retry?
**Answer.** An **Idempotency-Key** header. The first request runs and its response is stored against the key plus a **fingerprint of the payload**; a retry with the same key and payload gets the stored response; the same key with a different payload is rejected (422 here). A unique constraint on the key handles two simultaneous first requests. Naturally idempotent verbs (PUT, DELETE) do not need it.
**Prove it.** [idempotency.md](06-presentation/idempotency.md), [IdempotencyFilter.cs](../src/Ordering.Api/Idempotency/IdempotencyFilter.cs).

### Q51. How are errors returned over HTTP?
**Answer.** One table maps each `Error` code to a status and a **ProblemDetails (RFC 9457)** body; no endpoint invents its own response. **409** = conflicts with *current state* (not editable, concurrency conflict, duplicate); **422** = the request is well-formed but breaks a *business rule* (limit exceeded); **400** = malformed; **404** = not found. Unexpected exceptions go only through a global handler that hides internals.
**Prove it.** [error-handling-and-problem-details.md](06-presentation/error-handling-and-problem-details.md), [ErrorHttpMapping.cs](../src/Ordering.Api/Http/ErrorHttpMapping.cs).

### Q52. What is a thin endpoint?
**Answer.** It only **binds** the request, **builds** a command or query, **calls** the dispatcher and **maps** the `Result` to HTTP. If an endpoint contains an `if` about business state, the rule is in the wrong layer.
**Prove it.** [thin-endpoints-fat-domain.md](06-presentation/thin-endpoints-fat-domain.md), [SubmitOrder.cs](../src/Ordering.Api/Endpoints/Orders/SubmitOrder.cs).

### Q53. Liveness vs readiness?
**Answer.** **Liveness** = "is the process running?" and must **not** check dependencies, or a database blip makes the orchestrator restart healthy pods. **Readiness** = "can it serve traffic now?" and checks the database and, here, the outbox lag.
**Prove it.** [observability.md](06-presentation/observability.md).

---

## Part 5: Distributed concerns

### Q54. Saga: orchestration vs choreography?
**Answer.** A **saga** is a long-running business transaction made of local transactions with **compensations** instead of a distributed rollback. **Choreography**: each service reacts to events and emits new ones; no central owner, flow is hard to see. **Orchestration**: a coordinator (**process manager**) holds the state and tells each participant what to do. Here an explicit `OrderFulfillmentProcess` with persisted state runs *submit, reserve, confirm or cancel*, with a **timeout** and compensation (release stock, cancel order). It never decides a business rule: the aggregate does.
**Follow-up.** "Why not two-phase commit?" It needs a coordinator and locks across systems, hurts availability and is unsupported by most brokers and cloud databases.
**Prove it.** [saga-and-eventual-consistency.md](07-integration/saga-and-eventual-consistency.md), [ADR-0016](08-decision-records/adr-0016-orchestrated-saga-inbox-and-timeout.md), [OrderFulfillmentProcess.cs](../src/Ordering.Application/Fulfillment/OrderFulfillmentProcess.cs).

### Q55. Messages can be duplicated, late or reordered. How do handlers cope?
**Answer.** Every handler must **converge**: idempotent (inbox), tolerant of out-of-date state (a late "stock reserved" for an order that was cancelled results in *release the stock*), and never assume ordering. Brokers give at-least-once delivery; "exactly once" is built from at-least-once plus idempotency.
**Prove it.** [OrderFulfillmentProcess.cs](../src/Ordering.Application/Fulfillment/OrderFulfillmentProcess.cs) `OnStockReservedAsync`; [Integration.Tests](../tests/Integration.Tests/Support/FlowFactory.cs).

### Q56. Why is the stock reservation all-or-nothing?
**Answer.** A partial reservation would need its own compensation and leave stock held for an order that will be cancelled. Reserving every line in **one transaction** inside Inventory means the answer is simply reserved or failed, which simplifies the saga.
**Prove it.** [ADR-0014](08-decision-records/adr-0014-all-or-nothing-stock-reservation.md).

### Q57. Modular monolith vs microservices?
**Answer.** A **modular monolith** has strict module boundaries (own model, own data, published contracts) in **one deployable**; microservices add independent deployment and scaling but also network failure, distributed data and operational cost. Start modular, with boundaries enforced by tests and a database per module, so a module can be **extracted** later with the messages already in place. Pick microservices for independent scaling, independent teams or release cadence, not as a default.
**Prove it.** [modular-monolith-vs-microservices.md](07-integration/modular-monolith-vs-microservices.md), [multi-database-on-sqlite.md](07-integration/multi-database-on-sqlite.md).

### Q58. How do you evolve an event contract?
**Answer.** Make changes **additive** (new optional fields), never rename or repurpose; serialise enums by name; keep old versions until all consumers upgraded; for a breaking change publish a new event type or version and run both. The envelope (`EventId`, `CorrelationId`, `OccurredOn`) is stable across all events.
**Prove it.** [IntegrationEvent.cs](../src/Shared.Contracts/IntegrationEvent.cs), [ADR-0015](08-decision-records/adr-0015-one-shared-contracts-project.md).

### Q59. What does "eventual consistency" mean for the user?
**Answer.** After `POST submit` the order is `Submitted`, not yet `Confirmed`; confirmation arrives when Inventory answers. The API must be honest about it (the client polls or is notified), and the UI must be designed for an intermediate state.

---

## Part 6: Testing

### Q60. How is this architecture tested, layer by layer?
**Answer.**

| Layer | What the test proves | Uses | Speed |
|---|---|---|---|
| **Domain** | Every invariant, positive and negative, in aggregates and value objects | Nothing: no mocks, no database, `now` as an argument | Milliseconds |
| **Application** | A handler orchestrates correctly; decorator order; saga steps | **Hand-written fakes** for ports | Milliseconds |
| **Infrastructure** | Mappings, repositories, outbox, concurrency, inbox | Real EF Core on **SQLite in-memory** with a shared open connection | Seconds |
| **Api** | Routes, status codes, ProblemDetails, idempotency | `WebApplicationFactory` | Seconds |
| **Cross-context** | The whole saga across both contexts | Explicit steps and a **fake clock**, never `Task.Delay` | Seconds |
| **Architecture** | The dependency rules | NetArchTest, each rule with a bad fixture | Fast |
| **Docs** | Links and type names in docs are real | A test over the markdown | Fast |

The shape is a **pyramid**: many fast domain tests, fewer integration tests, few end-to-end.
**Follow-up.** "Why fakes over mocks?" A fake shows the contract and survives refactoring; a mock couples the test to *how* the code calls a collaborator. "What would you not unit test?" Trivial mapping and framework wiring: cover them once through an integration test.
**Prove it.** [Fakes.cs](../tests/Ordering.Application.UnitTests/Support/Fakes.cs), [architecture-tests.md](02-architecture/architecture-tests.md).

---

## Part 7: Judgement and trick questions

### Q61. When should you NOT use DDD or Clean Architecture?
**Answer.** CRUD over tables, reporting, thin integration apps, prototypes, a domain nobody can explain, short-lived tools. Measure it: in the sample feature, about 70% of lines are architectural ceremony and 13% business rule. It pays when rules are complex, change often and a wrong state is expensive. A useful test: delete the abstraction in your head; if the code gets shorter and no less safe, it was not paying for itself.
**Prove it.** [09-when-not-to-use-ddd.md](09-when-not-to-use-ddd.md).

### Q62. "Our team has a layered CRUD app. How do you introduce DDD?"
**Answer.** Do not rewrite. Start strategic: build the ubiquitous language and find the core subdomain. Then introduce tactical patterns only where they remove pain: value objects for primitive-obsessed code, an aggregate around the one rule-heavy entity, a repository interface, an ACL around the legacy part. Use the *strangler* approach for extraction.
**Prove it.** The brownfield section of [09-when-not-to-use-ddd.md](09-when-not-to-use-ddd.md).

### Q63. "The repository always returns the whole aggregate. Isn't that slow?"
**Answer.** For writes it is the price of guaranteed invariants, which is why aggregates are kept small. For reads we bypass it with projections. If loading is still slow the aggregate is probably too big.

### Q64. "Where does a rule that needs data from two aggregates go?"
**Answer.** A domain service (a pure calculation over both, like [OrderPricingPolicy.cs](../src/Ordering.Domain/Orders/OrderPricingPolicy.cs)), or an application orchestration with eventual consistency if it spans transactions. Not in a controller, and not by merging the aggregates unless an invariant truly requires atomicity.

### Q65. "What's wrong with this codebase? Be honest."
**Answer.** This is the strongest answer you can give, because it shows judgement. The design review lists known deviations; each is a trade-off you can discuss:
- The saga re-reads `Order.Status` to choose the next step, so a copy of the transition logic exists outside the aggregate.
- `StockItem.Reserve` and `Release` are public, so "a held reservation always has its stock reserved" holds by convention, not by the compiler.
- About 700 lines of technical plumbing (dispatcher, decorators, outbox processor) are **copied** between the two contexts instead of sitting in a technical shared kernel.
- Only Inventory retries concurrency conflicts, so the same problem has two answers.
- Events raised by a handler *during* the save are not re-dispatched (latent today).
- It is deliberately over-built for an order demo.

**Prove it.** [review-modular-monolith.md](reviews/review-modular-monolith.md), [13-retrospective.md](13-retrospective.md).

### Q66. Whiteboard: "Design a shopping cart / booking system with DDD."
**A skeleton that scores well:** (1) ask who the domain experts are and what the **core** is; (2) list **events** on a timeline; (3) cut **contexts** where the language changes (Catalog, Cart/Ordering, Inventory, Payment generic); (4) pick **aggregates** from invariants (Cart with lines and a max-item rule; Order with a state machine), reference by id; (5) say how contexts talk (events via outbox, ACL for pricing); (6) name the consistency model (immediate inside, eventual between); (7) state what you would *not* build yet. Say each step aloud with its trade-off.

### Q67. Common code-review smells an interviewer may show you
- Public setters on an entity, or `List<T>` exposed from an aggregate.
- A handler with `if (order.Status == ...)` rules (domain logic leaked upward).
- `IQueryable` returned from a repository.
- The Domain project referencing EF Core or `Newtonsoft.Json`.
- A "Common" project everything references.
- Entities used as API response types.
- One transaction updating several aggregates.
- Publishing to a broker inside a domain-event handler.
- A `Manager`/`Helper` class holding all the logic while entities are bags of data.

---

## Part 8: Contrast glossary

| Pair | Short distinction |
|---|---|
| Entity / Value object | identity vs values; mutable-by-behaviour vs immutable |
| Aggregate / Entity graph | consistency boundary with a root vs any set of related objects |
| Domain service / Application service | business rule across objects vs orchestration, no rules |
| Domain event / Integration event | inside one context, rich, in-transaction vs across contexts, primitive, via outbox |
| Command / Query / Event | a request to change / a request for data / a fact that happened |
| Validation / Invariant | check of input before use / rule always true of the model |
| Repository / DAO | collection of aggregates in domain terms vs table-oriented data access |
| Repository / Unit of work | load and add aggregates vs commit all changes atomically |
| Port / Adapter | the interface the app owns vs its technology-specific implementation |
| DIP / DI / IoC | principle, technique, broad idea (see Q32) |
| ACL / Adapter | adapter that protects a model from a foreign model vs any adapter |
| Shared kernel / Published language | jointly owned model vs a documented interchange format |
| Subdomain / Bounded context | problem space vs solution space |
| Saga / Process manager | long-running transaction with compensation / the coordinator that holds its state |
| Orchestration / Choreography | central coordinator vs each party reacts to events |
| Outbox / Inbox | atomic publish on the sender vs atomic, deduplicated consume on the receiver |
| CQS / CQRS / Event sourcing | method / model / storage (see Q43) |
| Optimistic / Pessimistic concurrency | detect conflict at save vs lock first |
| Anemic / Rich model | data bag plus services vs behaviour with the data |
| Result / Exception | expected failure as a value vs bug or infrastructure fault |
| Modular monolith / Microservices | one deployable, strict modules vs many deployables |
| Liveness / Readiness | process alive vs able to serve |

## Part 9: Rapid fire

- **One aggregate per transaction.** Reference others by id.
- **Entities have identity, value objects have values.**
- **Repositories return aggregates, never `IQueryable`.** Interface in the Domain.
- **Handlers orchestrate, aggregates decide.**
- **Expected failure is a value; a bug is an exception.**
- **Dependencies point inwards.** The port belongs to the layer that needs it.
- **A bounded context is a language boundary first.**
- **Core: invest. Supporting: keep simple. Generic: buy.**
- **Domain events stay inside; integration events cross the boundary.**
- **Outbox on send, inbox on receive**: at-least-once plus idempotency is effectively-once.
- **Eventual consistency between aggregates; immediate inside one.**
- **CQRS does not need event sourcing.**
- **Test the domain without mocks; test the structure with architecture tests.**
- **A pattern you cannot justify is ceremony.**

## Part 10: Further reading

The terms in this page come from these sources; interviewers use their names.

- Eric Evans, *Domain-Driven Design* (2003): the "Blue Book"; aggregates, repositories, bounded contexts, context mapping.
- Vaughn Vernon, *Implementing Domain-Driven Design* (2013) and *Domain-Driven Design Distilled* (2016): aggregate design rules, context maps, a short strategic introduction.
- Robert C. Martin, *Clean Architecture* (2017) and the 2012 blog post of the same name.
- Alistair Cockburn, "Hexagonal Architecture" (2005); Jeffrey Palermo, "The Onion Architecture" (2008).
- Martin Fowler: "AnemicDomainModel", "CQRS", "Event Sourcing", "Patterns of Enterprise Application Architecture".
- Gregor Hohpe and Bobby Woolf, *Enterprise Integration Patterns*; Chris Richardson, *Microservices Patterns* (saga, transactional outbox).
- Alberto Brandolini, *Introducing EventStorming*.

## Related documents

[Cheat sheet](10-cheat-sheet.md) · [When not to use DDD](09-when-not-to-use-ddd.md) · [Exercises](11-exercises.md) · [Retrospective](13-retrospective.md) · [Design review: modular monolith](reviews/review-modular-monolith.md) · [Review: interview readiness](reviews/review-interview-readiness.md) · [Docs index](README.md)
