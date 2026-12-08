# Architecture decision records: index

Every significant decision of the project, in the order it was made. Format of each record: **Context, Decision, Why, Alternatives considered, Consequences** (older records call this last section *Trade-offs*; same content), **Common mistakes**, and *What would change in production* where the teaching version simplifies. Each record starts with the code it governs.

All records were written and accepted during the build of this repository (date 2026-12-08, the day the phases were completed).

## By decision area

| Area | Records |
|---|---|
| Environment and structure | 0001, 0002, 0003, 0023 |
| Domain model | 0004, 0005, 0006, 0017, 0018 |
| Application layer | 0007, 0008, 0010 (0009 history) |
| Persistence and messaging | 0011, 0019, 0020, 0021, 0022 |
| HTTP edge | 0012, 0013 |
| Integration | 0014, 0015, 0016, 0022, 0023 |

## All records

| ADR | Title | Status | Date |
|---|---|---|---|
| [0001](adr-0001-sqlite-instead-of-postgres.md) | SQLite instead of PostgreSQL | Accepted | 2026-12-08 |
| [0002](adr-0002-clean-architecture-solution-layout.md) | Clean Architecture solution layout, composition root, SQLite isolation convention | Accepted | 2026-12-08 |
| [0003](adr-0003-test-stack-versions.md) | Test stack versions (FluentAssertions 7.x, xUnit v2) | Accepted | 2026-12-08 |
| [0004](adr-0004-outside-values-enter-as-arguments.md) | Order limit and current time enter the aggregate as arguments | Accepted | 2026-12-08 |
| [0005](adr-0005-result-for-expected-failures-exceptions-for-bugs.md) | `Result` for expected failures, exceptions for programming errors | Accepted | 2026-12-08 |
| [0006](adr-0006-repository-interfaces-live-in-the-domain.md) | Repository interfaces live in the Domain | Accepted | 2026-12-08 |
| [0007](adr-0007-explicit-dispatcher-and-decorator-pipeline.md) | Explicit command/query dispatcher with a decorator pipeline (no MediatR) | Accepted | 2026-12-08 |
| [0008](adr-0008-reads-bypass-the-aggregate.md) | Reads bypass the aggregate (lightweight CQRS, separate read repositories) | Accepted | 2026-12-08 |
| [0009](adr-0009-domain-events-dispatched-after-commit.md) | Domain events dispatched after commit | Superseded in part by ADR-0010 | 2026-12-08 |
| [0010](adr-0010-domain-events-dispatched-before-commit.md) | Domain events are dispatched inside the save, before the commit | Accepted | 2026-12-08 |
| [0011](adr-0011-outbox-version-token-and-sqlite-storage.md) | Outbox, version token and SQLite storage conversions (umbrella; see 0019, 0020) | Accepted | 2026-12-08 |
| [0012](adr-0012-error-mapping-and-problem-details.md) | One error table and RFC 9457 problem details | Accepted | 2026-12-08 |
| [0013](adr-0013-idempotency-keys-at-the-http-edge.md) | Idempotency keys at the HTTP edge | Accepted | 2026-12-08 |
| [0014](adr-0014-all-or-nothing-stock-reservation.md) | Multi-SKU reservation is all-or-nothing in one transaction | Accepted | 2026-12-08 |
| [0015](adr-0015-one-shared-contracts-project.md) | One `Shared.Contracts` project | Accepted | 2026-12-08 |
| [0016](adr-0016-orchestrated-saga-inbox-and-timeout.md) | Orchestrated saga, inbox per context, timeout that cancels | Accepted | 2026-12-08 |
| [0017](adr-0017-strongly-typed-ids.md) | Strongly typed identifiers | Accepted | 2026-12-08 |
| [0018](adr-0018-small-aggregates-reference-by-id.md) | Small aggregates that reference each other by id | Accepted | 2026-12-08 |
| [0019](adr-0019-transactional-outbox.md) | Transactional outbox for integration events | Accepted | 2026-12-08 |
| [0020](adr-0020-manual-version-concurrency-token.md) | A manual `Version` concurrency token, hidden in Infrastructure | Accepted | 2026-12-08 |
| [0021](adr-0021-anti-corruption-layer-for-catalog-prices.md) | Anti-corruption layer around the Catalog | Accepted | 2026-12-08 |
| [0022](adr-0022-inbox-for-idempotent-consumers.md) | Inbox table for idempotent consumers | Accepted | 2026-12-08 |
| [0023](adr-0023-modular-monolith-with-a-database-per-context.md) | Modular monolith with one database per context | Accepted | 2026-12-08 |

## Reading a superseded record

[ADR-0009](adr-0009-domain-events-dispatched-after-commit.md) is kept on purpose: it shows the first design, its named weakness (a crash between commit and publish) and why [ADR-0010](adr-0010-domain-events-dispatched-before-commit.md) replaced it. Do not delete superseded records; mark them.

## Adding a record

Next number, same template, a "code this governs" line with real links, an entry here, and a row in [../README.md](../README.md). The docs test project checks that every link and referenced type resolves ([keeping docs honest](../12-keeping-docs-honest.md)).
