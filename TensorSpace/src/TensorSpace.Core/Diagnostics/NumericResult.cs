using System.Collections.Immutable;

namespace TensorSpace.Core.Diagnostics;

public sealed class NumericResult<T>
{
    private readonly T? _value;
    private readonly string? _errorCode;
    private readonly string? _errorMessage;

    private NumericResult(T? value, bool isSuccess, string? errorCode, string? errorMessage, ImmutableArray<NumericWarning> warnings)
    {
        _value = value;
        IsSuccess = isSuccess;
        _errorCode = errorCode;
        _errorMessage = errorMessage;
        Warnings = warnings;
    }

    public T Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException("Cannot access Value for a failed result.");

    public bool IsSuccess { get; }

    public string ErrorCode => !IsSuccess
        ? _errorCode!
        : throw new InvalidOperationException("Cannot access ErrorCode for a successful result.");

    public string ErrorMessage => !IsSuccess
        ? _errorMessage!
        : throw new InvalidOperationException("Cannot access ErrorMessage for a successful result.");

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

    public bool TryGetValue(out T? value)
    {
        value = _value;
        return IsSuccess;
    }

    public bool TryGetError(out string? errorCode, out string? errorMessage)
    {
        errorCode = _errorCode;
        errorMessage = _errorMessage;
        return !IsSuccess;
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
