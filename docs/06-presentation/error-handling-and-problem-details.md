# Error handling and ProblemDetails

> Question this answers: *how does a `Result.Failure(...)` deep in the Domain become the right HTTP status and a body a client can act on?*
> Related: [ADR-0005](../08-decision-records/adr-0005-result-for-expected-failures-exceptions-for-bugs.md), [ADR-0012](../08-decision-records/adr-0012-error-mapping-and-problem-details.md), [result-vs-exceptions.md](../03-domain-layer/result-vs-exceptions.md), [validation-strategy.md](../04-application-layer/validation-strategy.md).

## Context

Failures come from four places: malformed input (Application validators), things that do not exist (handlers), business rules (the Domain) and bugs or outages (exceptions). Without a policy, each endpoint invents its own status codes and body shapes, and clients end up with `if (message.contains("not found"))`.

## Decision

1. **Expected failures are `Result`s, bugs are exceptions** ([ADR-0005](../08-decision-records/adr-0005-result-for-expected-failures-exceptions-for-bugs.md)). A rejected submit is not exceptional: it is one of the things the system is *for*, so it is a return value the caller must look at.
2. **One table** maps every error `Code` to a status and a title: [ErrorHttpMapping](../../src/Ordering.Api/Http/ErrorHttpMapping.cs). **One factory** builds every problem document: [ProblemFactory](../../src/Ordering.Api/Http/ProblemFactory.cs). Endpoints reach them only through [ResultHttpExtensions](../../src/Ordering.Api/Http/ResultHttpExtensions.cs).
3. **Every error body is RFC 9457 `application/problem+json`**, including the ones the framework writes (unknown route, unreadable JSON) and the 500 from the [global exception handler](../../src/Ordering.Api/Http/GlobalExceptionHandler.cs).
4. **Which status?** A deliberate rule, not taste:

| Status | Meaning | Question to ask |
|---|---|---|
| **400** | The request is malformed (shape) | Can I tell it is wrong without looking at any data? |
| **404** | The thing addressed by the URL does not exist | Is the missing thing in the *path*? |
| **409** | Well-formed, but it conflicts with the **current state** | Would the same request succeed in another state (or a moment later)? |
| **422** | Well-formed, but the **data breaks a business rule** | Would it fail no matter when it was sent? |
| **500** | A bug or an outage | Did we promise this could not happen? |

## The mapping table

The test [ErrorMappingTests](../../tests/Ordering.Api.IntegrationTests/ErrorMappingTests.cs) reads **this table** and fails if a mapped code is missing here, has a different status than the code, or if an error exists in the Domain or Application that has no mapping. The table cannot drift.

| Error code | Status | Category | Where it comes from | Typical trigger |
|---|---|---|---|---|
| `ValidationFailed` | 400 | Shape | [Application validators](../../src/Ordering.Application/Validation/InputChecks.cs) | empty id, `page=0`, text too long. Carries an `errors` object. |
| `InvalidIdempotencyKey` | 400 | Shape | [ApiErrors](../../src/Ordering.Api/Http/ApiErrors.cs) | `Idempotency-Key` empty or over 200 characters |
| `OrderNotFound` | 404 | Not found | [ApplicationErrors](../../src/Ordering.Application/Errors/ApplicationErrors.cs) | `GET /orders/{unknown id}` |
| `OrderLineNotFound` | 404 | Not found | [OrderErrors](../../src/Ordering.Domain/Orders/OrderErrors.cs) | changing a line id the order does not have |
| `ConcurrencyConflict` | 409 | State conflict | [ApplicationErrors](../../src/Ordering.Application/Errors/ApplicationErrors.cs) | somebody else saved the order first; reload and retry |
| `DuplicateMessage` | 409 | State conflict | [ApplicationErrors](../../src/Ordering.Application/Errors/ApplicationErrors.cs) | the inbox already holds this message id; only message consumers meet it, never an HTTP request (mapped so a future HTTP path cannot leak a 500) |
| `InvalidStateTransition` | 409 | State conflict | [OrderErrors](../../src/Ordering.Domain/Orders/OrderErrors.cs) (INV-ORD-06, 13) | ship before confirm, submit twice |
| `OrderNotEditable` | 409 | State conflict | [OrderErrors](../../src/Ordering.Domain/Orders/OrderErrors.cs) (INV-ORD-05) | add a line to a submitted order |
| `OrderAlreadyShipped` | 409 | State conflict | [OrderErrors](../../src/Ordering.Domain/Orders/OrderErrors.cs) (INV-ORD-07) | cancel a shipped order |
| `DuplicateSku` | 409 | State conflict | [OrderErrors](../../src/Ordering.Domain/Orders/OrderErrors.cs) (INV-ORD-09) | the order already has a line for that product |
| `IdempotencyRequestInProgress` | 409 | State conflict | [ApiErrors](../../src/Ordering.Api/Http/ApiErrors.cs) | same key while the first request still runs (sends `Retry-After`) |
| `EmptyOrder` | 422 | Business rule | [OrderErrors](../../src/Ordering.Domain/Orders/OrderErrors.cs) (INV-ORD-01) | submit with no lines |
| `InvalidQuantity` | 422 | Business rule | [SharedErrors](../../src/Ordering.Domain/Shared/SharedErrors.cs) (INV-ORD-02) | quantity 0 or negative |
| `CurrencyMismatch` | 422 | Business rule | [OrderErrors](../../src/Ordering.Domain/Orders/OrderErrors.cs) (INV-ORD-03) | USD line, then an EUR line |
| `OrderLimitExceeded` | 422 | Business rule | [OrderErrors](../../src/Ordering.Domain/Orders/OrderErrors.cs) (INV-ORD-04) | total above the configured limit |
| `ShippingAddressRequired` | 422 | Business rule | [OrderErrors](../../src/Ordering.Domain/Orders/OrderErrors.cs) (INV-ORD-10) | submit without an address |
| `CancellationReasonRequired` | 422 | Business rule | [OrderErrors](../../src/Ordering.Domain/Orders/OrderErrors.cs) (INV-ORD-07) | cancel with a blank reason |
| `CancellationReasonTooLong` | 422 | Business rule | [OrderErrors](../../src/Ordering.Domain/Orders/OrderErrors.cs) | reason over 200 characters |
| `InvalidShippingAddress` | 422 | Business rule | [OrderErrors](../../src/Ordering.Domain/Orders/OrderErrors.cs) | blank city, country not two letters |
| `InvalidSku` | 422 | Business rule | [SharedErrors](../../src/Ordering.Domain/Shared/SharedErrors.cs) | malformed SKU (normally a catalog problem) |
| `InvalidCurrency` | 422 | Business rule | [SharedErrors](../../src/Ordering.Domain/Shared/SharedErrors.cs) | not a three-letter code |
| `NegativeAmount` | 422 | Business rule | [SharedErrors](../../src/Ordering.Domain/Shared/SharedErrors.cs) | negative money |
| `DisplayNameRequired` | 422 | Business rule | [CustomerErrors](../../src/Ordering.Domain/Customers/CustomerErrors.cs) | blank customer name |
| `ProductNotFound` | 422 | Business rule | [ApplicationErrors](../../src/Ordering.Application/Errors/ApplicationErrors.cs) | the catalog does not know the product id in the **body** |
| `IdempotencyKeyReuse` | 422 | Business rule | [ApiErrors](../../src/Ordering.Api/Http/ApiErrors.cs) | same key, different request |

Two decisions in that table are worth defending:

- **`ProductNotFound` is 422, not 404.** The URL (`/orders/{id}/lines`) is fine; the unknown id is in the body. A 404 would tell the client the *order* is missing, which is false and sends them looking in the wrong place.
- **`DuplicateSku` is 409, `InvalidQuantity` is 422.** Adding the same product twice works if you change the existing line first (it depends on the order's *current contents*); a quantity of zero is wrong whenever you send it.

### Codes that are not in the table

| Code | Status | Why it is separate |
|---|---|---|
| `Unexpected` | 500 | Any unhandled exception. Message and stack are hidden outside Development. |
| `UnmappedError` | 500 | A domain error code with no row above. It is a **programming error**, so it is a loud 500 (and a logged error), never a silent 400. The test above keeps it from happening. |
| `BadRequest`, `NotFound`, `MethodNotAllowed`, `UnsupportedMediaType`, `Http{status}` | as sent | Problems the **framework** writes (unreadable JSON, unknown route). [`DecorateFrameworkProblem`](../../src/Ordering.Api/Http/ProblemFactory.cs) gives them our shape. |

Our codes are the existing error codes (`EmptyOrder`, not `Order.Lines.Empty`): renaming a code is a contract change, and the codes were already stable and tested.

## The shape of every problem

| Field | Value |
|---|---|
| `type` | `urn:ordering:error:{code}`: stable, machine-readable, not a URL that has to resolve |
| `title` | short and per category ("Business rule violated") |
| `status` | the HTTP status, repeated in the body |
| `detail` | the error's human description. Safe to show: Domain descriptions never contain secrets |
| `instance` | the request path |
| `code` | the domain error code, for `switch` statements in clients |
| `traceId` | the W3C trace id (`Activity.Current`), for distributed tracing |
| `correlationId` | the `X-Correlation-ID` of this request (also a response header); see [observability.md](observability.md) |
| `errors` | **400 only**: `{ "field": ["message", ...] }` |

### Example responses

**400 validation** (`POST /api/v1/orders` with an empty customer id): every problem at once, keyed by input name:

```json
{
  "type": "urn:ordering:error:ValidationFailed",
  "title": "Validation failed",
  "status": 400,
  "detail": "CustomerId: must not be empty.",
  "instance": "/api/v1/orders",
  "errors": { "customerId": ["must not be empty."] },
  "code": "ValidationFailed",
  "traceId": "00-6ac1e...-01",
  "correlationId": "demo-123"
}
```

**404 not found** (`GET /api/v1/orders/{unknown}`):

```json
{
  "type": "urn:ordering:error:OrderNotFound",
  "title": "Resource not found",
  "status": 404,
  "detail": "There is no order with this id.",
  "instance": "/api/v1/orders/55af1caf-6f53-4e5a-8c9f-3036fec67e57",
  "code": "OrderNotFound",
  "traceId": "00-c09b0e...-00",
  "correlationId": "demo-123"
}
```

**409 state conflict** (shipping a shipped order; this is real output from the running API):

```json
{
  "type": "urn:ordering:error:InvalidStateTransition",
  "title": "Conflict with the current state",
  "status": 409,
  "detail": "An order that is Shipped cannot be Ship (action not allowed in this status).",
  "instance": "/api/v1/orders/c864f107-68cd-4283-883f-7761d7ae0dc5/ship",
  "code": "InvalidStateTransition",
  "traceId": "00-2c93f2...-00",
  "correlationId": "6fff5e7d13c546df86faa9c619afa8c2"
}
```

**409 concurrency**: same shape, `"code": "ConcurrencyConflict"`, `"title": "Concurrent modification"`. The client's reaction is "reload and try again".

**422 business rule** (submitting an order with no lines): same shape, `"code": "EmptyOrder"`, `"title": "Business rule violated"`. Retrying unchanged will never help; the user must change the data.

**500 unexpected** (outside Development):

```json
{
  "type": "urn:ordering:error:Unexpected",
  "title": "Unexpected error",
  "status": 500,
  "detail": "An unexpected error occurred.",
  "instance": "/api/v1/orders/.../submit",
  "code": "Unexpected",
  "traceId": "00-...-00",
  "correlationId": "8d1f..."
}
```

The exception, its message and its stack are in the **server log** under the same `correlationId`, never in the response. In the Development environment `detail` carries `exception.ToString()` for convenience.

## Validation carries structure

The Domain's `Error` is `(Code, Description)`. For the `errors` dictionary to exist, the Application's validators need to hand over *which field had which problem*, not just one sentence. We added an optional third value to `Error` ([Error.cs](../../src/Ordering.Domain/Results/Error.cs)): `Fields`. The Domain never fills it; [ApplicationErrors.ValidationFailed](../../src/Ordering.Application/Errors/ApplicationErrors.cs) does, and [ProblemFactory](../../src/Ordering.Api/Http/ProblemFactory.cs) turns it into `errors` (property names become camelCase to match the JSON). Two errors with the same code and description still compare equal: `Fields` describes *this occurrence*. This is a small, honest compromise recorded in [ADR-0012](../08-decision-records/adr-0012-error-mapping-and-problem-details.md).

## Why `Result` for expected failures and exceptions for bugs

| | `Result.Failure(...)` | exception |
|---|---|---|
| Is it in the method signature? | yes: the compiler makes the caller handle it | no: nothing forces anyone to catch it |
| Cost | a normal return | stack capture, unwinding |
| Meaning | "the system worked, and the answer is no" | "something we did not expect broke" |
| HTTP | 400/404/409/422, mapped by the table | 500, mapped by the exception handler |

If a business rejection were an exception, "submit twice" would produce the same log noise and alerting as "the database is down", and an endpoint could forget to catch it and answer 500 for something a client caused. The two paths stay apart: a `Result` reaches the table; an exception reaches [GlobalExceptionHandler](../../src/Ordering.Api/Http/GlobalExceptionHandler.cs) exactly once, logged with its correlation id.

## Alternatives considered

| Alternative | Why not |
|---|---|
| Exceptions for business failures + exception filters | Hides failures from signatures; double-handled; slow-ish; blurs "bug" and "no". |
| Everything non-2xx is `400` | Clients cannot tell "fix your input" from "someone else changed it" from "that is not allowed". |
| Status per endpoint, chosen in the endpoint | The same error would get different statuses in different places. |
| `Results.ValidationProblem` / data annotations | Fine for shape, but only for shape; we need one path for all failures. |
| Resolvable `type` URLs (`https://.../errors/EmptyOrder`) | Needs hosted docs that stay in sync; a `urn:` is stable without hosting anything. |

## Trade-offs

- **The table is hand-maintained.** The test makes forgetting impossible, but adding an error is now three edits (error, table row, this document).
- Mapping by **code string** keeps the Api free of Domain error types; renaming a code is a breaking change for clients and for this table (the test catches the second).
- `detail` is the Domain's English sentence. A real product would localize on `code` and keep `detail` for developers.

## What would change in production

- Localized `title`/`detail` keyed by `code`, and a published error catalogue behind the `type` URN.
- A validation error carrying machine-readable codes per field, not only messages.
- Rate limiting (429) and authentication errors (401/403) as part of the same shape.
- Alerting on the ratio of 500s, with the `correlationId` in the alert.

## Common mistakes

- Adding a new `Error` in the Domain and forgetting the table. The `UnmappedError` 500 (and the failing test) is the reminder; do not "fix" it by defaulting to 400.
- Returning 404 for "the business rule says no" (for example hiding that an order exists). Decide that deliberately for security reasons, not by accident.
- Using 409 and 422 interchangeably. The question is: *would the same request succeed later?* If yes, 409.
- Putting stack traces in `detail` "temporarily". They leak internals and are scraped. The Development-only switch exists for that.
- Logging the problem body and the exception separately without the correlation id, so the two cannot be matched.

## Exercise for the reader

1. Add a new Domain rule "an order cannot contain more than 20 lines" with its own `Error`. Run the tests *before* touching `ErrorHttpMapping`. Which test fails first, and what does it say?
2. Decide 409 or 422 for it, using the "would the same request succeed later?" question. Add the row to the mapping **and to the table above**. Which test now guards the status you wrote in the document?
3. Temporarily make `GlobalExceptionHandler` write `exception.Message` into `detail` in all environments, and run [ProblemDetailsTests](../../tests/Ordering.Api.IntegrationTests/ProblemDetailsTests.cs). Which test catches the leak?

## Related documents

[ADR-0005](../08-decision-records/adr-0005-result-for-expected-failures-exceptions-for-bugs.md) · [ADR-0012](../08-decision-records/adr-0012-error-mapping-and-problem-details.md) · [Result vs exceptions](../03-domain-layer/result-vs-exceptions.md) · [Validation strategy: three levels](../04-application-layer/validation-strategy.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)
