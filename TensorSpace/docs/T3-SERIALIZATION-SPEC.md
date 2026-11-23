# T3 Model Snapshot — Serialization Specification

**Status:** T3.0 proposal. No serializer, DTO, JSON package, or persistence API is implemented. T3.3 is gated on review.

## 1. Boundary and format

Define a portable, JSON-compatible value schema for a harmonic model snapshot. Do not make Core or SignalProcessing types depend on a particular JSON serializer, database, network, or application. T3.3 should implement the JSON reader/writer in an optional `TensorSpace.Serialization.Json` adapter that references the harmonic contracts. In-memory consumers need not reference that adapter.

The serialized document contains data only. It must not include CLR full names, assembly-qualified type names, delegates, executable expressions, arbitrary type discriminators, reflection instructions, or data requiring plugin activation.

Two independent versions are required:

- `formatVersion`: envelope/JSON schema version.
- `model.schemaVersion`: mathematical model snapshot contract version.

The algorithm's implementation version is a third, independent provenance value. None may be substituted for another.

The envelope's `requiredFeatures` is the serialized representation of the model descriptor's required-feature set; there is one canonical set and no conflicting nested copy. Compatible-minor additions are optional by default. Any field needed to interpret new semantics must be represented by a required-feature token that older readers reject.

## 2. Proposed JSON shape

Illustrative only; exact names are pending approval:

```json
{
  "formatId": "tensorspace.model-snapshot",
  "formatVersion": { "major": 1, "minor": 0 },
  "requiredFeatures": [],
  "model": {
	"familyId": "tensorspace.signal-model",
	"modelTypeId": "tensorspace.harmonic.fixed-frequency",
	"schemaVersion": { "major": 1, "minor": 0 },
	"algorithm": {
	  "id": "tensorspace.signal-processing.fixed-frequency-harmonic-fit",
	  "implementationVersion": "1.0.0"
	},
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
	"fitDiagnostics": {
	  "numericalRank": 3,
	  "parameterCount": 3,
	  "rankTolerance": 1e-14,
	  "conditionNumber": 1.2,
	  "illConditioningPolicy": "Reject",
	  "warnings": []
	}
  }
}
```

`fitDiagnostics` may be absent only when provenance is unavailable. The example's numeric values are illustrative, not reference fit output. Do not serialize reconstructed/residual training series in the minimal snapshot. If optional training-artifact export is later required, define its own versioned, opt-in payload.

## 3. Required and optional fields

| Object | Required v1 fields | Optional v1 fields / rules |
|---|---|---|
| Envelope | `formatId`, `formatVersion`, `requiredFeatures`, `model` | Extension fields are ignored only under the compatible-minor policy below. |
| Model identity | `familyId`, `modelTypeId`, `schemaVersion`, `algorithm`, `capabilityIds`, `coordinateSystemId`, `coefficientConventionId`, `parameters` | `fitDiagnostics` is optional and its absence means unavailable, not zero. |
| Algorithm provenance | Stable `id`, semantic implementation version | No CLR type/assembly. Unknown version is retained; evaluation compatibility is decided from model schema/type/conventions/features. |
| Parameters | Positive sample count, center sample index, positive finite interval/unit, value unit, finite center intercept, trend field, ordered `harmonics` array | `linearTrendSlopePerSample` may be JSON `null` to mean no trend. No implicit default for required values. |
| Harmonic coefficient | finite cycles/sample frequency, finite cosine coefficient, finite sine coefficient | No amplitude/phase fields are authoritative; they are derived. |
| Diagnostics, if present | rank, parameter count, finite threshold/condition, policy ID, warning code/message values | Any future diagnostic extension must be optional or feature-gated. |

Empty harmonic arrays are valid (intercept-only or trend-only). Array order is semantically significant and is preserved. Unit strings are preserved exactly after the same validation/trim policy as Core; no unit conversion occurs during serialization.

## 4. Compatibility policy

- A reader rejects an unknown `formatId`, unsupported envelope major, unknown model family/type, unsupported model schema major, unsupported coordinate/coefficient convention, or unknown required feature with a stable `model.*` failure.
- Within a recognized major, compatible minor revisions may add only optional fields or feature-gated semantics. A reader may ignore unknown optional fields in a compatible newer minor. It must reject any unknown item in `requiredFeatures`. It must not silently interpret an unknown semantic field as a known default.
- A newer reader may read older supported minor versions using only defaults specified by that version. Missing required fields fail; no fabricated diagnostics/coefficients.
- The format and model schema versions contain only major/minor fields. Nonsemantic documentation clarifications do not change either version.
- Unknown fields ignored by a reader are not guaranteed to survive deserialize/serialize forwarding. A future relay/archival product needing lossless unknown-field preservation requires an explicit extension-data contract.
- Algorithm implementation ID/version is provenance and does not override the recognized model equation. Consumers can report unknown provenance while evaluating a supported parameter schema. A change to parameter meaning requires a convention/type/schema change.

## 5. Import validation

The adapter treats the document as untrusted input. Validate before constructing the public snapshot:

1. Enforce payload size/depth and component-count limits before large allocation. Proposed defaults to review: 16 MiB, depth 32, and a configurable harmonic count cap; do not accept unbounded payloads.
2. Validate known format ID/version and required-feature tokens before binding model fields.
3. Validate recognized family/type/schema/convention/capabilities and required fields.
4. Require finite values for every parameter and numerical diagnostic. Reject NaN and either infinity (JSON itself disallows named NaN/Infinity tokens; parsers may still accept extensions).
5. Require `trainingSampleCount > 0`, `centerSampleIndex == (N-1)/2`, finite positive sample interval, nonempty declared units, valid finite frequencies strictly inside `(0,0.5)`, no exact duplicate frequencies, and finite coefficients/intercept/trend.
6. If diagnostics exist, require sensible dimensions, `0 <= rank <= parameterCount`, and rank/parameter-count consistency with the documented successful-fit contract; reject contradictory warnings/policy metadata. Do not infer missing diagnostics.
7. Construct immutable arrays only after structural/resource preflight. No partial object is returned on any failure.

Use stable error codes such as `model.serialization_failure`, `model.unsupported_format_version`, `model.unsupported_model_type`, `model.unsupported_schema_version`, `model.unsupported_feature`, and `model.invalid_snapshot`. Do not expose raw parser/library exception messages or perform fallback deserialization.

## 6. Deterministic output

For an unchanged adapter version and snapshot, serialization must be deterministic: UTF-8 without BOM; fixed property order; no insignificant whitespace; invariant round-trip representation for finite IEEE-754 doubles; fixed lowercase IDs; capability/feature arrays ordinal-sorted; harmonic arrays in caller order; warnings in recorded order. Preserve signed zero if the chosen JSON number writer can round-trip it; otherwise reject a non-preserving representation rather than silently change a coefficient. No timestamps, environment paths, generated IDs, or random values are added.

Tests compare serialized bytes for repeated writes and compare imported doubles to original double bit patterns, including signed zero and subnormal values. Cross-serializer-version byte identity is not promised unless both implement the same canonicalization contract. Semantic round-trip and exact finite parameter round-trip are required.

## 7. Downstream console example (planned)

The following is conceptual T3 API usage; it is intentionally not compile-ready before T3.1–T3.3 define and implement the signatures. A consumer references TensorSpace packages and never copies the fit algorithm.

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
	return;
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
	return;
}
NumericResult<HarmonicModelSnapshot> restored = HarmonicModelJson.Deserialize(json.Value);
if (!restored.IsSuccess)
{
	Console.Error.WriteLine($"{restored.ErrorCode}: {restored.ErrorMessage}");
	return;
}

// 128 is outside the training range [0, observations.Count-1]; this is an
// explicit mathematical extrapolation, not a validated forecast.
NumericResult<HarmonicEvaluationResult> evaluated = new HarmonicModelEvaluator().EvaluateMany(
	restored.Value,
	[observations.Count - 1d, observations.Count],
	context,
	new HarmonicEvaluationOptions(ExtrapolationPolicy.AllowExtrapolation));
if (!evaluated.IsSuccess)
{
	Console.Error.WriteLine($"{evaluated.ErrorCode}: {evaluated.ErrorMessage}");
	return;
}

foreach (double value in evaluated.Value.Values)
{
	Console.WriteLine(value.ToString("R", CultureInfo.InvariantCulture) + " " + evaluated.Value.ValueUnit);
}
```

A real example must include a small analytic input array, show the model/value units, inspect fit warnings and evaluation errors, and clearly label the out-of-range value as extrapolation. Retaining `snapshot` in memory is valid without JSON; serialization is optional and adapter-owned.

## 8. Package boundary

The JSON schema is portable; the .NET adapter is optional. No JSON attributes or serializer-specific types belong on `HarmonicModelSnapshot` or Core data types. The adapter may use the .NET 10 BCL serializer internally, but its public methods expose TensorSpace results and strings/streams, not serializer nodes/options. Stream APIs, if added, must document ownership and cancellation. Database storage and remote transport are outside scope.