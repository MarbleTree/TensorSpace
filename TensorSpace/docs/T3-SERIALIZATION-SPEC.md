# T3 Model Snapshot — Serialization Specification

**Status:** T3.3 implementation passed independent review and Windows/Linux Release CI run 21. T3.4 adversarial validation and Windows/Linux Release package checks passed in run 23. The optional `TensorSpace.Serialization.Json` adapter uses .NET 10 `System.Text.Json`; public numerical contracts remain serializer-neutral. It exposes `HarmonicModelJson.Serialize`/`Deserialize`, immutable validated import limits, and stable `model.*` failures. The consumer example is in `samples/TensorSpace.Serialization.Json.Consumer`.

## 1. Boundary and format

The portable, JSON-compatible value schema is implemented by the optional `TensorSpace.Serialization.Json` adapter. Core and SignalProcessing types do not depend on a JSON serializer, database, network, or application. In-memory consumers need not reference the adapter.

The serialized document contains data only. It must not include CLR full names, assembly-qualified type names, delegates, executable expressions, arbitrary type discriminators, reflection instructions, or data requiring plugin activation.

The supported format identifier is `tensorspace.model-snapshot`, with format version `1.0`. Model schema `1.0` is independently validated. The adapter accepts additive optional fields only for a newer minor version within format major `1`; unknown fields in format `1.0` are rejected. Required fields remain required for every compatible minor. Schema/model conventions are still validated against the exact supported harmonic schema and are never inferred from the envelope version.

Two independent versions are required:

- `formatVersion`: envelope/JSON schema version.
- `model.schemaVersion`: mathematical model snapshot contract version.

The algorithm's implementation version is a third, independent provenance value. None may be substituted for another.

The model descriptor has mandatory model identity but no algorithm field. Algorithm ID/version is present only inside optional fit provenance. The T3.1 runtime contract supports exactly model schema `1.0` represented by two-part major/minor values; readers must reject unsupported majors/minors and versions carrying build/revision components until those versions are explicitly implemented. Schema 1.0 has no recognized required-feature tokens, so its required-feature list must be empty. Model type, coordinate ID, and coefficient-convention ID must match the exact supported harmonic constants.

The envelope's `requiredFeatures` is the serialized representation of the model descriptor's required-feature set; there is one canonical set and no conflicting nested copy. Compatible-minor additions are optional by default. Any field needed to interpret new semantics must be represented by a required-feature token that older readers reject.

## 2. JSON shape

Canonical property names and ordering used by the adapter:

```json
{
  "formatId": "tensorspace.model-snapshot",
  "formatVersion": { "major": 1, "minor": 0 },
  "requiredFeatures": [],
  "model": {
	"familyId": "tensorspace.signal-model",
	"modelTypeId": "tensorspace.harmonic.fixed-frequency",
	"schemaVersion": { "major": 1, "minor": 0 },
	"capabilityIds": [ "evaluate.batch", "evaluate.scalar" ],
	"coordinateSystemId": "tensorspace.sample-index-from-training-start.v1",
	"coefficientConventionId": "tensorspace.harmonic.centered-cosine-sine.v1",
	"parameters": {
	  "trainingSampleCount": 128,
	  "centerSampleIndex": 63.5,
	  "sampleInterval": { "value": 0.5, "unit": "seconds" },
	  "valueUnit": "unitless",
	  "interceptAtCenter": 0.25,
	  "linearTrendSlopePerSample": null,
	  "harmonics": [
		{
		  "frequencyCyclesPerSample": 0.0625,
		  "cosineCoefficient": 1.65,
		  "sineCoefficient": 0.54
		}
	  ]
	},
	"fitProvenance": {
	  "algorithmDescriptor": {
		"id": "tensorspace.signal-processing.fixed-frequency-harmonic-fit",
		"version": "1.0.0",
		"capability": "Fit",
		"requiredSamplingAssumption": "Uniform sampling with an explicit positive sample interval and unit",
		"optionsSchemaVersion": "1",
		"outputSchemaVersion": "1"
	  },
	  "sampleCount": 128,
	  "sampleInterval": 0.5,
	  "sampleIntervalUnit": "seconds",
	  "frequencyUnit": "cycles per sample",
	  "centerSampleIndex": 63.5,
	  "parameterCount": 3,
	  "numericalRank": 3,
	  "rankTolerance": 1e-14,
	  "conditionNumber": 1.2,
	  "illConditioningPolicy": "Reject",
	  "solverName": "Math.NET Numerics Householder QR and singular-value-only SVD",
	  "solverVersion": "5.0.0",
	  "warnings": []
	}
  }
}
```

`fitProvenance` is optional and may be absent when no actual fitting run is being reported. When present, it contains the actual algorithm descriptor and the complete portable projection of current T2 fit diagnostics; neither may be fabricated or defaulted by the library. The example's numeric values are illustrative, not reference fit output. Do not serialize reconstructed/residual training series in the minimal snapshot. If optional training-artifact export is later required, define its own versioned, opt-in payload.

## 3. Required and optional fields

| Object | Required v1 fields | Optional v1 fields / rules |
|---|---|---|
| Envelope | `formatId`, `formatVersion`, `requiredFeatures`, `model` | Extension fields are ignored only under the compatible-minor policy below. |
| Model identity | `familyId`, `modelTypeId`, `schemaVersion`, `capabilityIds`, `coordinateSystemId`, `coefficientConventionId`, `parameters` | `fitProvenance` is optional and its absence means unavailable, not zero. Model identity contains no algorithm field. |
| Fit provenance, if present | Complete `algorithmDescriptor` plus every current `HarmonicFitProvenance` diagnostic field | No CLR type/assembly. Unknown algorithm version is retained as provenance; compatibility is decided from model schema/type/conventions/features. |
| Parameters | Positive sample count, center sample index, positive finite interval/unit, value unit, finite center intercept, trend field, ordered `harmonics` array | `linearTrendSlopePerSample` may be JSON `null` to mean no trend. No implicit default for required values. |
| Harmonic coefficient | finite cycles/sample frequency, finite cosine coefficient, finite sine coefficient | No amplitude/phase fields are authoritative; they are derived. |
| Fit diagnostic projection, if present | Sample metadata/frequency unit, center, rank, parameter count, finite threshold/condition, policy ID, solver name/version, and warning code/message values | All current projected fields are required together; future projection extensions must be optional or feature-gated. |

Empty harmonic arrays are valid (intercept-only or trend-only). Array order is semantically significant and is preserved. Unit strings are preserved exactly after the same validation/trim policy as Core; no unit conversion occurs during serialization.

## 4. Compatibility policy

- A reader rejects an unknown `formatId`, unsupported envelope major, unknown model family/type, unsupported model schema major, unsupported coordinate/coefficient convention, or unknown required feature with a stable `model.*` failure.
- Within a recognized major, compatible minor revisions may add only optional fields or feature-gated semantics. A reader may ignore unknown optional fields in a compatible newer minor. It must reject any unknown item in `requiredFeatures`. It must not silently interpret an unknown semantic field as a known default.
- A newer reader may read older supported minor versions using only defaults specified by that version. Missing required fields fail; no fabricated diagnostics/coefficients.
- The format and model schema versions contain only major/minor fields. Nonsemantic documentation clarifications do not change either version.
- Unknown fields ignored by a reader are not guaranteed to survive deserialize/serialize forwarding. A future relay/archival product needing lossless unknown-field preservation requires an explicit extension-data contract.
- Algorithm implementation ID/version is provenance and does not override the recognized model equation. Consumers can report unknown provenance while evaluating a supported parameter schema. A change to parameter meaning requires a convention/type/schema change.
- T3.1 accepts only schema 1.0; compatible-minor handling for serialized envelopes does not authorize an in-memory descriptor to claim a model schema version the runtime has not explicitly implemented.

## 5. Import validation

The adapter treats the document as untrusted input. Validate before constructing the public snapshot:

1. Enforce payload size/depth and component-count limits before model-array allocation. `HarmonicModelJsonOptions.Default` uses a maximum UTF-8 payload of 16 MiB, maximum JSON nesting depth 32, and maximum 1,024 harmonic components. All three are configurable and must be positive (component count may be zero); over-limit input fails explicitly. The UTF-8 byte limit is checked before JSON parsing/allocation, and component count is checked before constructing harmonic objects/arrays. These limits apply to import; runtime/provider overhead is not a process-wide memory bound.
2. Validate known format ID/version and required-feature tokens before binding model fields.
3. Validate recognized family/type/schema/convention/capabilities and required fields.
4. Require finite values for every parameter and numerical diagnostic. Reject NaN and either infinity (JSON itself disallows named NaN/Infinity tokens; parsers may still accept extensions).
5. Require `trainingSampleCount > 0`, `centerSampleIndex == (N-1)/2`, finite positive sample interval, nonempty declared units, valid finite frequencies strictly inside `(0,0.5)`, no exact duplicate frequencies, and finite coefficients/intercept/trend.
6. If fit provenance exists, require every algorithm-descriptor and projection field, sensible dimensions, `numericalRank == parameterCount`, and sample/center metadata consistent with the model parameters; reject contradictory warnings/policy metadata. Do not infer missing provenance or diagnostics.
7. Construct immutable arrays only after structural/resource preflight. No partial object is returned on any failure.

Import limits do not constrain `Serialize`: it can produce a payload larger than 16 MiB, which will then be rejected by default `Deserialize` unless the caller selects a larger import limit. This is intentional; the limits defend the untrusted-input path and are not an output cap. Unknown optional fields accepted in a compatible newer format minor are discarded and are not preserved when a document is forwarded. Only model schema 1.0 is supported, regardless of the envelope format minor. Imported fit provenance remains structurally checked caller-supplied metadata and is not authenticated.

Use stable error codes such as `model.serialization_failure`, `model.unsupported_format_version`, `model.unsupported_model_type`, `model.unsupported_schema_version`, `model.unsupported_feature`, and `model.invalid_snapshot`. Do not expose raw parser/library exception messages or perform fallback deserialization.

## 6. Deterministic output

For an unchanged adapter version and snapshot, serialization must be deterministic: UTF-8 without BOM; fixed property order; no insignificant whitespace; invariant round-trip representation for finite IEEE-754 doubles; fixed lowercase IDs; capability/feature arrays ordinal-sorted; harmonic arrays in caller order; warnings in recorded order. Preserve signed zero if the chosen JSON number writer can round-trip it; otherwise reject a non-preserving representation rather than silently change a coefficient. No timestamps, environment paths, generated IDs, or random values are added.

Tests compare serialized bytes for repeated writes and compare imported doubles to original double bit patterns, including signed zero and subnormal values. Cross-serializer-version byte identity is not promised unless both implement the same canonicalization contract. Semantic round-trip and exact finite parameter round-trip are required.

## 7. Downstream console example

The following illustrates the implemented public-API flow. The complete compile-ready consumer is `samples/TensorSpace.Serialization.Json.Consumer/Program.cs`; it is included in the solution and uses project/package references rather than private implementation access. It does not copy the fitting algorithm.

```csharp
using System.Globalization;
using System.Linq;
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.Harmonic;
using TensorSpace.Serialization.Json;

const int sampleCount = 128;
double frequency = 8d / sampleCount;
double[] observations = Enumerable.Range(0, sampleCount)
	.Select(i => 0.25 + (1.75 * Math.Cos((2 * Math.PI * frequency * (i - ((sampleCount - 1) / 2d))) - 0.31)))
	.ToArray();

SampledSeries training = new(
	observations,
	TimeAxis.CreateUniform(observations.Length, 0.5, "seconds"),
	valueUnit: "unitless");
NumericContext context = new();

NumericResult<HarmonicFitResult> fit = new HarmonicRegressor().Fit(
	training,
	new HarmonicFitOptions([frequency]),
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

// 128 is outside the training range [0, observations.Length-1]; this is an
// explicit mathematical extrapolation, not a validated forecast.
NumericResult<HarmonicEvaluationResult> evaluated = new HarmonicModelEvaluator().EvaluateMany(
	restored.Value,
	[observations.Length - 1d, observations.Length],
	context,
	new HarmonicEvaluationOptions(allowExtrapolation: true));
if (!evaluated.IsSuccess)
{
	Console.Error.WriteLine($"{evaluated.ErrorCode}: {evaluated.ErrorMessage}");
	return 1;
}

foreach (double value in evaluated.Value.Values)
{
	Console.WriteLine(value.ToString("R", CultureInfo.InvariantCulture) + " " + evaluated.Value.ValueUnit);
}
```

The implemented sample includes a small analytic input array, reports model/value units, inspects fit warnings and evaluation errors, and labels the out-of-range value as mathematical extrapolation. Retaining `snapshot` in memory is valid without JSON; serialization is optional and adapter-owned.

## 8. Package boundary

The JSON schema is portable; the .NET adapter is optional. No JSON attributes or serializer-specific types belong on `HarmonicModelSnapshot` or Core data types. The adapter uses the .NET 10 BCL serializer internally; public methods expose only `NumericResult<T>`, model contracts, strings, and adapter-owned validated limit options, not serializer nodes/options. The dependency direction is `Serialization.Json -> SignalProcessing -> Core`; neither numerical assembly references the adapter or `System.Text.Json`. Stream APIs, if added, must document ownership and cancellation. Database storage and remote transport are outside scope.

Imported fit provenance is checked for structural/numeric consistency and agreement with model sample metadata. It remains caller-supplied metadata and is not cryptographic or other proof that TensorSpace performed the fit.
