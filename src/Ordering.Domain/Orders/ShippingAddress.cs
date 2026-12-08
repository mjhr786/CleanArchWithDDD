using Ordering.Domain.Abstractions;
using Ordering.Domain.Results;

namespace Ordering.Domain.Orders;

/// <summary>
/// Where to send the order. A value object: two addresses with the same text are the same address,
/// and changing one means replacing it (<see cref="Order.SetShippingAddress"/>). Self-validating.
/// </summary>
public sealed class ShippingAddress : ValueObject
{
    private const int MaxFieldLength = 100;

    private ShippingAddress(string recipient, string line1, string? line2, string city, string postalCode, string countryCode)
    {
        Recipient = recipient;
        Line1 = line1;
        Line2 = line2;
        City = city;
        PostalCode = postalCode;
        CountryCode = countryCode;
    }

    public string Recipient { get; }

    public string Line1 { get; }

    public string? Line2 { get; }

    public string City { get; }

    public string PostalCode { get; }

    /// <summary>Two-letter country code, upper case ("DE").</summary>
    public string CountryCode { get; }

    public static Result<ShippingAddress> Create(
        string? recipient,
        string? line1,
        string? line2,
        string? city,
        string? postalCode,
        string? countryCode)
    {
        var required = new[]
        {
            ("Recipient", recipient),
            ("Line1", line1),
            ("City", city),
            ("PostalCode", postalCode),
            ("CountryCode", countryCode),
        };

        foreach (var (name, value) in required)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return Result.Failure<ShippingAddress>(OrderErrors.InvalidShippingAddress($"{name} is required."));
            }

            if (value.Trim().Length > MaxFieldLength)
            {
                return Result.Failure<ShippingAddress>(OrderErrors.InvalidShippingAddress($"{name} is too long."));
            }
        }

        var country = countryCode!.Trim().ToUpperInvariant();
        if (country.Length != 2 || !country.All(char.IsAsciiLetterUpper))
        {
            return Result.Failure<ShippingAddress>(OrderErrors.InvalidShippingAddress("CountryCode must be two letters."));
        }

        var optionalLine2 = string.IsNullOrWhiteSpace(line2) ? null : line2.Trim();
        return Result.Success(new ShippingAddress(
            recipient!.Trim(), line1!.Trim(), optionalLine2, city!.Trim(), postalCode!.Trim(), country));
    }

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Recipient;
        yield return Line1;
        yield return Line2;
        yield return City;
        yield return PostalCode;
        yield return CountryCode;
    }
}
