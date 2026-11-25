namespace TensorSpace.SignalProcessing.Smoothing;

public sealed record SimpleMovingAverageOptions
{
    public SimpleMovingAverageOptions(int windowSize)
    {
        if (windowSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(windowSize), windowSize, "Window size must be greater than zero.");
        }

        WindowSize = windowSize;
    }

    public int WindowSize { get; }
}
