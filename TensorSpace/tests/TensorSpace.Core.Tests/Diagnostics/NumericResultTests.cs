using TensorSpace.Core.Diagnostics;

namespace TensorSpace.Core.Tests.Diagnostics;

public class NumericResultTests
{
    [Fact]
    public void Success_StoresValueAndWarnings()
    {
        NumericWarning warning = new("W001", "Test warning");

        NumericResult<int> result = NumericResult<int>.Success(7, [warning]);

        Assert.True(result.IsSuccess);
        Assert.Equal(7, result.Value);
        Assert.Throws<InvalidOperationException>(() => _ = result.ErrorCode);
        Assert.Throws<InvalidOperationException>(() => _ = result.ErrorMessage);
        Assert.Single(result.Warnings);

        Assert.True(result.TryGetValue(out int value));
        Assert.Equal(7, value);
        Assert.False(result.TryGetError(out _, out _));
    }

    [Fact]
    public void Failure_StoresErrorAndNoValue()
    {
        NumericResult<int> result = NumericResult<int>.Failure("E001", "Invalid input");

        Assert.False(result.IsSuccess);
        Assert.Equal("E001", result.ErrorCode);
        Assert.Equal("Invalid input", result.ErrorMessage);
        Assert.Throws<InvalidOperationException>(() => _ = result.Value);
        Assert.True(result.TryGetError(out string? code, out string? message));
        Assert.Equal("E001", code);
        Assert.Equal("Invalid input", message);
        Assert.False(result.TryGetValue(out _));
    }

    [Fact]
    public void Failure_RejectsBlankCodes()
    {
        Assert.Throws<ArgumentException>(() => NumericResult<int>.Failure("", "message"));
        Assert.Throws<ArgumentException>(() => NumericResult<int>.Failure("E001", " "));
    }
}
