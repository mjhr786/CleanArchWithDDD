# The anti-corruption layer (Catalog adapter)

> Question this answers: *Ordering needs a product's price from the Catalog context. How do we use their data without adopting their vocabulary, their mistakes and their changes?*
> Context-map background: [bounded-contexts-and-context-map.md](../01-strategic-design/bounded-contexts-and-context-map.md). The port: [`ICatalogPriceProvider`](../../src/Ordering.Application/Abstractions/ICatalogPriceProvider.cs).

## Context

Prices belong to the Catalog context. A client must never send a price (it could lie), so when a line is added the handler asks the port for the product and stores a **price snapshot** on the line (INV-ORD-08). The Catalog team publishes an HTTP API with its own conventions. If those conventions travel into Ordering, three things happen: our domain starts speaking their language ("ProductCode", cents as `long`), their data quality problems become our invariant violations, and every change on their side forces changes across our code.

An **anti-corruption layer** (ACL) is a translating border: a small amount of code, in one place, that converts the other model to ours and refuses what cannot be converted.

## Decision

All Catalog knowledge lives in [`Infrastructure/AntiCorruption`](../../src/Ordering.Infrastructure/AntiCorruption/). Nothing outside that folder mentions a Catalog type.

```mermaid
flowchart LR
    A["Handler (Application)<br/>asks ICatalogPriceProvider"] --> B["CatalogPriceProvider<br/>(adapter)"]
    B --> C["ICatalogHttpClient<br/>(their API shape)"]
    C --> D[("Catalog service<br/>in-memory fake here")]
    B --> E["CatalogTranslator<br/>THE ACL"]
    E --> F["CatalogProduct<br/>Sku, Money, Currency<br/>(our language)"]
    F --> A
```

### The two models side by side

| Catalog's model ([`CatalogProductResponse`](../../src/Ordering.Infrastructure/AntiCorruption/CatalogProductResponse.cs)) | Ordering's model ([`CatalogProduct`](../../src/Ordering.Application/Abstractions/ICatalogPriceProvider.cs)) | Translation and protection |
|---|---|---|
| `string CatalogId` | `ProductId` (strongly typed Guid) | must parse as a non-empty Guid |
| `string ProductCode` ("tshirt-blue-m") | `Sku` value object | goes through `Sku.Create`: trimmed, upper-cased, format enforced |
| `string DisplayTitle` | `string Name` | trimmed; empty is rejected |
| `long UnitPriceCents` (1999) | `Money` (19.99, currency) | `cents / 100m` through `Money.Create`: negative rejected, rounding in one place |
| `string CurrencyIsoCode` ("USD") | `Currency` value object | `Currency.Create`: must be three letters |
| `bool IsActive` | *(no equivalent)* | inactive means **not available**: the port returns `null`, same as "unknown product" |

### The translation class

[`CatalogTranslator`](../../src/Ordering.Infrastructure/AntiCorruption/CatalogTranslator.cs) is the whole ACL. The essential part:

```csharp
public CatalogProduct? ToCatalogProduct(CatalogProductResponse external)
{
    if (!external.IsActive) return null;                        // their "inactive" = our "not available"
    if (!Guid.TryParse(external.CatalogId, out var guid) ...) return Reject(...);   // PROTECTION 1: id
    var sku = Sku.Create(external.ProductCode);                  // PROTECTION 2: OUR Sku rules judge THEIR code
    var currency = Currency.Create(external.CurrencyIsoCode);    // PROTECTION 3: their ISO text -> our Currency
    var price = Money.Create(external.UnitPriceCents / 100m, currency.Value);   // their cents -> our Money
    ...
    return new CatalogProduct(new ProductId(guid), sku.Value, title, price.Value);
}
```

The key idea is **validation by our own value objects**. We do not trust a field because it arrived over a "trusted" internal API; `Sku.Create` and `Money.Create` apply *our* rules to *their* data. Anything unexpressible is logged and treated as unavailable, so a sloppy Catalog (a code with an underscore, a negative price) is stopped at the border and **never reaches an order**.

[`CatalogPriceProvider`](../../src/Ordering.Infrastructure/AntiCorruption/CatalogPriceProvider.cs) is the adapter that calls [`ICatalogHttpClient`](../../src/Ordering.Infrastructure/AntiCorruption/ICatalogHttpClient.cs) and translates. The client is an interface "shaped like" an HTTP client so no network is needed: [`InMemoryCatalogHttpClient`](../../src/Ordering.Infrastructure/AntiCorruption/InMemoryCatalogHttpClient.cs) answers in the Catalog's vocabulary (including one retired product), so the translator has real work to do.

Tests: [AntiCorruptionTests](../../tests/Ordering.Infrastructure.IntegrationTests/AntiCorruptionTests.cs): the happy translation, normalisation of sloppy casing, five kinds of bad data rejected, inactive products, and the provider returning only Ordering's types.

## Why

- **Isolation of change.** If the Catalog renames `UnitPriceCents` to `PriceMinor` or sends decimals, one file changes. Handlers, aggregates and tests of the Domain do not notice.
- **Language integrity.** The Domain says `Sku` and `Money` because that is how the business talks; "ProductCode" and "cents" would erode the ubiquitous language one convenient shortcut at a time.
- **Data-quality firewall.** Their bugs surface as a logged rejection at the border, not as a corrupt order discovered at shipping time.
- **Testability.** Handlers are tested with a fake `ICatalogPriceProvider` (Application tests) and the translator is tested alone; neither needs HTTP.

## Alternatives considered

- **Use the Catalog's DTO inside the Domain.** Zero translation code, total coupling; a Catalog release breaks Ordering.
- **Shared kernel** (both contexts share a `Product` library). Reasonable between two teams that change together; here the contexts are meant to evolve separately.
- **Conformist** (accept their model as is). Cheapest; fine when the other model is good and stable. We assume neither.
- **Copy product data into Ordering** (subscribe to Catalog events and keep a local price table). Removes the runtime call and its failure modes; adds data replication and staleness. A realistic next step, and the ACL would then sit on the event subscriber instead.

## Trade-offs

- More code (a DTO, a translator, an adapter, tests) for a one-field lookup.
- A runtime dependency on the Catalog: if it is down, adding lines fails (the port returns null, which the handler reports as `ProductNotFound`, a slightly misleading answer; see below).
- Rejecting bad data silently-with-a-log can hide a Catalog bug for a while; production needs an alert on translation rejections.

## What would change in production

- A real `HttpClient` (typed client, base address from configuration, a timeout, retry with jitter and a circuit breaker) behind the same `ICatalogHttpClient`.
- Distinguish "not found" from "Catalog unavailable": the port would return a result type so the API can answer 404 versus 503.
- Cache short-lived responses, and consider replicating prices by events (above).
- Consumer-driven contract tests against the Catalog's published API.

## Common mistakes

- **Letting the external DTO leave the adapter** (returning it, or putting it in a handler signature). The ACL is then decorative.
- **Translating without validating**: `new Sku(external.ProductCode)` equivalents, or copying a string into a domain field "as is".
- **Putting translation in the handler.** Then every handler that touches the Catalog repeats it, and the Application layer knows Catalog vocabulary.
- **Naming our types after theirs** ("CatalogProduct" is acceptable here because the port is *about* the Catalog; our `Order` must never hold a `CatalogProductResponse`).
- **Trusting prices from the client** "just this once", skipping the port.
- **Translating on every read of an order.** The price is a snapshot taken once when the line is added; the order does not call the Catalog again.

## Exercise for the reader

1. The Catalog starts sending `UnitPrice` as a decimal string ("19.99") instead of `UnitPriceCents`. Change only files in `AntiCorruption/`. How many files do you touch, and do the Application tests still pass untouched?
2. Make the ACL distinguish "unknown product" from "Catalog down". What changes in `ICatalogPriceProvider`, in `AddOrderLineCommandHandler`, and in which test?
3. Add a field `IsBackordered` to the Catalog response. Should Ordering care? Write down, before coding, which of the three outcomes (ignore it, reject backordered items, carry a flag in `CatalogProduct`) respects Ordering's language, and why.

## Related documents

[Bounded contexts and context map](../01-strategic-design/bounded-contexts-and-context-map.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)
