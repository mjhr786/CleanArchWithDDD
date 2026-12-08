using Ordering.Domain.Abstractions;
using Ordering.Domain.Results;

namespace Ordering.Domain.Orders;

/// <summary>Why an order was cancelled. Never blank (INV-ORD-07), trimmed, at most 200 characters.</summary>
public sealed class CancellationReason : ValueObject
{
    public const int MaxLength = 200;

    private CancellationReason(string text)
    {
        Text = text;
    }

    public string Text { get; }

    public static Result<CancellationReason> Create(string? text)
    {
        var trimmed = text?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return Result.Failure<CancellationReason>(OrderErrors.CancellationReasonRequired);
        }

        return trimmed.Length > MaxLength
            ? Result.Failure<CancellationReason>(OrderErrors.CancellationReasonTooLong)
            : Result.Success(new CancellationReason(trimmed));
    }

    public override string ToString() => Text;

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Text;
    }
}
