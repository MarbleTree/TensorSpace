namespace TensorSpace.SignalProcessing.Analysis;

public enum AnalysisMetricState
{
    NotRequested = 0,
    Available = 1,
    MathematicallyUndefined = 2
}

public readonly struct AnalysisMetric
{
    private readonly double _value;
    private readonly AnalysisMetricState _state;
    private readonly string? _reasonCode;

    private AnalysisMetric(AnalysisMetricState state, double value, string? reasonCode)
    {
        _state = state;
        _value = value;
        _reasonCode = reasonCode;
    }

    public AnalysisMetricState State => _state;

    public double Value => _state == AnalysisMetricState.Available
        ? _value
        : throw new InvalidOperationException("Value is available only for an available analysis metric.");

    public string? ReasonCode => _state switch
    {
        AnalysisMetricState.Available => null,
        AnalysisMetricState.NotRequested => AnalysisMetricReasonCodes.NotRequested,
        AnalysisMetricState.MathematicallyUndefined => _reasonCode,
        _ => throw new InvalidOperationException("The analysis metric state is invalid.")
    };

    public bool TryGetValue(out double value)
    {
        value = _state == AnalysisMetricState.Available ? _value : default;
        return _state == AnalysisMetricState.Available;
    }

    internal static AnalysisMetric Available(double value)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "Available analysis metrics must be finite.");
        }

        return new AnalysisMetric(AnalysisMetricState.Available, value, reasonCode: null);
    }

    internal static AnalysisMetric Undefined(string reasonCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonCode);
        return new AnalysisMetric(AnalysisMetricState.MathematicallyUndefined, default, reasonCode.Trim());
    }
}
