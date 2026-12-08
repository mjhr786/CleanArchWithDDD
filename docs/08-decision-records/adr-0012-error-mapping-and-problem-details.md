# ADR-0012: One error table, RFC 9457 problem details and structured validation errors

**Status:** Accepted

Related: [error-handling-and-problem-details.md](../06-presentation/error-handling-and-problem-details.md), [ADR-0005](adr-0005-result-for-expected-failures-exceptions-for-bugs.md), [ErrorHttpMapping.cs](../../src/Ordering.Api/Http/ErrorHttpMapping.cs), [ProblemFactory.cs](../../src/Ordering.Api/Http/ProblemFactory.cs), [Error.cs](../../src/Ordering.Domain/Results/Error.cs), [ErrorMappingTests.cs](../../tests/Ordering.Api.IntegrationTests/ErrorMappingTests.cs).

## Context

Every layer already reports expected failures as `Result.Failure(Error)` ([ADR-0005](adr-0005-result-for-expected-failures-exceptions-for-bugs.md)). The Api now has to turn them into HTTP. Three questions had to be answered once, for every endpoint: which status, which body, and how a 400 can list *which field* was wrong when the Domain's `Error` is only a code and a sentence.

## Decision

1. **A single table** ([ErrorHttpMapping](../../src/Ordering.Api/Http/ErrorHttpMapping.cs)) maps each error `Code` to a status and a title. **A single factory** ([ProblemFactory](../../src/Ordering.Api/Http/ProblemFactory.cs)) builds the response. Endpoints reach both only through `ToHttpResult`; no endpoint picks a status for a failure.
2. **Status rule:** 400 malformed shape; 404 the thing in the URL is missing; 409 conflicts with the current state (including concurrency); 422 the data breaks a business rule (including an unknown product id in the body). The full table, with an example per category, is in [error-handling-and-problem-details.md](../06-presentation/error-handling-and-problem-details.md).
3. **Format:** RFC 9457 `application/problem+json` for every error, including framework-generated ones, with `type` = `urn:ordering:error:{code}` and extensions `code`, `traceId`, `correlationId` (and `errors` for 400).
4. **Unmapped code = 500 `UnmappedError`**, logged as an error. A test keeps the table, the errors and the document in step.
5. **`Error` gets an optional `Fields` dictionary** (`IReadOnlyDictionary<string, string[]>?`, default `null`). Only Application validation fills it. Equality ignores it.
6. **Exceptions** are handled once, by `IExceptionHandler` ([GlobalExceptionHandler](../../src/Ordering.Api/Http/GlobalExceptionHandler.cs)): 500, generic detail outside Development, full exception in the log.

## Why

- One table means the same error has the same status everywhere, and a client can learn the contract from one page.
- Mapping by *code string* keeps the Api independent of the Domain's error types. The cost (a rename is a breaking change) is real and is the point: codes are part of the public contract, so they should be hard to change by accident.
- A structured `Fields` is the smallest change that makes the `errors` dictionary possible without making the Domain know about HTTP or validation libraries. It is plain data, and the Domain never reads it.
- Failing loudly on an unmapped code (500) is safer than defaulting to 400: a missing row is *our* bug and should be noticed, not blamed on the client.

## Alternatives considered

| Alternative | Why not |
|---|---|
| A subclass `ValidationError : Error` | `Error` is a sealed record by design (value equality, no inheritance surprises); unsealing it affects every layer. |
| Encode fields in the description and parse them in the Api | Fragile string protocol, impossible to test meaningfully. |
| A separate `ValidationResult` type returned by the dispatcher | A second failure channel in every handler signature; the pipeline would need two paths. |
| `Results.ValidationProblem` + data annotations on contracts | Covers shape only and puts two sources of truth next to each other. |
| Map by Domain error *type* (switch on `OrderErrors.EmptyOrder`) | Couples the Api's mapper to Domain types; the architecture rule for endpoints would need exceptions. |
| Default unknown codes to 400 or 422 | Silently classifies our bug as a client error. |

## Trade-offs

- Three edits to add an error (error, table row, document row), enforced by a test, instead of one.
- `Error` in the Domain now carries a field that only one layer uses. Documented here and in `Error.cs`; equality ignores it so that comparing errors by identity still works.
- `detail` is English text from the Domain. Localization is a later concern.

## What would change in production

- Translate `title`/`detail` by `code`; publish an error catalogue.
- Per-field machine codes in `errors`, not only messages.
- Add 401/403/429 to the same format when authentication and rate limiting arrive.

## Common mistakes

- Choosing 409 vs 422 by gut feeling. Ask: *would the same request succeed later?*
- Returning a hand-written `Results.NotFound()` from one endpoint "because it is simple". It skips the correlation id and the code.
- Treating `UnmappedError` as a nuisance and adding a catch-all row.
- Adding data to `Error.Fields` from the Domain. It is for input validation in the Application.

## Exercise for the reader

Add a 429 "too many requests" failure for a hypothetical rate limiter. In which layer is the *decision* made, in which file does its status live, and which existing test tells you the document is out of date until you update it?

## Related documents

[Error handling and ProblemDetails](../06-presentation/error-handling-and-problem-details.md) · [ADR-0005](adr-0005-result-for-expected-failures-exceptions-for-bugs.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md) · [ADR index](README.md)
