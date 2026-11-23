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
        Assert.Null(result.ErrorCode);
        Assert.Single(result.Warnings);
    }

    [Fact]
    public void Failure_StoresErrorAndNoValue()
    {
        NumericResult<int> result = NumericResult<int>.Failure("E001", "Invalid input");

        Assert.False(result.IsSuccess);
        Assert.Equal("E001", result.ErrorCode);
        Assert.Equal("Invalid input", result.ErrorMessage);
        Assert.Equal(0, result.Value);
    }

    [Fact]
    public void Failure_RejectsBlankCodes()
    {
        Assert.Throws<ArgumentException>(() => NumericResult<int>.Failure("", "message"));
        Assert.Throws<ArgumentException>(() => NumericResult<int>.Failure("E001", " "));
    }
}
