namespace TensorSpace.SignalProcessing.Analysis.Trends;

public sealed record TrailingTrendOptions
{
    public TrailingTrendOptions(int windowLength)
    {
        if (windowLength < 2)
        {
            throw new ArgumentOutOfRangeException(nameof(windowLength), windowLength, "A trailing trend window must contain at least two observations.");
        }

        WindowLength = windowLength;
    }

    public int WindowLength { get; }
}
