# ADR-0004: Outside values (order limit, current time) enter the aggregate as arguments

**Status:** Accepted

Related: [aggregates-and-invariants.md](../01-strategic-design/aggregates-and-invariants.md) (INV-ORD-04 left this open), [domain-events.md](../03-domain-layer/domain-events.md), [Order.cs](../../src/Ordering.Domain/Orders/Order.cs), [OrderLimits.cs](../../src/Ordering.Domain/Orders/OrderLimits.cs).

## Context

INV-ORD-04 says the order total never exceeds a **configurable** limit, re-checked on `Submit` because the limit may have been lowered after lines were added. The Domain must not read configuration (no packages, no `IConfiguration`, no ambient state). Events also need a timestamp, and the Domain should not call `DateTime.UtcNow`, or tests become time-dependent.

## Decision

- The limit travels as an [`OrderLimits`](../../src/Ordering.Domain/Orders/OrderLimits.cs) **value object passed to each method that needs it**: `AddLine`, `ChangeLineQuantity`, `Submit`. The *rule* (`limits.IsExceededBy(total)`) is applied in the aggregate; the *value* is supplied by the Application layer from configuration.
- The current time is a `DateTimeOffset now` **argument** of every state-changing method; the Application layer takes it from `TimeProvider`.
- `OrderLimits.Of(x)` throws for `x <= 0`: a bad limit is a configuration bug, not user input.

## Why

- The aggregate stays a pure function of its state and arguments: no hidden inputs, trivially testable (`Now` and `GenerousLimit` in [TestData](../../tests/Ordering.Domain.UnitTests/Support/TestData.cs)).
- Passing it per call fits the strategy doc: the limit can **change between calls**, and `Submit` must check the *current* one.
- The Domain keeps zero dependencies, so the [architecture tests](../../tests/Ordering.Architecture.Tests/LayerDependencyTests.cs) stay simple.

## Alternatives considered

- **Inject an `IOrderLimitProvider` into the aggregate.** Aggregates are created by factories and rehydrated by the ORM, so they should not hold services. It also makes tests need fakes.
- **Store the limit on the Order at creation.** Contradicts "the limit may have been lowered after lines were added" (re-check at Submit).
- **A static `OrderPolicy.MaxTotal`.** Global mutable state, shared between tests, invisible dependency.
- **A domain service that checks the limit** (aggregate calls nothing, the service validates). Splits INV-ORD-04 from the other invariants, so the aggregate no longer guarantees it alone.
- **`TimeProvider` injected / ambient `DateTime.UtcNow`.** Hidden input; tests need to freeze the clock.

## Trade-offs

- Callers must pass `limits` and `now` on every call, which is some noise.
- A caller could pass a *wrong* limit. The Application layer is trusted to supply the configured one; an Application test checks it ([`AddOrderLine_hands_the_configured_limit_to_the_aggregate`](../../tests/Ordering.Application.UnitTests/Orders/CommandHandlerTests.cs)); the value comes through the [`IOrderLimitsProvider`](../../src/Ordering.Application/Abstractions/IOrderLimitsProvider.cs) port.
- One number is read as "in the order's currency". Per-currency limits are a simplification we accept.

## What would change in production

- Limits per currency, per customer segment or per channel, loaded from a rules store, with an audit trail.
- A clock abstraction in the Application layer with a fixed implementation for tests (`TimeProvider` ships with .NET).

## Common mistakes

- Reading `IConfiguration` or `IOptions<>` inside the Domain.
- Using `DateTime.Now` (local time, untestable). Use `DateTimeOffset` passed in.
- Validating the limit in the controller or handler *instead of* the aggregate.
- Passing the limit once at construction and forgetting it can change.

## Related documents

[Aggregates and invariants](../01-strategic-design/aggregates-and-invariants.md) · [Domain events](../03-domain-layer/domain-events.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md) · [ADR index](README.md)
