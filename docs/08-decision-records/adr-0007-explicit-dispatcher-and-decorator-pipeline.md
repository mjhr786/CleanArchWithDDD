# ADR-0007: An explicit command/query dispatcher with a decorator pipeline

**Status:** Accepted

Related: [CommandDispatcher.cs](../../src/Ordering.Application/Messaging/CommandDispatcher.cs), [QueryDispatcher.cs](../../src/Ordering.Application/Messaging/QueryDispatcher.cs), [Pipelines.cs](../../src/Ordering.Application/Messaging/Pipelines.cs), [Decorators](../../src/Ordering.Application/Messaging/Decorators/), [use-cases-and-handlers.md](../04-application-layer/use-cases-and-handlers.md), [CLAUDE.md](../../CLAUDE.md).

## Context

The Api needs one way to run a use case, and every use case needs the same cross-cutting behaviour (logging, input validation, commit and event dispatch). [CLAUDE.md](../../CLAUDE.md) excludes MediatR and AutoMapper (licensing, hidden magic) and asks for "a small, explicit command/query dispatcher so the mechanics are visible". The Application layer also may not reference a DI container package.

## Decision

- Marker interfaces `ICommand<TResult>` and `IQuery<TResult>`; one handler interface for each (`ICommandHandler<TCommand, TResult>`, `IQueryHandler<TQuery, TResult>`) returning `Result<TResult>`; `Unit` for "no value".
- **Two dispatchers**, `ICommandDispatcher.SendAsync` and `IQueryDispatcher.QueryAsync`. They find the handler through `System.IServiceProvider` (base class library, no package), using a small cached generic "invoker" per command type to bridge `ICommand<TResult>` to `ICommandHandler<TCommand, TResult>`.
- **Cross-cutting behaviour is a decorator**: a class that implements the same handler interface and wraps another one. Because decorators are generic over the command, each has a tiny **factory** (`ICommandDecoratorFactory`) that the dispatcher applies per request.
- The pipeline is **an ordered list built in exactly one place**, `Pipelines.ForCommands` / `ForQueries`, outermost first:
  - commands: `Logging, Validation, UnitOfWork`;
  - queries: `Logging, Validation` (no unit of work: nothing to commit).
- Registration is in the Api ([`AddApplication`](../../src/Ordering.Api/Composition/ApplicationServiceCollectionExtensions.cs)): an assembly scan registers handlers, validators and event handlers under their interfaces; dispatchers are scoped so the pipeline shares the request's unit of work.

## Why

- **Visible mechanics.** Each dispatcher is about 80 lines, and the three decorators are about 40 lines each. Nothing is discovered by convention at run time except the handler lookup, which is one line of `GetService`.
- **Order is explicit and testable.** A list in one file, with a doc comment per position and [tests that show what each wrong order breaks](../../tests/Ordering.Application.UnitTests/Messaging/DecoratorOrderTests.cs).
- **Commands and queries are different on purpose**: separate dispatchers allow separate pipelines (queries get no transaction).
- **No framework lock-in.** Handlers are plain classes with one method; moving to another mediator (or none) means changing the dispatcher, not 11 handlers.

## Alternatives considered

- **MediatR / any mediator library.** Same capabilities; excluded for licensing and magic. We show the mechanism instead.
- **Inject each handler straight into the Api endpoint** (no dispatcher). Simplest, but every endpoint would repeat logging, validation and commit, or forget them; the pipeline needs a single entry.
- **A decorator library (Scrutor) or container-specific decorator registration.** Not on the allowed-dependency list, and it moves the order decision into container registration code where it is hard to test and easy to reorder by accident.
- **Source-generated dispatch.** Faster and AOT-friendly; far more machinery than a teaching repo needs.
- **One dispatcher for both**, differentiated by marker. Fewer classes, but then "queries never get a unit of work" becomes a runtime `if` instead of a structural fact.

## Trade-offs

- The invoker uses reflection once per command type (`MakeGenericType`, cached). Negligible for a web request; not trim/AOT friendly.
- Commands and queries duplicate their decorators (about 40 lines each for logging and validation). We accept the duplication to keep the two sides independent.
- The dispatcher resolves handlers through `IServiceProvider.GetService`, a service-locator style call. It lives in composition-level code (the dispatcher), never in a handler.
- A missing handler fails at the first call (a clear `InvalidOperationException`), not at startup. [`ApplicationCompositionTests`](../../tests/Ordering.Api.IntegrationTests/ApplicationCompositionTests.cs) catches it in the test run instead.

## What would change in production

- Authorization and idempotency (a command id with de-duplication) as additional decorators; position decided in `Pipelines`.
- Retry for transient failures in a decorator placed *inside* logging and *outside* the unit of work, with care that the whole command, not half, is retried.
- Metrics and tracing (a decorator that starts an activity per command).
- Optionally a startup check that every command has exactly one handler, so the failure is at boot.

## Common mistakes

- Reordering `Pipelines` "for tidiness" without reading why the order is what it is.
- Registering the decorators themselves as handlers in the container (our scan skips open generic types for this reason; the composition test would fail).
- A handler that calls another handler directly, bypassing the pipeline (and its commit). Compose through the dispatcher or put shared logic in the domain.
- Making dispatchers singletons while the unit of work is scoped.

## Related documents

[Use cases and handlers](../04-application-layer/use-cases-and-handlers.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md) · [ADR index](README.md)
