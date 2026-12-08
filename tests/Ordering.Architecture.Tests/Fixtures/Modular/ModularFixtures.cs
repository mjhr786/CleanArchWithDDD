namespace Ordering.Architecture.Tests.Fixtures.Modular;

// DELIBERATELY WRONG and correct samples for the modular-monolith rules.

/// <summary>A "contract" that is a class with behaviour: contracts must be plain records or enums.</summary>
public sealed class BadContractClass
{
    public Guid Id { get; set; }

    public string Describe() => Id.ToString();
}

public sealed record GoodContractRecord(Guid OrderId, string Sku, int Quantity);

public enum GoodContractEnum
{
    None = 0,
}

/// <summary>Stands in for a Domain class that uses an integration event (published language) directly.</summary>
public sealed class DomainTypeUsingAnIntegrationEvent
{
    public Shared.Contracts.IntegrationEvent? Event { get; init; }
}

/// <summary>A Domain class that does not.</summary>
public sealed class DomainTypeWithoutContracts
{
    public Guid Id { get; init; }
}
