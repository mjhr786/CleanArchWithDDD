# Result vs exceptions

> Question this answers: *when does the Domain return a failure, and when does it throw?*
> Code: [Error](../../src/Ordering.Domain/Results/Error.cs), [Result and Result&lt;T&gt;](../../src/Ordering.Domain/Results/Result.cs), the catalogue [OrderErrors](../../src/Ordering.Domain/Orders/OrderErrors.cs). Decision record: [ADR-0005](../08-decision-records/adr-0005-result-for-expected-failures-exceptions-for-bugs.md).

## Context

Business rules get broken *all the time* in a healthy system: a customer submits an empty cart, ships to nowhere, adds the same SKU twice. These are **expected** outcomes, part of the ubiquitous language ("EmptyOrder"). Separately, code sometimes does something that is simply *wrong*: passes `null`, asks a failed result for its value. Treating both with exceptions blurs two very different situations.

## Decision

| | **Expected business failure** | **Programming error / broken contract** |
|---|---|---|
| Meaning | The caller did something the business rules reject | The caller (a developer) broke an assumption |
| Frequency | Routine | Should never happen in production |
| Represented as | `Result` / `Result<T>` carrying an `Error` | An exception |
| Who handles it | The caller, by looking at the result; the API maps it to a 4xx | Nobody locally; it bubbles to the global handler (500) and is fixed in code |
| Examples (ours) | `EmptyOrder`, `CurrencyMismatch`, `OrderLimitExceeded`, `OrderNotEditable`, `DuplicateSku`, `ShippingAddressRequired`, `InvalidStateTransition`, `OrderAlreadyShipped`, `CancellationReasonRequired`, `InvalidQuantity`, `InvalidSku`, `NegativeAmount` | `ArgumentNullException` for a null `Sku`; `ArgumentException` for `default(OrderId)`; `OrderLimits.Of(0)` (a configuration bug); `Money.Add` across currencies; `Result.Value` read on a failure |

### Where each is used in the code

- **Aggregate behaviour** ([`Order`](../../src/Ordering.Domain/Orders/Order.cs)): every state-changing method returns `Result` (or `Result<OrderLineId>`). Violating an invariant returns `OrderErrors.X`; a null argument throws. In `AddLine` you can see both: the null/blank guards come first and throw, then the business checks return failures.
- **Value-object factories** (`Quantity.Create`, `Sku.Create`, `Money.Create`, `Currency.Create`, `ShippingAddress.Create`, `CancellationReason.Create`): they parse **outside input**, which can always be bad, so they return `Result<T>`.
- **Value-object operations** (`Money.Add`, `Money.Subtract`): throw on currency mismatch or negative results. Why not a `Result`? Because the **Order checks currency first** (INV-ORD-03) and returns `CurrencyMismatch`. If `Money.Add` is reached with two currencies, the Order has a bug, and an exception is the honest response. (See `combining_different_currencies_is_a_programming_error_and_throws` in [MoneyTests](../../tests/Ordering.Domain.UnitTests/ValueObjects/MoneyTests.cs).)
- **Configuration**: `OrderLimits.Of(0)` throws; an operator mis-configuring the limit is not a customer's mistake.
- **Result itself**: reading `.Value` of a failure or `.Error` of a success throws, so ignoring the result type does not silently produce garbage.

### Error design

`Error` is a record of a stable machine-readable **Code** (`"EmptyOrder"`, the same word the strategy doc uses in its "Violation" column) and a human **Description**. Tests assert on the *code* (`ShouldFailWith` in [ResultAssertions](../../tests/Ordering.Domain.UnitTests/Support/ResultAssertions.cs)), so wording can improve without breaking tests. Errors with data (`InvalidStateTransition(from, trigger)`) are factory methods; fixed ones are `static readonly` fields.

## Why

- **The signature tells the truth.** `Result Submit(...)` says "this can be refused". `void Submit(...)` that throws `InvalidOperationException` hides it, so callers forget to handle it.
- **Exceptions are for the exceptional**: they are slow-ish, unwind the stack, and hide control flow. A user mistyping a quantity is not exceptional.
- **Tests read like specifications**: `result.ShouldFailWith(OrderErrors.EmptyOrder)`.
- **Mapping to HTTP is trivial and explicit** later: code to status (validation to 400/422, state conflicts to 409).

## Alternatives considered

- **Exceptions for everything** (`throw new DomainException("empty order")`). Simple, common, but every caller needs try/catch to know which rules exist, and you pay exception cost on normal paths.
- **`bool TryX(out error)`**. Works, but awkward with async and composition.
- **A Result library (e.g. FluentResults, ErrorOr).** Out of scope: not on the allowed dependency list ([CLAUDE.md](../../CLAUDE.md)), and ours is ~60 lines you can read.
- **Validation framework (FluentValidation) in the domain.** Validators live outside the entity, so invariants are optional; see the [anemic doc](anemic-vs-rich-domain-model.md).

## Trade-offs

- Callers must handle results; ignoring a returned `Result` compiles. (A production codebase often adds an analyzer or `[MustUseReturnValue]`-style convention.)
- No automatic railway chaining (`Bind`, `Map`): the code uses plain `if (result.IsFailure) return ...`. More verbose, completely visible, which is the point for teaching.
- The line between "expected" and "bug" is a judgement. Rule of thumb: *would a correct, careful client ever hit this?* If yes, `Result`.
- The error list is part of the domain's public language; adding one is cheap, renaming one is a breaking change for API clients.

## Common mistakes

- Throwing for business rules ("order is empty") and catching with a blanket `catch (Exception)`.
- Returning `Result` for `null` arguments, which hides bugs and makes every call site noisy.
- Catching exceptions to turn them into results at the boundary ("exception as control flow").
- A `Result.Failure` with a vague string and no stable code, so nobody can switch on it.
- Mutating state and *then* returning a failure. Check everything first, then change state.
- Using `Result<T>.Value` without checking `IsSuccess`.

## Exercise for the reader

1. `ChangeLineQuantity` returns `OrderLineNotFound` for an unknown line id. Argue for or against making an unknown id an exception instead. What does it depend on (who supplies the id)?
2. Add a `TryParse`-style flow: write `Order.Cancel` callers that handle `OrderAlreadyShipped` differently from `CancellationReasonRequired` (what would the API respond for each?).
3. Find the exact line in [Order.cs](../../src/Ordering.Domain/Orders/Order.cs) where `Submit` returns a failure *after* checking the transition. Why must `Status = next.Value` come after the last check?

## Related documents

[ADR-0005](../08-decision-records/adr-0005-result-for-expected-failures-exceptions-for-bugs.md) · [Anemic vs rich domain model](anemic-vs-rich-domain-model.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)
