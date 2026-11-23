using System.Collections.Immutable;

namespace TensorSpace.Core.Diagnostics;

public sealed class NumericResult<T>
{
    private NumericResult(T? value, bool isSuccess, string? errorCode, string? errorMessage, ImmutableArray<NumericWarning> warnings)
    {
        Value = value;
        IsSuccess = isSuccess;
        ErrorCode = errorCode;
        ErrorMessage = errorMessage;
        Warnings = warnings;
    }

    public T? Value { get; }

    public bool IsSuccess { get; }

    public string? ErrorCode { get; }

    public string? ErrorMessage { get; }

    public ImmutableArray<NumericWarning> Warnings { get; }

    public static NumericResult<T> Success(T value, IEnumerable<NumericWarning>? warnings = null)
    {
        ArgumentNullException.ThrowIfNull(value);

        return new NumericResult<T>(
            value,
            isSuccess: true,
            errorCode: null,
            errorMessage: null,
            warnings: ToImmutableWarnings(warnings));
    }

    public static NumericResult<T> Failure(string errorCode, string errorMessage, IEnumerable<NumericWarning>? warnings = null)
    {
        if (string.IsNullOrWhiteSpace(errorCode))
        {
            throw new ArgumentException("Error code is required.", nameof(errorCode));
        }

        if (string.IsNullOrWhiteSpace(errorMessage))
        {
            throw new ArgumentException("Error message is required.", nameof(errorMessage));
        }

        return new NumericResult<T>(
            default,
            isSuccess: false,
            errorCode: errorCode.Trim(),
            errorMessage: errorMessage.Trim(),
            warnings: ToImmutableWarnings(warnings));
    }

    private static ImmutableArray<NumericWarning> ToImmutableWarnings(IEnumerable<NumericWarning>? warnings)
    {
        return warnings is null
            ? ImmutableArray<NumericWarning>.Empty
            : warnings.ToImmutableArray();
    }
}
