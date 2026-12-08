# ADR-0021: An anti-corruption layer around the Catalog

**Status:** Accepted · **Date:** 2026-12-08

**Code this governs:** [ICatalogPriceProvider.cs](../../src/Ordering.Application/Abstractions/ICatalogPriceProvider.cs) (the port, in Ordering's words), [CatalogPriceProvider.cs](../../src/Ordering.Infrastructure/AntiCorruption/CatalogPriceProvider.cs), [CatalogTranslator.cs](../../src/Ordering.Infrastructure/AntiCorruption/CatalogTranslator.cs), [CatalogProductResponse.cs](../../src/Ordering.Infrastructure/AntiCorruption/CatalogProductResponse.cs) (the Catalog's words), [ICatalogHttpClient.cs](../../src/Ordering.Infrastructure/AntiCorruption/ICatalogHttpClient.cs), [InMemoryCatalogHttpClient.cs](../../src/Ordering.Infrastructure/AntiCorruption/InMemoryCatalogHttpClient.cs). Teaching text: [anti-corruption-layer.md](../05-infrastructure/anti-corruption-layer.md).

## Context

An order line needs the product's SKU, name and current price. The Catalog is another context (here, a stand-in) with its own vocabulary: `ProductCode`, `UnitPriceCents` as a `long`, an ISO currency string, an `IsActive` flag. If those words leaked into Ordering, a change in the Catalog's model would ripple through our Domain, and its quirks (cents, nullable names) would become our problems.

## Decision

Ordering's Application layer defines the **port it needs** (`ICatalogPriceProvider.FindAsync(ProductId)` returning a small Ordering-shaped result). Infrastructure implements it with a translating adapter: an HTTP-client abstraction returns the Catalog's DTO, and `CatalogTranslator` converts it into Ordering's `Sku`, `Money` and `Currency`, mapping bad or inactive data to "not found" (logged) instead of letting it in. The price on a line is a **snapshot**: taken when the line is added, never recomputed from the Catalog afterwards, never supplied by the client.

## Why

- One class knows both models; everywhere else speaks only Ordering's language.
- Failures and junk from outside are absorbed at the boundary.
- The snapshot makes an order a faithful record of what the customer agreed to.

## Alternatives considered

- **Use the Catalog's DTOs directly in handlers.** Zero code, total coupling.
- **Shared kernel / shared `Product` type.** Couples both contexts' release cycles.
- **Trust the client's price.** A security hole.
- **Re-read the live price at submit.** Surprises the customer; a possible *policy*, but a different decision.

## Consequences

- One more port, adapter and translator to maintain, and translator tests.
- A real Catalog would add timeouts, retries and a circuit breaker around the HTTP client (the allowed-but-unused `Microsoft.Extensions.Http` is for that).
- The stand-in client is in-memory, so network failure modes are *not* exercised.

## Common mistakes

- Adding `if (response.X == null)` checks in the handler instead of the translator.
- Naming the port after the Catalog's API instead of Ordering's need.
- Caching the price on the aggregate and refreshing it silently.

## What would change in production

A real HTTP client with resilience policies, a contract test against the Catalog's published API, and a cache with an explicit staleness rule.

## Related documents

[The anti-corruption layer (Catalog adapter)](../05-infrastructure/anti-corruption-layer.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md) · [ADR index](README.md)
