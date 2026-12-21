namespace TensorSpace.SignalProcessing.CurveFitting;

public sealed record CurveFitOptions
{
    public CurveFitOptions(
        int degree = 1,
        IllConditioningPolicy illConditioningPolicy = IllConditioningPolicy.Reject,
        bool retainSource = false)
    {
        if (degree < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(degree), degree, "Polynomial degree must be non-negative.");
        }

        if (!Enum.IsDefined(illConditioningPolicy))
        {
            throw new ArgumentOutOfRangeException(nameof(illConditioningPolicy), illConditioningPolicy, "Unsupported ill-conditioning policy.");
        }

        Degree = degree;
        IllConditioningPolicy = illConditioningPolicy;
        RetainSource = retainSource;
    }

    public int Degree { get; }

    public IllConditioningPolicy IllConditioningPolicy { get; }

    public bool RetainSource { get; }
}
