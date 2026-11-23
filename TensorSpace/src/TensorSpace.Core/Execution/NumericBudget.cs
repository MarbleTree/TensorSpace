namespace TensorSpace.Core.Execution;

public sealed record NumericBudget
{
    public NumericBudget(int maxIterations, int maxMemoryMegabytes, TimeSpan? maxWallClockTime)
    {
        if (maxIterations <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxIterations), maxIterations, "Max iterations must be greater than zero.");
        }

        if (maxMemoryMegabytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxMemoryMegabytes), maxMemoryMegabytes, "Max memory must be greater than zero.");
        }

        if (maxWallClockTime.HasValue && maxWallClockTime.Value <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(maxWallClockTime), maxWallClockTime, "Max wall clock time must be greater than zero when provided.");
        }

        MaxIterations = maxIterations;
        MaxMemoryMegabytes = maxMemoryMegabytes;
        MaxWallClockTime = maxWallClockTime;
    }

    public static NumericBudget Default { get; } = new(maxIterations: 100_000, maxMemoryMegabytes: 1024, maxWallClockTime: TimeSpan.FromMinutes(2));

    public int MaxIterations { get; }

    public int MaxMemoryMegabytes { get; }

    public TimeSpan? MaxWallClockTime { get; }
}
