# Thin endpoints, fat domain

> Question this answers: *what is an HTTP endpoint allowed to do, and where does everything else go?*
> Related: [request-lifecycle.md](request-lifecycle.md) (one request through every layer), [error-handling-and-problem-details.md](error-handling-and-problem-details.md), [use-cases-and-handlers.md](../04-application-layer/use-cases-and-handlers.md), [anemic-vs-rich-domain-model.md](../03-domain-layer/anemic-vs-rich-domain-model.md).

## Context

An endpoint is the easiest place to put code: the request is right there, the database is one `using` away, and the first version works in an afternoon. That is how business rules end up in controllers. Rules that live in an HTTP handler cannot be reused by a background job, cannot be tested without starting a web host, and get copied into the *next* endpoint that needs them.

## The anti-example: a fat endpoint

This is **not** in the repository. It is what we are deliberately avoiding (illustrative code):

```csharp
// DO NOT WRITE THIS. Every comment marks a rule that is now in the wrong place.
app.MapPost("/orders/{id}/submit", async (Guid id, OrderingDbContext db, HttpContext http) =>
{
    var order = await db.Orders.Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == id);   // EF in the endpoint
    if (order is null) return Results.NotFound();

    if (order.Status != "Draft")                                    // business rule #1 (state machine) copied here
        return Results.BadRequest("Order is not a draft");
    if (!order.Lines.Any())                                         // business rule #2 (INV-ORD-01)
        return Results.BadRequest("Order is empty");
    if (order.Lines.Sum(l => l.UnitPrice * l.Quantity) > 10000m)    // business rule #3 (INV-ORD-04) + a magic number
        return Results.BadRequest("Too expensive");

    order.Status = "Submitted";                                     // public setter: anybody can do this anywhere
    await db.SaveChangesAsync();
    await broker.PublishAsync(new OrderSubmitted(order.Id));        // dual write: see outbox-pattern.md
    return Results.Ok(order);                                       // the database entity IS the response contract
});
```

Count the problems: three business rules, a status string compared by hand, an entity returned as JSON (so a column rename is a breaking API change), a save followed by a publish that can half-fail, and nothing a unit test can reach without HTTP.

## Decision: the endpoint translates, nothing else

Here is the real endpoint, [SubmitOrder.cs](../../src/Ordering.Api/Endpoints/Orders/SubmitOrder.cs):

```csharp
private static async Task<IResult> Handle(
    Guid orderId, ICommandDispatcher commands, IQueryDispatcher queries, HttpContext http, CancellationToken cancellationToken)
{
    var submitted = await commands.SendAsync(new SubmitOrderCommand(orderId), cancellationToken);
    return await submitted.RespondWithOrderAsync(orderId, queries, http, cancellationToken);
}
```

Two lines of body. Everything the fat version did still happens, in the right place:

| The fat endpoint did... | Here it happens in... |
|---|---|
| load the order | [SubmitOrderCommandHandler](../../src/Ordering.Application/Orders/Commands/SubmitOrder.cs) via the repository port |
| state check, empty check, limit check | [`Order.Submit`](../../src/Ordering.Domain/Orders/Order.cs) (rules of **one aggregate live in the aggregate**) |
| `SaveChangesAsync` | the [unit-of-work decorator](../../src/Ordering.Application/Messaging/Decorators/UnitOfWorkCommandDecorator.cs) |
| publish to the broker | the [outbox](../05-infrastructure/outbox-pattern.md), in the same transaction |
| choose status codes | [ErrorHttpMapping](../../src/Ordering.Api/Http/ErrorHttpMapping.cs), one table for every endpoint |
| shape the JSON | [Contracts](../../src/Ordering.Api/Contracts/OrderResponses.cs) + hand-written [OrderMappings](../../src/Ordering.Api/Contracts/OrderMappings.cs) |

### The convention: one class per feature

Every feature implements [IEndpoint](../../src/Ordering.Api/Endpoints/IEndpoint.cs) and is found automatically by [EndpointRegistration](../../src/Ordering.Api/Endpoints/EndpointRegistration.cs):

| Feature | Route | File |
|---|---|---|
| CreateOrder | `POST /api/v1/orders` | [CreateOrder.cs](../../src/Ordering.Api/Endpoints/Orders/CreateOrder.cs) |
| AddOrderLine | `POST /api/v1/orders/{orderId}/lines` | [AddOrderLine.cs](../../src/Ordering.Api/Endpoints/Orders/AddOrderLine.cs) |
| ChangeOrderLineQuantity | `PUT /api/v1/orders/{orderId}/lines/{lineId}/quantity` | [ChangeOrderLineQuantity.cs](../../src/Ordering.Api/Endpoints/Orders/ChangeOrderLineQuantity.cs) |
| RemoveOrderLine | `DELETE /api/v1/orders/{orderId}/lines/{lineId}` | [RemoveOrderLine.cs](../../src/Ordering.Api/Endpoints/Orders/RemoveOrderLine.cs) |
| SetShippingAddress | `PUT /api/v1/orders/{orderId}/shipping-address` | [SetShippingAddress.cs](../../src/Ordering.Api/Endpoints/Orders/SetShippingAddress.cs) |
| SubmitOrder | `POST /api/v1/orders/{orderId}/submit` | [SubmitOrder.cs](../../src/Ordering.Api/Endpoints/Orders/SubmitOrder.cs) |
| ConfirmOrder / ShipOrder / CancelOrder | `POST .../confirm`, `.../ship`, `.../cancel` | [ConfirmOrder.cs](../../src/Ordering.Api/Endpoints/Orders/ConfirmOrder.cs), [ShipOrder.cs](../../src/Ordering.Api/Endpoints/Orders/ShipOrder.cs), [CancelOrder.cs](../../src/Ordering.Api/Endpoints/Orders/CancelOrder.cs) |
| GetOrder / ListOrders | `GET .../{orderId}`, `GET ...?customerId=` | [GetOrder.cs](../../src/Ordering.Api/Endpoints/Orders/GetOrder.cs), [ListOrders.cs](../../src/Ordering.Api/Endpoints/Orders/ListOrders.cs) |

The handler is a **named `static` method**, not a lambda. That is not style: it gives the architecture test something to inspect (a lambda's signature is invisible to reflection) and it keeps the registration (`Map`: route, name, OpenAPI metadata, filters) apart from the behaviour (`Handle`).

### Rule of thumb: what may an endpoint do?

An endpoint may do exactly these five things, in this order:

1. **Bind**: take route values, query string, headers and body (the framework does it).
2. **Build** a command or query from them, field by field.
3. **Call** the dispatcher (`ICommandDispatcher` / `IQueryDispatcher`), once (or once for the command and once for the read-back).
4. **Map** the `Result` to HTTP, through `ToHttpResult` / `RespondWithOrderAsync`: success to a status and a [response contract](../../src/Ordering.Api/Contracts/OrderResponses.cs), failure to a problem document. The failure path is *never* written in an endpoint.
5. **Document** itself (`WithSummary`, `Produces...`) for the OpenAPI file.

If you want to write an `if` about an order, a price or a status, stop: it belongs in the aggregate (a rule of one order), a domain service (a rule across aggregates) or the handler (orchestration). If you want to write a `try/catch`, stop: expected failures are `Result`s and bugs are handled once, by the [global exception handler](../../src/Ordering.Api/Http/GlobalExceptionHandler.cs).

### The contracts are not the DTOs

Requests and responses ([OrderRequests.cs](../../src/Ordering.Api/Contracts/OrderRequests.cs), [OrderResponses.cs](../../src/Ordering.Api/Contracts/OrderResponses.cs)) look similar to the Application DTOs and commands on purpose, and are still separate types. The HTTP contract is a promise to clients you cannot see; the Application DTOs are an internal agreement between two layers. Renaming `Lines` inside the application must not silently rename it on the wire. The price is one hand-written mapping per type, in a file you can read top to bottom.

## Enforced by architecture tests

[ApiLayerTests](../../tests/Ordering.Architecture.Tests/ApiLayerTests.cs) fail the build when:

| Rule | Why |
|---|---|
| Endpoint and contract **signatures** use no `Ordering.Domain` type ([ApiRules](../../tests/Ordering.Architecture.Tests/Rules/ApiRules.cs)) | A Domain type in a signature means the model leaked into the public surface |
| Endpoints do not reference EF Core, `Ordering.Infrastructure`, Domain aggregates/repositories or `Application.Abstractions` ([ForbiddenDependencies.ForEndpoints](../../tests/Ordering.Architecture.Tests/Support/ForbiddenDependencies.cs)) | An endpoint that can reach the database eventually will |
| Contracts do not depend on the Domain | The wire format must not be a view of the model |
| Every feature is an `internal sealed` `IEndpoint` | Keeps the convention uniform |

Each rule has a deliberately wrong fixture in [BadEndpointTypes.cs](../../tests/Ordering.Architecture.Tests/Fixtures/BadEndpointTypes.cs) and a test in [RuleSelfTests](../../tests/Ordering.Architecture.Tests/RuleSelfTests.cs) proving the rule can fail. The runtime counterpart, [ContractExposureTests](../../tests/Ordering.Api.IntegrationTests/ContractExposureTests.cs), checks that no response body or OpenAPI schema is a Domain type.

One honest limit: `Domain.Results` is allowed in endpoint *bodies*, because the dispatcher returns a `Result<T>`. Signatures stay clean because the bridge (`ToHttpResult`) lives in [ResultHttpExtensions](../../src/Ordering.Api/Http/ResultHttpExtensions.cs), outside the endpoint namespace.

## Alternatives considered

| Alternative | Why not |
|---|---|
| MVC controllers | Fine technology, but a class with many actions invites shared fields and a growing constructor. One class per feature keeps each file about one use case. |
| Lambdas inline in `Program.cs` | Invisible to reflection-based rules, and `Program.cs` becomes the whole API. |
| Return Application DTOs directly | Saves one mapping, couples the wire format to the internal read model. |
| `MediatR` behind the endpoint | Not allowed here ([ADR-0007](../08-decision-records/adr-0007-explicit-dispatcher-and-decorator-pipeline.md)); our dispatcher is 60 lines you can step through. |

## Trade-offs

- Every feature costs **three small things**: an endpoint class, request/response contracts and a mapping line. That is the price of a stable public contract.
- Success responses for state changes (`submit`, `confirm`, ...) read the order back with a second call (the read side), so the client gets the real new state without a second round trip. The cost is one extra, cheap query.
- Named static handlers mean a little more ceremony than `app.MapGet("/", () => ...)`.

## Common mistakes

- Returning `Results.BadRequest("some string")` from an endpoint. Every failure goes through `ProblemFactory`, or clients have to parse two error formats.
- Putting `[FromServices] IOrderRepository` (or a `DbContext`) in a handler "just for this one query". The architecture test fails, and rightly: use a query.
- Validating business rules in the request contract (data annotations for "quantity > 0"). The rule would exist in two places and drift. Shape checks live in Application validators; business rules in the Domain.
- Making the response contract a `record` that *wraps* a domain type to save typing. It leaks the type and the OpenAPI schema.
- Catching exceptions in an endpoint to turn them into 400s. That hides bugs behind a client error.

## Exercise for the reader

Add a `GET /api/v1/orders/{orderId}/lines` endpoint that returns only the lines.
1. Which layer needs a new query, and which existing DTO can it reuse?
2. Write the endpoint class and its response contract. Try to import `Ordering.Domain.Orders` in it, and run the architecture tests: which test fails, and with what message?
3. Add the route to [ordering.http](../../src/Ordering.Api/requests/ordering.http) and call it with an unknown order id. Which status do you get, and where is that decided?

## Related documents

[The life of one request: POST /api/v1/orders/{id}/submit](request-lifecycle.md) · [Error handling and ProblemDetails](error-handling-and-problem-details.md) · [Use cases and handlers](../04-application-layer/use-cases-and-handlers.md) · [Anemic vs rich domain model](../03-domain-layer/anemic-vs-rich-domain-model.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)
