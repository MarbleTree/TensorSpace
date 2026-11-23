# TensorSpace.Serialization.Json

Optional .NET 10 JSON interchange for immutable harmonic model snapshots. The package references `TensorSpace.SignalProcessing`; it does not add serializer dependencies to TensorSpace.Core or TensorSpace.SignalProcessing.

```csharp
NumericResult<string> json = HarmonicModelJson.Serialize(snapshot);
if (!json.IsSuccess)
{
	Console.Error.WriteLine($"{json.ErrorCode}: {json.ErrorMessage}");
	return;
}

NumericResult<HarmonicModelSnapshot> restored = HarmonicModelJson.Deserialize(json.Value);
```

`HarmonicModelJsonOptions.Default` limits imported payloads to 16 MiB UTF-8, nesting depth to 32, and harmonic components to 1,024. Limits can be changed through a validated options instance. The adapter accepts model schema 1.0 only; compatible newer format minors may add optional fields. It preserves coefficient order, units, finite IEEE-754 values (including signed zero and subnormals), and optional fit provenance without serializing training observations or reconstruction/residual artifacts.

Imported fit provenance is validated metadata, not evidence that TensorSpace performed the fit. Evaluation remains in `TensorSpace.SignalProcessing.Harmonic`; mathematical extrapolation is not a forecast. See the repository's T3 serialization specification and public-API sample for the complete format and integration flow.
