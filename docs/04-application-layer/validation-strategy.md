# Validation strategy: three levels

> Question this answers: *where does each kind of "this is wrong" check live, and why not just validate everything in one place?*
> Builds on [result-vs-exceptions.md](../03-domain-layer/result-vs-exceptions.md) (how failures are reported) and [use-cases-and-handlers.md](use-cases-and-handlers.md) (where the checks run).

## Context

"Validation" is really three different questions that happen to share a word:

1. *Can I even read this request?* (a missing id, a page number of -3)
2. *Does it make sense given what exists right now?* (the order or product it points at)
3. *Is it allowed by the business rules?* (cannot add a line to a submitted order)

Mixing them has two classic failure modes: **business rules scattered across the edge** (so any other entry point skips them), and **one giant validator** that needs a database to check a string length.

## Decision: three levels, three owners

| Level | Question | Owner | Needs I/O? | Failure shows up as |
|---|---|---|---|---|
| **1. Input** | Is the request well-formed? | [`IValidator<T>`](../../src/Ordering.Application/Validation/IValidator.cs), run by [`ValidationCommandDecorator`](../../src/Ordering.Application/Messaging/Decorators/ValidationDecorators.cs) | No: pure, synchronous | `ValidationFailed` (all problems listed) |
| **2. Application** | Does what it refers to exist, and can we get what we need? | The **handler** | Yes (repository, catalog) | `OrderNotFound`, `ProductNotFound` ([ApplicationErrors](../../src/Ordering.Application/Errors/ApplicationErrors.cs)) |
| **3. Domain** | Do the business invariants hold? | **Aggregates and value objects** | No (state is already loaded) | Named errors from [OrderErrors](../../src/Ordering.Domain/Orders/OrderErrors.cs) / [SharedErrors](../../src/Ordering.Domain/Shared/SharedErrors.cs) |

The pipeline order makes them run in that sequence: validation (level 1) runs before the handler is invoked; the handler does level 2 and then calls the aggregate (level 3).

### One request, three outcomes: `AddOrderLine`

| Request | Rejected by | Result |
|---|---|---|
| `OrderId` is `Guid.Empty` | Level 1: [`AddOrderLineCommandValidator`](../../src/Ordering.Application/Orders/Commands/AddOrderLine.cs) | `ValidationFailed`: "OrderId: must not be empty." The handler never runs. |
| Valid ids, but no such order | Level 2: handler | `OrderNotFound` |
| Valid ids, order exists, product unknown to the catalog | Level 2: handler | `ProductNotFound` |
| Order exists, `Quantity = 0` | **Level 3**: `Quantity.Create` | `InvalidQuantity` (INV-ORD-02) |
| Order already submitted | Level 3: `Order.AddLine` | `OrderNotEditable` (INV-ORD-05) |
| Same SKU twice | Level 3: `Order.AddLine` | `DuplicateSku` (INV-ORD-09) |

### The rule that keeps it honest: do not duplicate level 3 in level 1

The validator for `AddOrderLine` does **not** check `Quantity > 0`, and `CancelOrder`'s validator does not require a reason. Those are business rules with names in [aggregates-and-invariants.md](../01-strategic-design/aggregates-and-invariants.md) (INV-ORD-02, INV-ORD-07). If both layers checked them:

- the rule would exist in two places and drift (change the max reason length in the domain, forget the validator);
- the client would see two different error shapes for the same mistake depending on which check fired first;
- the domain could not be trusted alone, which tempts people to skip its tests.

So level 1 checks only **shape**: required ids, a payload-size guard on text (`LimitLength`), page and page-size ranges. A test states the boundary explicitly: [`Business_rule_violations_are_not_the_validators_job`](../../tests/Ordering.Application.UnitTests/Orders/ValidatorTests.cs). The same "quantity 0" request is then proven to be rejected by the domain in [`AddOrderLine_with_quantity_zero_is_rejected_by_the_domain_value_object_not_by_the_handler`](../../tests/Ordering.Application.UnitTests/Orders/CommandHandlerTests.cs).

Is "page size at most 100" a business rule? It protects the database from "give me everything", it needs no knowledge of orders, and it applies to the *request*, so it is level 1.

### Why the domain still validates "the same" things as the edge

Level 3 is not optional redundancy; it is the **only** level that is guaranteed to run. Another entry point (a message consumer, an import job, a test) can skip levels 1 and 2 entirely. The aggregate and its value objects are always on the path. The earlier levels exist to give faster, friendlier, more complete feedback for the common case.

### Error shape

- Level 1 collects **every** problem, not only the first ([`Validation_reports_the_failures_of_all_validators_together`](../../tests/Ordering.Application.UnitTests/Messaging/DecoratorTests.cs)), and returns one `Error` with code `ValidationFailed` and a description such as `OrderId: must not be empty.; ProductId: must not be empty.`
- Levels 2 and 3 return one named `Error` with a stable code. The Api phase maps codes to HTTP status (400 for `ValidationFailed`, 404 for `*NotFound`, 409/422 for domain rejections); that mapping is a presentation concern and is not decided here.

## Why

- **Each level has the right tools.** Level 1 is cheap and synchronous so it can run first and reject early; level 2 needs the database so it lives where ports are available; level 3 needs loaded state so it lives in the aggregate.
- **Failures are useful to the caller.** "Fix these three fields" (level 1) is a different conversation from "that order is already shipped" (level 3).
- **The domain stays the single source of truth for rules.**

## Alternatives considered

- **Validate everything in the domain (no level 1).** Possible, but then `Guid.Empty` ids reach domain constructors (which throw, by design, for programming errors) and malformed requests become 500s instead of 400s.
- **Data-annotation attributes on commands.** Convenient, but they need reflection-based machinery, push rules into attributes nobody unit-tests, and tempt people to put business rules in `[Range]`.
- **A validation library** (FluentValidation). Excellent, but not on our allowed list ([CLAUDE.md](../../CLAUDE.md)); the hand-written [`InputChecks`](../../src/Ordering.Application/Validation/InputChecks.cs) is about 50 lines and shows the mechanism.
- **Validate in the Api (model binding).** Gives the edge its own rules and leaves every non-HTTP entry point unprotected.

## Trade-offs

- The error is a single `Error` with a concatenated description, not a structured list per field. Good enough to teach and to test; a production Api would carry structured details to produce a ProblemDetails `errors` object per field.
- Level 2 checks (`OrderNotFound`) cost a database read even if the request would have failed a domain rule anyway.
- Keeping level 1 and level 3 from overlapping takes discipline; the tests above are the guardrail.

## Common mistakes

- **Putting a business rule in a validator** ("quantity must be > 0", "reason is required"). Move it to the aggregate or value object.
- **Doing database lookups in a validator** (uniqueness, existence). That is level 2 and belongs in the handler.
- **Throwing for expected invalid input.** Invalid input is a `Result`, not an exception ([ADR-0005](../08-decision-records/adr-0005-result-for-expected-failures-exceptions-for-bugs.md)).
- **Trusting the client's validation.** Everything is re-checked on the server; the browser's checks are a courtesy.
- **Returning only the first failure**, forcing clients into submit-fix-submit loops.
- **Logging the invalid payload.** It may contain personal data; log the error code and property names.

## Exercise for the reader

1. Add a rule "an order may hold at most 50 lines". Which level is it? (Think: who must enforce it regardless of the entry point?) Write the failing domain test first, name the error, and confirm that **no validator** needs to change.
2. Add `CustomerId` existence as a level-2 check in `CreateDraftOrderCommandHandler` using `ICustomerRepository`. What breaks in the existing handler tests, and what does that tell you about a customer-registration use case we have not built yet?
3. Make level 1 return structured failures: change `ApplicationErrors.ValidationFailed` so the Api could build one entry per property. What would you have to change in `Result`/`Error`, and in which layer is that a bigger decision?

## Related documents

[Result vs exceptions](../03-domain-layer/result-vs-exceptions.md) · [Use cases and handlers](use-cases-and-handlers.md) · [Aggregates and invariants](../01-strategic-design/aggregates-and-invariants.md) · [ADR-0005](../08-decision-records/adr-0005-result-for-expected-failures-exceptions-for-bugs.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)
