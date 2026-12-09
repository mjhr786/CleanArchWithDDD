# Review: can a reader answer any DDD / Clean Architecture interview question after this course?

**Date:** 2026-12-09. **Stance:** principal architect, reviewing the docs and the code *as a learning product*. **Status:** findings first; afterwards **I-01** (as [14-interview-questions.md](../14-interview-questions.md), which also covers I-02, I-03, I-06, I-07, I-08 and I-09), **I-04** and **I-05** were fixed. Open: I-10, I-11, I-12 (the Q&A's "Further reading" part partly covers I-12).

The earlier [design review](review-modular-monolith.md) asked "is the design sound?". This one asks a different question: **if someone reads everything here, what interview questions can they still not answer, and what in the material would mislead them?**

## How this review was done (and its limits)

- I ran `dotnet build` (0 warnings, 0 errors) and `dotnet test`: **552 tests, 0 failures** (Ordering.Domain 202, Ordering.Application 84, Ordering.Architecture 84, Ordering.Api 49, Ordering.Infrastructure 43, Integration 32, Inventory.Domain 29, Inventory.Application 20, Docs 9).
- I read the docs index, the root README, the Clean Architecture overview, the context map, entities vs value objects, the cheat sheet, the "when not to use" page, and the table of contents of the retrospective and exercises. I read `Order`, the base classes, `Money`, the state machine, one handler and the pipeline. I searched all docs and sources for a list of about 60 interview terms.
- I did **not** read every one of the 60 docs line by line. A finding below that says "absent" means a keyword search found nothing; a finding that says "stale" means I opened both sides and compared them.

## Verdict

**Strong on tactical DDD and on *how* this one codebase works; thin on the vocabulary, the comparisons and the theory an interviewer tests.** A reader who completes the course can *build* what is here and defend most of its decisions. They would stumble on questions that ask them to step outside this repository: "how does Clean Architecture differ from Onion and Hexagonal?", "what are the context-mapping patterns?", "is Dependency Injection the same as Dependency Inversion?". Those answers are not in the docs, and an interview is mostly those questions.

| Area | Readiness | Why |
|---|---|---|
| Tactical DDD (entity, value object, aggregate, domain event, domain service, specification, repository, factory) | **Strong** | Each has a doc, a numbered invariant list, real code, tests, and "common mistakes". |
| Clean Architecture mechanics (dependency rule, ports and adapters, composition root, layer contents) | **Strong** | Compile-time vs run-time arrow explained; architecture tests with bad fixtures prove it. |
| Application layer (CQRS-lite, decorators, validation levels, unit of work) | **Strong** | Honest about what is *not* CQRS (no separate store, no event sourcing). |
| Distributed concerns (outbox, inbox, saga, idempotency, eventual consistency) | **Strong, more than most interviews need** | Rare depth; the retrospective admits where it is over-built. |
| Strategic DDD vocabulary (subdomain types, all context-map patterns) | **Partial** | Core/supporting/generic and four patterns appear; three patterns are never named. |
| Architecture-style comparisons (Onion, Hexagonal, Clean, Layered, Vertical Slice) | **Weak** | Only N-tier is compared. No Onion, no side-by-side of the others. |
| Principles behind the patterns (SOLID, DIP vs DI vs IoC) | **Missing** | The word "SOLID" does not occur in the docs. |
| Event sourcing, testing strategy, "interview-shaped" Q&A | **Missing** | Event sourcing is only a sentence in the CQRS page; no testing-strategy page; no Q&A. |

## Findings

Severity means "how likely an interviewer hits it". **Gap** = something to add; **Stale** = something that is now wrong.

| ID | Type | Severity | Finding |
|---|---|---|---|
| [I-01](#i-01-gap-high-there-is-no-interview-shaped-entry-point) | Gap | High | No interview-shaped entry point: no Q&A, no glossary |
| [I-02](#i-02-gap-high-clean-architecture-is-never-placed-among-its-siblings) | Gap | High | Clean Architecture is never compared with Onion, Hexagonal, Layered or Vertical Slice |
| [I-03](#i-03-gap-high-the-principles-underneath-are-never-named) | Gap | High | SOLID and "DIP vs DI vs IoC" are never explained |
| [I-04](#i-04-stale-high-the-context-map-doc-describes-classes-and-contracts-that-do-not-exist) | Stale | High | The context-map doc describes classes and message fields that do not exist |
| [I-05](#i-05-stale-medium-two-code-comments-and-one-paragraph-still-describe-the-superseded-event-timing) | Stale | Medium | Two code comments and one doc paragraph still describe the *superseded* event timing |
| [I-06](#i-06-gap-medium-context-mapping-is-half-covered) | Gap | Medium | Context mapping: Partnership, Separate Ways and Open Host Service are never defined |
| [I-07](#i-07-gap-medium-the-docs-never-say-how-ddd-and-clean-architecture-relate) | Gap | Medium | Nothing says how DDD and Clean Architecture relate (they are independent) |
| [I-08](#i-08-gap-medium-no-testing-strategy-page) | Gap | Medium | No testing-strategy page (what is tested at which layer, and why) |
| [I-09](#i-09-gap-medium-event-sourcing-and-cqrs-boundaries-are-one-paragraph) | Gap | Medium | Event sourcing is one paragraph; "CQRS vs CQS vs Event Sourcing" is not drawn |
| [I-10](#i-10-gap-low-the-you-will-be-able-to-claims-cannot-be-self-tested) | Gap | Low | "You will be able to" claims cannot be self-tested |
| [I-11](#i-11-gap-low-the-prior-reviews-open-items-are-unresolved-and-unlinked-from-the-lessons) | Gap | Low | The prior review's open items are not reflected in the lessons that teach the same thing |
| [I-12](#i-12-gap-low-no-primary-sources-are-cited) | Gap | Low | No primary sources (Evans, Vernon, Martin, Cockburn, Palermo) are cited |

---

### I-01 (Gap, High): there is no interview-shaped entry point

**What:** the docs are organised by *layer* (modules 01 to 07), which is the right order to **learn**. Interview questions are organised by *concept and contrast* ("entity vs value object", "domain service vs application service", "why repositories in the Domain?"). Searching the docs for `interview` finds nothing. The [cheat sheet](../10-cheat-sheet.md) maps *pattern → file → smell*, which helps recall, but it has no one-paragraph answers and no contrasts.

**Why it matters for your goal:** knowing where a pattern lives in this repo is not the same as being able to say it aloud in 60 seconds with a trade-off. The material to answer is all here; it is just not assembled in the shape the question arrives in.

**Proposed fix:** one new document, `docs/14-interview-questions.md`, about 60 questions in five groups (strategic DDD, tactical DDD, Clean Architecture, application and infrastructure, distributed concerns). Each entry: the question, a 3 to 5 line answer, a **follow-up an interviewer will ask**, and a link to the doc and file that proves it. A second, shorter `docs/15-glossary.md` (one line per term, with the contrast term: *Entity / Value Object*, *Domain Service / Application Service*, *Domain Event / Integration Event*, *Saga / Process Manager*, *ACL / Adapter*). Both would be covered by `Docs.Tests` automatically.

**Cost:** about a day. Highest value of everything in this list.

### I-02 (Gap, High): Clean Architecture is never placed among its siblings

**Where:** [clean-architecture-overview.md](../02-architecture/clean-architecture-overview.md) compares only against **classic N-tier**. A keyword search finds "hexagonal" in 3 files (as a synonym for ports and adapters) and **no** mention of *Onion*, *Screaming Architecture*, *Humble Object*, or a Uncle Bob / Cockburn / Palermo attribution. "Vertical slice" appears once, as a rejected alternative.

**What an interviewer asks:** "Clean vs Onion vs Hexagonal: what is actually different?" "Is Clean Architecture just layered architecture?" "Where do use cases live in Onion?" "When would you pick vertical slices over this?"

**Proposed fix:** add one section to the overview (or a new `02-architecture/architecture-styles-compared.md`) with a table: style, origin, what it names its layers, what it adds, and the **honest answer that the three share one idea, dependencies point at the domain, and differ mostly in vocabulary and in how prescriptive the inner rings are**. Include a vertical-slice paragraph that says when it beats layers (many independent CRUD features) and how it can be *combined* with this design (slice the Application layer by feature, which this repo already does under `Orders/Commands`).

### I-03 (Gap, High): the principles underneath are never named

**What:** the code is a worked example of the Dependency Inversion Principle, but the docs never use the term "SOLID", and "inversion of control" is absent. The overview says "port belongs to the layer that needs it", which is DIP stated without its name.

**What an interviewer asks:** "Dependency Inversion, Dependency Injection and Inversion of Control: are they the same?" "Which SOLID principle does Clean Architecture rest on?" "Why is `IOrderRepository` in the Domain and not next to its implementation?"

**Proposed fix:** a half-page box in the overview, using this repo for every sentence: **DIP** (a principle: both sides depend on an abstraction owned by the higher level, see `IOrderRepository`), **DI** (a technique: constructor injection, see any handler), **IoC container** (a tool: used only in the composition root `Program.cs`), and the **Service Locator** warning (the Application layer takes `IServiceProvider` in the pipelines; say why that is acceptable *there* and not in handlers). Then one line each for S, O, L, I linking to a real class (for example Open/Closed: add a decorator without touching a handler).

### I-04 (Stale, High): the context-map doc describes classes and contracts that do not exist

**Where:** [bounded-contexts-and-context-map.md](../01-strategic-design/bounded-contexts-and-context-map.md).

**What (checked against `src/`):**
- The diagram and table name `PricingAdapter`, `InventoryEventsAdapter`, `OrderEventsAdapter` and `ProductSnapshot`. **None of these exist** (zero matches in `src/`). The real classes are [CatalogPriceProvider.cs](../../src/Ordering.Infrastructure/AntiCorruption/CatalogPriceProvider.cs), [CatalogTranslator.cs](../../src/Ordering.Infrastructure/AntiCorruption/CatalogTranslator.cs) and the domain type [PriceQuote.cs](../../src/Ordering.Domain/Orders/PriceQuote.cs). The page's own banner says such names are "planned", but the phase that built them is closed.
- The contracts table says `StockReserved { OrderId, ReservationId }` and `StockReservationFailed { OrderId, Skus[] }`. The real records are [StockReservedIntegrationEvent.cs](../../src/Shared.Contracts/Inventory/StockReservedIntegrationEvent.cs) (`OrderId`, `Lines`) and [StockReservationFailedIntegrationEvent.cs](../../src/Shared.Contracts/Inventory/StockReservationFailedIntegrationEvent.cs) (`Reason`, a single `Sku`). The table also omits the `EventId` / `CorrelationId` / `OccurredOn` envelope every event carries.
- The decision section says "**No shared kernel**" and "the only shared things are the SKU identifier and the contract definitions". The code has `Shared.Contracts` **and** `Shared.Messaging`, and (per the [earlier review](review-modular-monolith.md#r-04-high-728-lines-are-copied-byte-for-byte-between-the-two-contexts)) 728 lines of plumbing copied between the contexts. A reader will quote this decision in an interview and be asked "so what is `Shared.Messaging` then?".

**Why it is the worst item here:** this is the page a reader uses to learn *strategic* design, and it is the one place where the docs and code visibly disagree. `Docs.Tests` cannot catch it because the stale names are in code font without a namespace, which the test deliberately ignores.

**Proposed fix:** replace the planned names with the real ones; regenerate the contract table from the records; reword the decision as "no shared **domain** kernel; a shared **published language** (`Shared.Contracts`) and a shared **technical** kernel (`Shared.Messaging`)", which is the accurate Evans terminology.

### I-05 (Stale, Medium): two code comments and one paragraph still describe the superseded event timing

- [Ordering AggregateRoot.cs:7](../../src/Ordering.Domain/Abstractions/AggregateRoot.cs#L7) and [Inventory AggregateRoot.cs:7](../../src/Inventory.Domain/Abstractions/AggregateRoot.cs#L7) say the Application layer publishes events "**after the transaction commits**". The decision in force ([ADR-0010](../08-decision-records/adr-0010-domain-events-dispatched-before-commit.md)) dispatches **inside the save, before the commit**, so the handlers' writes roll back together. This is the single most-quoted base class in the repo and the one a reader opens first; its comment teaches the opposite of the current design.
- [domain-events.md:49](../03-domain-layer/domain-events.md) still says events are "lost on a crash between commit and dispatch ... We note this now and build it later". The outbox exists and is documented ([outbox-pattern.md](../05-infrastructure/outbox-pattern.md)). Rewrite as past tense with a link.

**Proposed fix:** three one-line edits. Add a `Docs.Tests` check or an architecture-style test that greps the two `AggregateRoot` summaries for the words "after the transaction commits" if you want this class of drift caught automatically.

### I-06 (Gap, Medium): context mapping is half covered

The page names Customer-Supplier, Conformist, Published Language, Anti-Corruption Layer and (as rejected) Shared Kernel and Open Host Service in passing. **Partnership** and **Separate Ways** are never mentioned, and Open Host Service is a rejected bullet, not a definition. These are the standard list of seven or eight relationships in the "Domain-Driven Design Distilled" and the Blue Book chapter on context maps.

**Proposed fix:** a reference table in that page with all patterns: one-line definition, who has power (upstream or downstream), and **which one this repo uses and where**, or "not used here and why". Add the missing definition that a bounded context is a *linguistic* boundary first (same word, different meaning: *Product* in Catalog vs Ordering vs Inventory), which is the interviewer's favourite opener.

### I-07 (Gap, Medium): the docs never say how DDD and Clean Architecture relate

The two are taught as one package. The most common interview trap is "is Clean Architecture the same as DDD?". The correct answer: **they are independent**. DDD is about *modelling* the business (language, boundaries, aggregates); Clean Architecture is about *dependency direction*. You can do either alone: DDD with a layered CRUD stack, Clean Architecture with an anemic model. They fit because Clean Architecture gives the domain model a protected place to live.

**Proposed fix:** one short section in [how-to-read-this-section.md](../01-strategic-design/how-to-read-this-section.md) or the overview, with a 2×2 (DDD yes/no × Clean Architecture yes/no) and an example class of project for each cell. The [anemic-vs-rich page](../03-domain-layer/anemic-vs-rich-domain-model.md) already holds the material for the "Clean Architecture without DDD" corner.

### I-08 (Gap, Medium): no testing-strategy page

The repo has a model test suite: domain unit tests with no mocks, application tests with hand-written fakes, SQLite in-memory integration tests, `WebApplicationFactory` API tests, architecture tests with bad fixtures, and saga tests with a fake clock. The *reasoning* ("what is tested where, and why that layer") is spread over a dozen pages. A search for "test pyramid" or "testing strategy" finds nothing.

**Proposed fix:** one page, `docs/02-architecture/testing-strategy.md`, with a table: layer → what the test proves → what it uses (nothing / fakes / real DB / real HTTP) → example file → speed. Include the interview question "why fakes over mocks?" and "what would you not unit test?".

### I-09 (Gap, Medium): event sourcing and CQRS boundaries are one paragraph

[cqrs-explained.md](../04-application-layer/cqrs-explained.md) is honest and good, but event sourcing is covered in a sentence or two. Interviewers routinely ask for the three-way distinction: **CQS** (a method either changes state or returns a value; Meyer), **CQRS** (separate models for commands and queries; may share one database), **Event Sourcing** (state *is* the event log; independent of CQRS). They also ask "why is this not event sourced?" and "how would you version events?" (the second is touched in three docs but never in one place).

**Proposed fix:** extend that page with the three-term table, a "what this repo has on each axis" row (CQS: yes; CQRS: lightweight, one database; Event Sourcing: no, with the reason), and a short "event versioning and upcasting" note that links [ADR-0015](../08-decision-records/adr-0015-one-shared-contracts-project.md).

### I-10 (Gap, Low): the "you will be able to" claims cannot be self-tested

I checked the index's reading-time totals: modules 01 to 07 are about 46,000 words, which is about 4 h 15 min at 180 words per minute, so the index's "about 4 h 05 min" is close enough. The weakness is different: each module ends with "After this module you will be able to ...", but nothing lets a reader verify that.

**Proposed fix:** end each module with three self-check questions that link to the Q&A proposed in I-01 (a hook, not new text).

### I-11 (Gap, Low): the prior review's open items are unresolved and unlinked from the lessons

Several lessons teach a rule that the [earlier review](review-modular-monolith.md) found the code **not following**: for example INV-INV-06 "a held reservation always has its stock reserved" (R-03: `StockItem.Reserve` is public), the "no business rules in Application" rule (R-01: the saga reads `Order.Status`), and "the same problem has one answer" (R-05: only Inventory retries). A learner who studies those lessons and then reads the code will find the exception and not know whether it is a trap, a bug or a choice.

**Proposed fix:** either fix the code, or add an "Known deviations" box to each affected lesson that says so and links the finding. A deliberate, documented exception is a better lesson than a silent one; it is also a real interview answer ("here is where we bent the rule, and why").

### I-12 (Gap, Low): no primary sources are cited

Neither the README nor any doc points the reader at the books the terms come from (Evans' *Domain-Driven Design*, Vernon's *Implementing Domain-Driven Design* and *Domain-Driven Design Distilled*, Martin's *Clean Architecture*, Cockburn's Hexagonal Architecture article, Palermo's Onion Architecture articles, Hohpe and Woolf for messaging patterns, Richardson's *Microservices Patterns* for outbox and saga). An interviewer will use those names. A "Further reading" section in the index costs ten lines and lets the reader check this course against the source.

## What is already excellent (do not change)

- **Honesty about cost.** [when-not-to-use](../09-when-not-to-use-ddd.md) quantifies ceremony (about 70% of lines in the sample feature) and lists over-engineering signs. This is exactly the maturity an interviewer looks for: knowing when *not* to apply a pattern.
- **Every rule has a test, and every test has a bad fixture** ([RuleSelfTests](../../tests/Ordering.Architecture.Tests/RuleSelfTests.cs)). Few teaching repos prove their guard rails can fail.
- **Docs that cannot lie about links or type names** (`Docs.Tests`). I-04 and I-05 show the one hole left: stale names without a namespace, and prose about *behaviour*.
- **Numbered invariants** (INV-ORD-01 to 13) tied to code and tests. This is the best way to teach "an aggregate protects invariants".
- **Each doc follows Context / Decision / Why / Alternatives / Trade-offs / Common mistakes**, which doubles as the structure of a good interview answer.
- **Rich domain by construction**: private constructors, no public setters, `Result` for expected failures, outside values as arguments, derived totals. `Order` reads as a textbook.

## Interview questions this course already answers well

Entity vs value object · why aggregates are small and reference each other by id · what an invariant is and where it is enforced · anemic vs rich model · domain events vs integration events · why repositories return aggregates and never `IQueryable` · where validation belongs (three levels) · why reads bypass the aggregate · optimistic concurrency · transactional outbox and inbox · idempotency keys · saga vs two-phase commit · modular monolith vs microservices · anti-corruption layer · "when is DDD overkill?"

## Interview questions it cannot yet answer fully

| Question | What is missing | Finding |
|---|---|---|
| "Clean vs Onion vs Hexagonal?" | Only N-tier is compared | I-02 |
| "DIP vs DI vs IoC?" "Which SOLID principle?" | The terms never appear | I-03 |
| "List the context-mapping patterns." | 3 of about 8 never defined | I-06 |
| "Is Clean Architecture the same as DDD?" | Relationship never stated | I-07 |
| "CQS vs CQRS vs Event Sourcing?" | One paragraph | I-09 |
| "How do you test this architecture?" | No single page | I-08 |
| "Domain service vs application service?" | Both explained, never contrasted side by side | I-01 (glossary) |
| "What is a Factory in DDD?" | `Order.StartDraft` is a static factory method; the term is mentioned in 3 docs but not taught | I-01 |
| "What is a Module in DDD, and how do you pick bounded-context size?" | Not covered | I-01 |

## Proposed order of work

1. **Fix the stale items first** (I-04, I-05): about an hour, no design decisions, and they are the only places the course actively misleads.
2. **I-01** (Q&A and glossary): the single biggest step toward the stated goal.
3. **I-02 + I-03 + I-07** together, as one section in the architecture module: they are the same conversation.
4. **I-06, I-09, I-08** as additions to existing pages.
5. **I-11** after you decide which of the earlier review's findings you will fix in code.
6. **I-10, I-12** as housekeeping.

## Questions for you

1. Should I-01 be one Q&A file, or woven into each module as an "In an interview" box? I recommend **one file**: it is easier to revise from the night before.
2. Do you want the code deviations from the earlier review fixed (R-01, R-03, R-05) before the lessons are updated, or documented as "known deviations" (I-11)? Fixing teaches more; documenting is faster.
3. Are Onion, Hexagonal and Vertical Slice in scope, or should the course stay strictly with Clean Architecture and mention the others in two lines?

## Related documents

- [Design review: the modular-monolith phase](review-modular-monolith.md): the design findings (R-01 to R-17) that I-11 refers to.
- [Cheat sheet](../10-cheat-sheet.md): the pattern table that the proposed Q&A would complement.
- [Retrospective](../13-retrospective.md): the shortcuts and gaps that were already known.
- [Keeping the docs honest](../12-keeping-docs-honest.md): how `Docs.Tests` works, and the limit that I-04 exposes.
- [Docs index](../README.md)
