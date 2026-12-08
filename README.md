# Clean Architecture and DDD in .NET: a learning course

A teaching-quality reference application: **online order management** built phase by phase with Domain-Driven Design and Clean Architecture on **.NET 10**, plus a second bounded context (**Inventory**) integrated through messages, in a modular monolith. The code is the lesson; the [docs](docs/README.md) explain *why* every structural choice was made, with links to the exact files.

It is written for an experienced .NET developer who is new to DDD. It is also honest about cost: see [when not to use DDD](docs/09-when-not-to-use-ddd.md) and the [retrospective](docs/13-retrospective.md).

**Environment rule:** everything runs with **only the .NET SDK and NuGet packages**. No Docker, no external services, no global tools. The database is SQLite ([ADR-0001](docs/08-decision-records/adr-0001-sqlite-instead-of-postgres.md)); PostgreSQL is only a "what would change in production" reference.

## What is in it

- **Ordering** (the core): `Order` aggregate with a state machine and numbered invariants, value objects, strongly typed ids, `Result` instead of exceptions, a hand-written command/query dispatcher with decorators (no MediatR, no AutoMapper), EF Core with SQLite, a transactional outbox, optimistic concurrency, a read side, an anti-corruption layer for catalog prices, and Minimal API endpoints with RFC 9457 problem details and idempotency keys.
- **Inventory** (the second context): `StockItem` and `StockReservation`, all-or-nothing reservation, its own database, outbox, inbox and concurrency retry.
- **Integration**: contracts as plain records, an asynchronous in-memory bus, an explicit saga (`OrderFulfillmentProcess`) with a timeout, idempotent consumers.
- **Guard rails**: architecture tests (every rule proven against a deliberately bad fixture) and docs tests (links and type names must resolve).

## Architecture

```mermaid
flowchart LR
    client([HTTP client])

    subgraph host["Ordering.Api  (composition root, one process)"]
        direction LR
        api["Minimal API endpoints<br/>ProblemDetails, idempotency"]

        subgraph ordering["Ordering context"]
            direction TB
            oapp["Ordering.Application<br/>commands, queries, saga"]
            odom["Ordering.Domain<br/>Order aggregate, rules"]
            oinf["Ordering.Infrastructure<br/>EF Core, outbox, inbox, ACL"]
            oapp --> odom
            oinf --> oapp
        end

        subgraph inventory["Inventory context"]
            direction TB
            iapp["Inventory.Application<br/>reserve, release, retry"]
            idom["Inventory.Domain<br/>StockItem, StockReservation"]
            iinf["Inventory.Infrastructure<br/>EF Core, outbox, inbox"]
            iapp --> idom
            iinf --> iapp
        end

        subgraph shared["Shared (the only things both contexts may reference)"]
            contracts["Shared.Contracts<br/>integration events (records)"]
            messaging["Shared.Messaging<br/>IIntegrationEventBus, in-memory bus"]
        end
    end

    odb[("ordering.db<br/>SQLite")]
    idb[("inventory.db<br/>SQLite")]
    catalog["Catalog<br/>(in-memory stand-in)"]

    client --> api --> oapp
    oinf --> odb
    iinf --> idb
    oinf -. "anti-corruption layer" .-> catalog
    oinf -- "outbox -> publish" --> messaging
    messaging -- "deliver -> inbox" --> iinf
    iinf -- "outbox -> publish" --> messaging
    messaging -- "deliver -> inbox" --> oinf
    oapp -.-> contracts
    iapp -.-> contracts
```

Dependencies point **inwards**: Domain depends on nothing; Application on Domain; Infrastructure on Application; the Api wires everything. Ordering and Inventory never reference each other; they only share `Shared.Contracts` and `Shared.Messaging`. Both rules are architecture tests. More: [clean-architecture-overview.md](docs/02-architecture/clean-architecture-overview.md), [bounded-context-integration.md](docs/07-integration/bounded-context-integration.md).

The order flow in one line: *submit* (Ordering, one transaction: order + saga state + outbox row) → bus → *reserve* (Inventory, one transaction: stock + reservation + inbox row + outbox row) → bus → *confirm or cancel* (Ordering). See [saga-and-eventual-consistency.md](docs/07-integration/saga-and-eventual-consistency.md).

## Quick start

Requirements: the **.NET 10 SDK** (`dotnet --version`). Nothing else.

```text
dotnet restore
dotnet build
dotnet test
dotnet run --project src/Ordering.Api
```

`dotnet run` starts the API on **http://localhost:5080** in the Development environment. Try:

```text
curl http://localhost:5080/health/live
curl http://localhost:5080/health/ready
curl http://localhost:5080/openapi/v1.json
```

### Where the databases are

In Development the app creates two SQLite files, one per bounded context, under the Api project folder (the content root):

| File | Owner |
|---|---|
| `src/Ordering.Api/data/ordering.db` | Ordering (orders, outbox, inbox, saga state, idempotency keys) |
| `src/Ordering.Api/data/inventory.db` | Inventory (stock, reservations, outbox, inbox) |

The paths are configuration (`Persistence:DatabasePath`, `Inventory:Persistence:DatabasePath` in [appsettings.json](src/Ordering.Api/appsettings.json)). Schema creation and demo data are **opt-in and Development only** ([appsettings.Development.json](src/Ordering.Api/appsettings.Development.json)): one demo customer, and demo stock of `TSHIRT-BLUE-M` 50, `MUG-WHITE` 5, `BOOK-EUR` 1. There are no EF migrations; see [sqlite-vs-production-database.md](docs/05-infrastructure/sqlite-vs-production-database.md). The tests never touch these files; they use in-memory SQLite.

### Reset the database

Stop the app, delete the `data` folder, start the app again:

```text
rm -r src/Ordering.Api/data            # bash
Remove-Item -Recurse src\Ordering.Api\data   # PowerShell
dotnet run --project src/Ordering.Api
```

### Run the scenarios

[src/Ordering.Api/requests/ordering.http](src/Ordering.Api/requests/ordering.http) contains the click-through scenarios (happy path, validation failures, conflicts, idempotency). Open it in Visual Studio, Rider, or VS Code with the *REST Client* extension, start the API, and send the requests top to bottom. After **submit**, the order is confirmed by the Inventory saga within a few seconds: `GET` the order and watch `Submitted` become `Confirmed`. Order a quantity that exceeds the demo stock (6 mugs) and it becomes `Cancelled` with the reason `InsufficientStock`.

## Project map

```text
src/
  Ordering.Domain          no dependencies: aggregate, value objects, Result, domain events, repository ports
  Ordering.Application     use cases, dispatcher and decorators, ports, saga (OrderFulfillmentProcess)
  Ordering.Infrastructure  EF Core + SQLite, outbox, inbox, read model, anti-corruption layer, health checks
  Ordering.Api             composition root, Minimal API endpoints, ProblemDetails, idempotency
  Inventory.Domain         StockItem, StockReservation, reservation service
  Inventory.Application    reserve/release/replenish, concurrency retry, inbox decorator
  Inventory.Infrastructure EF Core + SQLite (separate database), outbox, inbox
  Shared.Contracts         integration events: immutable records only, zero dependencies
  Shared.Messaging         bus abstraction + in-memory bus (Channel-based, retries, dead letters)
tests/
  Ordering.Domain.UnitTests, Ordering.Application.UnitTests     rules and use cases, no database
  Ordering.Infrastructure.IntegrationTests                      SQLite in-memory, shared open connection
  Ordering.Api.IntegrationTests                                 WebApplicationFactory
  Inventory.Domain.UnitTests, Inventory.Application.UnitTests   the second context
  Integration.Tests                                             cross-context saga, deterministic, no delays
  Ordering.Architecture.Tests                                   layering, boundaries, provider isolation
  Docs.Tests                                                    links and type names in the docs resolve
docs/                       the course (start at docs/README.md)
CLAUDE.md                   standing rules for working in this repository
```

## Where to go next

| I want to... | Go to |
|---|---|
| Follow the course in order, with time estimates | [docs/README.md](docs/README.md) |
| Only have two hours | [the fast track](docs/README.md#if-you-only-have-2-hours) |
| Read the code in a good order | [Read the code in this order](docs/README.md#read-the-code-in-this-order) |
| Find a pattern quickly | [cheat sheet](docs/10-cheat-sheet.md) |
| See why a decision was made | [ADR index](docs/08-decision-records/README.md) |
| Decide if DDD fits my project | [when not to use DDD](docs/09-when-not-to-use-ddd.md) |
| Practise | [exercises](docs/11-exercises.md) |
| Keep docs and code in sync | [keeping docs honest](docs/12-keeping-docs-honest.md) |

## Related documents

[Docs index](docs/README.md) · [Cheat sheet](docs/10-cheat-sheet.md) · [CLAUDE.md](CLAUDE.md)
