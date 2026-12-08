using Ordering.Domain.Abstractions;
using Ordering.Domain.Results;

namespace Ordering.Domain.Customers;

/// <summary>
/// A deliberately TINY aggregate: Ordering's own view of a customer (who they are, how loyal they are).
/// It exists to show a second aggregate root next to <see cref="Orders.Order"/>.
/// The two never hold each other: Order stores a <see cref="CustomerId"/>, and anything that needs both
/// (see <see cref="Orders.OrderPricingPolicy"/>) loads each by id in the Application layer.
/// Deliberately holds no e-mail, address book or payment data: Ordering does not need them.
/// </summary>
public sealed class Customer : AggregateRoot<CustomerId>
{
    private const int MaxNameLength = 100;

    private Customer(CustomerId id, string displayName)
        : base(id)
    {
        DisplayName = displayName;
        Tier = LoyaltyTier.Standard;
    }

    public string DisplayName { get; private set; }

    public LoyaltyTier Tier { get; private set; }

    public static Result<Customer> Register(CustomerId id, string? displayName)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("A customer needs a real identity.", nameof(id));
        }

        var name = Normalize(displayName);
        return name is null
            ? Result.Failure<Customer>(CustomerErrors.DisplayNameRequired)
            : Result.Success(new Customer(id, name));
    }

    public Result Rename(string? displayName)
    {
        var name = Normalize(displayName);
        if (name is null)
        {
            return Result.Failure(CustomerErrors.DisplayNameRequired);
        }

        DisplayName = name;
        return Result.Success();
    }

    public void ChangeTier(LoyaltyTier tier)
    {
        if (!Enum.IsDefined(tier))
        {
            throw new ArgumentOutOfRangeException(nameof(tier), tier, "Unknown loyalty tier.");
        }

        Tier = tier;
    }

    private static string? Normalize(string? displayName)
    {
        var trimmed = displayName?.Trim();
        return string.IsNullOrEmpty(trimmed) || trimmed.Length > MaxNameLength ? null : trimmed;
    }
}
