namespace Inventory.Domain.Results;

/// <summary>
/// The outcome of an operation that can fail for a reason the business expects
/// (an order that is empty, a quantity of zero). Failure is a normal return value, not an exception.
/// Programming errors (null arguments, impossible states) still throw. See docs/03-domain-layer/result-vs-exceptions.md.
/// </summary>
public class Result
{
    private readonly Error? _error;

    protected Result(Error? error)
    {
        _error = error;
    }

    public bool IsSuccess => _error is null;

    public bool IsFailure => !IsSuccess;

    /// <summary>The failure reason. Asking a successful result for its error is a bug, so it throws.</summary>
    public Error Error => _error ?? throw new InvalidOperationException("A successful result has no error.");

    public static Result Success() => new(null);

    public static Result Failure(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new Result(error);
    }

    public static Result<T> Success<T>(T value)
    {
        if (value is null)
        {
            throw new ArgumentNullException(nameof(value), "A successful result must carry a value.");
        }

        return new Result<T>(value, null);
    }

    public static Result<T> Failure<T>(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new Result<T>(default, error);
    }
}

/// <summary>A <see cref="Result"/> that carries a value when it succeeded.</summary>
public sealed class Result<T> : Result
{
    private readonly T? _value;

    internal Result(T? value, Error? error)
        : base(error)
    {
        _value = value;
    }

    /// <summary>The value of a successful result. Reading it from a failure is a bug, so it throws.</summary>
    public T Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException($"A failed result has no value. Failure was: {Error}");
}
