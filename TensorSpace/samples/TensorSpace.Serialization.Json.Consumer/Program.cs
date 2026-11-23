using System.Globalization;
using System.Linq;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.Serialization.Json;
using TensorSpace.SignalProcessing.Harmonic;

const int sampleCount = 48;
const double frequencyCyclesPerSample = 5d / sampleCount;
const double center = (sampleCount - 1) / 2d;
double[] observations = Enumerable.Range(0, sampleCount)
    .Select(index => 0.25
        + (1.5 * Math.Cos(2 * Math.PI * frequencyCyclesPerSample * (index - center)))
        - (0.4 * Math.Sin(2 * Math.PI * frequencyCyclesPerSample * (index - center))))
    .ToArray();

SampledSeries training = new(
    observations,
    TimeAxis.CreateUniform(sampleCount, 0.5, "seconds"),
    valueUnit: "unitless");
NumericContext context = new();
NumericResult<HarmonicFitResult> fit = new HarmonicRegressor().Fit(
    training,
    new HarmonicFitOptions([frequencyCyclesPerSample]),
    context);
if (!fit.IsSuccess)
{
    Console.Error.WriteLine($"{fit.ErrorCode}: {fit.ErrorMessage}");
    return 1;
}

foreach (NumericWarning warning in fit.Warnings)
{
    Console.Error.WriteLine($"{warning.Code}: {warning.Message}");
}

HarmonicModelSnapshot snapshot = fit.Value.ToModelSnapshot();
NumericResult<string> json = HarmonicModelJson.Serialize(snapshot);
if (!json.IsSuccess)
{
    Console.Error.WriteLine($"{json.ErrorCode}: {json.ErrorMessage}");
    return 1;
}

NumericResult<HarmonicModelSnapshot> restored = HarmonicModelJson.Deserialize(json.Value);
if (!restored.IsSuccess)
{
    Console.Error.WriteLine($"{restored.ErrorCode}: {restored.ErrorMessage}");
    return 1;
}

double[] sampleIndices = [0, 24.5, sampleCount];
NumericResult<HarmonicEvaluationResult> evaluated = new HarmonicModelEvaluator().EvaluateMany(
    restored.Value,
    sampleIndices,
    context,
    new HarmonicEvaluationOptions(allowExtrapolation: true));
if (!evaluated.IsSuccess)
{
    Console.Error.WriteLine($"{evaluated.ErrorCode}: {evaluated.ErrorMessage}");
    return 1;
}

foreach (NumericWarning warning in evaluated.Warnings)
{
    Console.Error.WriteLine($"{warning.Code}: {warning.Message}");
}

for (int i = 0; i < evaluated.Value.Values.Length; i++)
{
    string extrapolationLabel = sampleIndices[i] > sampleCount - 1
        ? " (mathematical extrapolation; no prediction accuracy implied)"
        : string.Empty;
    string value = evaluated.Value.Values[i].ToString("R", CultureInfo.InvariantCulture);
    Console.WriteLine($"x={sampleIndices[i].ToString("R", CultureInfo.InvariantCulture)}: {value} {evaluated.Value.ValueUnit}{extrapolationLabel}");
}

return 0;
