# T6 Fourier Contracts — Proposed Public API (design only)

**Status:** T6.0-R1 design refinement. Nothing below is implemented, and no signature below is a published API. Signatures are proposals for independent review; they are written in the repository's established C# style so that review can be judged against the accepted Core contracts.

**Baseline:** `689c9a1257f8d29a86c92a114a55e34e71fc938f` (refining `499e2dff34637386bdea82663d0871fe08fe6392`).

---

## 1. Namespace

```
TensorSpace.SignalProcessing.Fourier
```

A sibling namespace of the existing `TensorSpace.SignalProcessing.Spectral`, `…Windows`, `…Preprocessing`, `…Analysis.*` and `…Harmonic*` namespaces, inside the **existing** `TensorSpace.SignalProcessing` assembly. No new project, package, or dependency.

`System.Numerics.Complex` is the element type (already used by `SpectralEstimator`).

## 2. Normalization enum

```csharp
namespace TensorSpace.SignalProcessing.Fourier;

public enum FourierNormalization
{
	Backward = 0,      // forward scale 1,     inverse scale 1/N     (default; numpy/scipy "backward")
	Forward = 1,       // forward scale 1/N,   inverse scale 1
	Orthonormal = 2,   // forward scale 1/√N,  inverse scale 1/√N
	None = 3,          // forward scale 1,     inverse scale 1
}
```

Rules, mirroring the accepted style in `SampledSeries`, `NumericContext` and `AlgorithmDescriptor`:

- The value is validated with the established `ValidateEnum` pattern (`Enum.IsDefined`), so an out-of-range integer cannot enter an operation.
- `Backward` is the default argument value so that the common round-trip case needs no argument, and so that `Inverse(Forward(x))` is the identity by default.
- The enum is **not** a bit flag and has no combinations.
- `DftScalingConvention` (in `…Spectral`) is **not** widened; it stays `{ UnnormalizedForward = 0 }`.

## 3. Transform service

```csharp
namespace TensorSpace.SignalProcessing.Fourier;

public sealed class FourierTransform
{
	// Complex forward: full N-point complex output.
	public NumericResult<FourierTransformResult> Forward(
		ReadOnlySpan<Complex> input,
		FourierNormalization normalization,
		NumericContext context);

	// Complex inverse: full N-point complex output.
	public NumericResult<FourierTransformResult> Inverse(
		ReadOnlySpan<Complex> input,
		FourierNormalization normalization,
		NumericContext context);

	// Real-valued input, full complex output. No padding, no half-spectrum.
	public NumericResult<FourierTransformResult> ForwardReal(
		ReadOnlySpan<double> real,
		FourierNormalization normalization,
		NumericContext context);
}
```

Notes for review:

- **Input representation (approved R1 decision).** `ReadOnlySpan<Complex>` / `ReadOnlySpan<double>` are the parameter types. `ImmutableArray<Complex>` and `Complex[]` both convert implicitly, so a caller holding an `ImmutableArray<Complex>` result passes it directly with **no caller-side array allocation** — the earlier `Complex[]` signature forced such callers to copy. Results remain `ImmutableArray<Complex>` (owned by the result, never a view).
- **Caller ownership and concurrent mutation (approved R1 decision).** A span is a view, so the engine cannot make the caller's buffer immutable. The contract is: the engine snapshots the input into a private buffer before any arithmetic, never retains the span, and never writes through it. Concurrent mutation of the caller's buffer during a call is therefore **outside** the contract and unspecified, exactly as it is for the accepted T1 `double[]` inputs; the guarantee the contract does make is that the **result** is unaffected by later mutation of the caller's buffer (test obligation I-2).
- **`NumericContext` is required (Q-10 resolved).** No default argument, matching the accepted T1/T2/T5 call sites. `NumericContext.Default` is passed explicitly by callers who want defaults.
- No `SampledSeries` overload is proposed (Q-5): a general complex transform is independent of a physical sampling interval.
- No in-place variant is proposed. Inputs are never mutated (D-4/§4.6).
- `normalization` has no default value in the R1 signature: the normalization changes the numerical contract of the result, so it is written at the call site. `FourierNormalization.Backward` remains the recommended value and is the value used by the T1 cross-check.

## 4. Real reconstruction convenience

Separate operation (Q-3), because it carries a mathematical precondition the general inverse does not have:

```csharp
public sealed class FourierRealReconstructor
{
	public NumericResult<FourierRealReconstructionResult> Reconstruct(
		ReadOnlySpan<Complex> input,
		FourierNormalization normalization,
		NumericContext context);
}
```

Contract (F06 — fully specified, no silent repair):

- **Precondition.** Pairwise conjugate symmetry `input[k] ≈ conj(input[(N − k) mod N])` for every `k`, plus self-paired checks: DC (`k = 0`) and, for even `N`, Nyquist (`k = N/2`) must each have imaginary part within tolerance of zero. Each pair is compared **once**, not twice: the loop runs over `k ≤ ⌊(N − 1)/2⌋` plus the self-paired cases, so the number of comparisons is `⌈N/2⌉`.
- **Comparison scale.** For a pair `(a, b)` the scale is `max(|a.re|, |a.im|, |b.re|, |b.im|)` — the maximum of all four components, so a pair of tiny values is not judged against a large partner, and a large pair is not judged only against its own imaginary part.
- **Overflow-safe comparison.** The residual and the tolerance bound are both formed in the exponent-scaled form used by the accepted contracts (`Math.ILogB`, `Math.ScaleB`, `TryMultiplyDivide`): `a − b` can overflow to `±Inf`, and `context.RelativeTolerance · scale` can overflow to `Inf`, so neither is formed naively. Acceptance is

```
absResidual ≤ context.AbsoluteTolerance + TryMultiplyDivide(context.RelativeTolerance, scale)
```

with the boundary **inclusive** (`residual == tolerance` passes) and a non-finite residual always a failure.
- **Reported diagnostics.** On success the result reports `MaxSymmetryResidual` (largest accepted pair residual, in the units of the input coefficients as scaled by `ScaleFactor`) and `MaxOutputImaginaryResidual` (largest imaginary part of the inverse-transform output). Both are `double`; when a residual is not representable it is reported as `+∞` with the failure code `fourier.scale_not_representable` rather than being clamped.
- **Post-inverse acceptance.** The returned `ImmutableArray<double>` is accepted only if every discarded imaginary part is within the residual contract derived in `T6-NUMERICAL-SPEC.md` §5 (`E_abs(N, x)` for the requested normalization). Violation fails with `fourier.real_part_not_representable` and publishes no partial result.
- **No repair.** The operation never symmetrizes, averages, reflects, or otherwise modifies an asymmetric input; it rejects it with `fourier.conjugate_symmetry_violation`, whose message reports the first offending index, the largest observed residual, and the tolerance used.
- **No silent discard.** Imaginary output that violates the approved residual contract is never dropped; the operation fails.
- **Independence.** The general complex `Inverse` carries none of these restrictions and is a separate operation.

## 5. Frequency-bin utilities

Pure, total, unit-free index arithmetic. No allocation, no failure path except invalid arguments.

```csharp
namespace TensorSpace.SignalProcessing.Fourier;

public readonly record struct FourierBinCoordinate(
	int Index,                  // original bin index, 0 <= Index < Length
	int SignedIndex,            // s(k): k <= floor((N-1)/2) ? k : k - N   (F04)
	double CyclesPerSample,     // SignedIndex / Length, in [-0.5, 0.5)
	bool IsDc,                  // Index == 0
	bool IsNyquist,             // N even && Index == N/2
	int ConjugatePartnerIndex); // (N - Index) mod N
```

```csharp
public sealed class FourierFrequencyUtility
{
	// Total: throws only for invalid arguments (Length < 1, Index out of range).
	public FourierBinCoordinate Resolve(int index, int length);

	// Signed coordinate only, for callers that need the number alone.
	public int SignedIndex(int index, int length);
	public int ConjugatePartnerIndex(int index, int length);

	// Predicate-style identification, total.
	public bool IsDcIndex(int index, int length);
	public bool IsNyquistIndex(int index, int length);

	// Physical frequency coordinates require explicit sampling information.
	// FourierNormalization is NOT an input: bin coordinates are properties of
	// the transform length and the sampling interval, not of a scaling convention (F03).
	public NumericResult<FourierFrequencyAxis> ResolveFrequencyAxis(
		int length,
		double sampleInterval,
		string sampleIntervalUnit,
		NumericContext context);
}
```

`FourierFrequencyAxis` (sealed class, get-only):

```csharp
public int Length;
public double SampleInterval;
public string SampleIntervalUnit;
public string FrequencyUnit;              // "cycles per {SampleIntervalUnit}"
public double FrequencyResolution;        // 1 / (Length * SampleInterval)
public ImmutableArray<int> SignedIndex;                      // s(k), F04 convention
public ImmutableArray<double> SignedCyclesPerSample;         // SignedIndex / Length, in [-0.5, 0.5)
public ImmutableArray<double> Frequency;                     // SignedCyclesPerSample * FrequencyResolution
```

There is **no** `Normalization` field (F03): the frequency axis is independent of the normalization applied to coefficients.

Numerical contract for the axis (F03):

- `FrequencyResolution` is computed by the accepted `SpectralFrequencyResolution.Calculate(length, interval)` — exponent-scaled, so it neither overflows nor underflows prematurely. **Reuse requirement, not reimplementation** (F14: the boundary test is an allow-list that names this single approved reuse).
- `Frequency[k] = SignedIndex[k] · FrequencyResolution` and `SignedCyclesPerSample[k] = (double)SignedIndex[k] / (double)Length`. Both products are formed with the exponent-scaled multiply so that a large signed index times a large resolution cannot silently produce `±Inf` before validation.
- **Finite output required.** Any non-finite `Frequency` element fails with `fourier.non_finite_output`; a `FrequencyResolution` that is not representable fails with `fourier.frequency_resolution_invalid`.
- **Overflow/underflow.** `Length · SampleInterval` can overflow (resolution then underflows toward zero) or underflow (resolution overflows); both are detected by the exponent-scaled computation and classified, never silently wrapped.
- **Signed-zero policy.** `Frequency[0]` is `+0.0` and `SignedCyclesPerSample[0]` is `+0.0`; no other coordinate is zero, so no negative zero appears on the axis.
- **Invalid-argument handling.** `sampleInterval` NaN, `±∞`, `0`, or negative fails with `fourier.invalid_sampling_interval` before allocation; a null, blank, or non-`string` unit fails with `fourier.invalid_sampling_interval`; a `length` argument below 1 fails with `fourier.invalid_length`; `length` above `MaxSupportedTransformLength` fails with `fourier.unsupported_length`. All argument rejections precede allocation, matching the accepted T1 rejection-before-allocation ordering.

Literal fixture (F03, independently specified): `length = 8`, `sampleInterval = 0.5` ⇒ `FrequencyResolution = 1 / (8 · 0.5) = 0.25`, `SignedIndex = 0, 1, 2, 3, -4, -3, -2, -1`, `SignedCyclesPerSample = 0, 0.125, 0.25, 0.375, -0.5, -0.375, -0.25, -0.125`, `Frequency = 0, 0.25, 0.5, 0.75, -1, -0.75, -0.5, -0.25`.

## 6. FFT shift and inverse shift

Exact index permutations; no arithmetic, no rounding, no tolerance.

```csharp
public sealed class FourierShift
{
	public NumericResult<FourierShiftResult> Shift(
		Complex[] input,
		NumericContext context = null);

	public NumericResult<FourierShiftResult> InverseShift(
		Complex[] input,
		NumericContext context = null);
}
```

Definitions (fixed, and the only definitions):

- `Shift`: `output[j] = input[(j + h) mod N]` with `h = ⌈N/2⌉`.
- `InverseShift`: `output[k] = input[(k − h) mod N]` with the **same** `h = ⌈N/2⌉`, i.e. the exact inverse permutation of `Shift` (F04). The previous draft used `g = ⌊N/2⌋` for the inverse; that is replaced by the explicit inverse-permutation definition, which is the only definition and removes the odd-`N` ambiguity.

Properties that become test obligations:

- For even `N`, `h = N/2` and `Shift` is its own inverse.
- For all `N`, `Shift ∘ InverseShift = InverseShift ∘ Shift = identity`.
- `Shift` places the signed-index order `−⌊N/2⌋ … ⌊(N − 1)/2⌋` at positions `0 … N − 1` (F04 convention).
- **Coordinates follow coefficients, not positions (F04).** The coefficient at output position `j` is original bin index `k = (j + h) mod N` and keeps `s(k)`. For `N = 8` (`h = 4`): positions `0…7` hold bins `4, 5, 6, 7, 0, 1, 2, 3` with signed coordinates `−4, −3, −2, −1, 0, 1, 2, 3`.
- `Shift` is a bijection: the multiset of elements is preserved exactly, element-for-element bitwise.
- Index arithmetic is overflow-safe: `j + h ≤ 2N − 2` can exceed `INT_MAX` for `N` near `2^30`, so the permutation uses the branch form `j ≥ N − h ? j − (N − h) : j + h` (see `T6-IMPLEMENTATION-PLAN.md` §4.3).

`FourierShiftResult` (sealed class): `Length`, `ImmutableArray<Complex> Coefficient`, `int ShiftAmount` (`h`), `ImmutableArray<int> SourceIndex` (`(j + h) mod N`, the mapping from shifted position to original bin index; `null` when the caller does not need it — see `T6-IMPLEMENTATION-PLAN.md` §5, which prices it).

## 7. Transform result type

```csharp
namespace TensorSpace.SignalProcessing.Fourier;

public sealed class FourierTransformResult
{
	public int Length { get; }
	public FourierDirection Direction { get; }        // Forward | Inverse (F13)
	public FourierNormalization Normalization { get; }
	public double ScaleFactor { get; }                // the binary64 factor actually applied (F05)
	public ImmutableArray<Complex> Coefficient { get; }   // exactly Length elements
	public FourierBackendPath BackendPath { get; }    // Radix2 | Bluestein
	public int InternalTransformLength { get; }       // N for Radix2, m for Bluestein
	public FourierBackendProvenance Backend { get; }  // canonical provenance (F12)
	public AlgorithmDescriptor Algorithm { get; }     // distinct id per direction (F13)
}
```

```csharp
public enum FourierDirection
{
	Forward = 0,
	Inverse = 1,
}

public enum FourierBackendPath
{
	Radix2 = 0,
	Bluestein = 1,
}
```

`FourierBackendProvenance` (sealed class, get-only; the single canonical provenance type used identically by architecture, contracts, diagnostics and implementation plan — F12): `ProviderName` (`"ManagedFourierTransformProvider"`), `ProviderSource` (`"private-instance"`), `DependencyVersion` (`"MathNet.Numerics 5.0.0"`), `ScalingRequested` (`"NoScaling"`), `BackendPath`, `InternalTransformLength`. No field exposes a mutable global; `ProviderSource` records that the instance is operation-owned, not `FourierTransformControl.Provider`.

Rationale for exposing backend path, internal length and provenance: they are observable, machine-dependent facts (§4.4) that materially change the error and resource characteristics. Hiding them would let a caller assume radix-2 accuracy for a prime length.

`FourierRealReconstructionResult` (sealed class): `Length`, `Direction` (`Forward` for `ForwardReal`, `Inverse` for `Reconstruct`), `Normalization`, `ScaleFactor`, `ImmutableArray<double> Value`, `double MaxSymmetryResidual`, `double MaxOutputImaginaryResidual`, `FourierBackendProvenance Backend`, `AlgorithmDescriptor`.

## 8. Error codes

New `static` code-holder class in the Fourier namespace, following the `SpectrumErrorCodes` pattern exactly (dotted, lower-case, prefixed):

```csharp
public static class FourierErrorCodes
{
	public const string EmptyInput              = "fourier.empty_input";
	public const string InvalidLength           = "fourier.invalid_length";
	public const string UnsupportedLength       = "fourier.unsupported_length";   // N > MaxSupportedTransformLength (F07)
	public const string NonFiniteInput          = "fourier.non_finite_input";
	public const string NonFiniteOutput         = "fourier.non_finite_output";
	public const string ScaleNotRepresentable   = "fourier.scale_not_representable";
	public const string ConjugateSymmetryViolation = "fourier.conjugate_symmetry_violation";
	public const string RealPartNotRepresentable   = "fourier.real_part_not_representable";
	public const string FrequencyResolutionInvalid = "fourier.frequency_resolution_invalid";
	public const string InvalidSamplingInterval    = "fourier.invalid_sampling_interval";
	public const string CancellationRequested   = "fourier.cancellation_requested";
	public const string ResourceBudgetExceeded  = "fourier.resource_budget_exceeded";
	public const string TimeBudgetExceeded      = "fourier.time_budget_exceeded";
	public const string BackendUnavailable      = "fourier.backend_unavailable";
	public const string NumericalFailure        = "fourier.numerical_failure";
}
```

`fourier.backend_unavailable` is reserved for the provider-isolation decision (F01): if the private `ManagedFourierTransformProvider` instance cannot be constructed or reports unavailable, the operation fails rather than falling back to the process-global provider selection.

`fourier.unsupported_length` is a **new** code (F07): lengths above `MaxSupportedTransformLength = 2^29 + 1` (see `T6-IMPLEMENTATION-PLAN.md` §4.3) are rejected in preflight, before allocation, because the Bluestein internal length `m = CeilingToPowerOfTwo(2N − 1)` would exceed a safe `int` array length.

The two sampling-related codes are disjoint and neither duplicates an existing T1 code (the accepted `SpectrumErrorCodes` set has no resolution code at all, so both are new to the `fourier.` prefix):

- `fourier.invalid_sampling_interval` — the **argument** is unusable: `sampleInterval` NaN, `±∞`, zero, or negative, or the unit string is null/blank. Rejected before allocation.
- `fourier.frequency_resolution_invalid` — the arguments are usable but the computed `FrequencyResolution = 1 / (N · ΔT)` is **not representable** (overflow or underflow of the exponent-scaled computation). Rejected after the resolution computation, before the axis arrays are built.

`fourier.scale_not_representable` remains reserved for the normalization and reconstruction diagnostics of F05/F06 and is not used on the frequency-axis path.

## 9. Warning codes

```csharp
public static class FourierWarningCodes
{
	public const string NormalizationUnderflow = "fourier.normalization_underflow";
}
```

- `NormalizationUnderflow` accompanies a successful result when the TensorSpace scaling pass flushed one or more nonzero coefficients to zero; the warning carries the element count (F05). It is the only routine warning proposed.
- **`fourier.non_power_of_two_backend` is dropped (approved R1 decision).** Bluestein dispatch is reported as **normal result metadata** — `BackendPath` and `InternalTransformLength` — not as a routine warning. Every Bluestein result would carry it, so it would be noise; the facts a caller needs are already in the result.
- `InputCopyRequired` remains **rejected**: it is a permanent property of the design, not a per-call event, and is documented in the contracts instead.

## 10. Invariants (every one is a test obligation)

**I-1 Length.** `Coefficient.Length == Length == input.Length`. No padding, truncation, or half-spectrum anywhere.

**I-2 No input mutation.** After a successful or failed call, every element of the caller's input array is bitwise unchanged, including when the backend path mutates internally.

**I-3 Finite input required.** Any non-finite element (NaN, ±∞) in the input fails with `fourier.non_finite_input` before the backend is called. Empty input fails with `fourier.empty_input`. `Length == 1` is valid.

**I-4 Finite output required.** Any non-finite element in the output fails with `fourier.non_finite_output`. The backend is not trusted to stay finite for extreme-scale inputs.

**I-5 Normalization is explicit and reported.** `ScaleFactor` is reported as the binary64 value actually computed and applied — `1.0`, `1.0 / (double)N`, `1.0 / Math.Sqrt((double)N)`, or `1.0` (F05). The claim is that the reported value equals the applied value bitwise, not that the value equals a mathematical `1/N` or `1/√N` exactly; the representability rules in `T6-NUMERICAL-SPEC.md` §2 govern that. The backend is always asked for the unscaled transform (D-2), so `ScaleFactor` is the only scaling applied.

**I-6 Sign convention.** Forward uses the negative exponent, inverse the positive exponent — identical to the accepted T1 convention. `Forward(x, None)` and `Inverse(x, None)` are the raw vendor transforms.

**I-7 Round trip.** `Inverse(Forward(x, Backward), Backward)` reproduces `x` within the documented tolerance; the tolerance is derived independently of production results (see `T6-TEST-PLAN.md`).

**I-8 Conjugate symmetry.** For real input, `Coefficient[k] ≈ conj(Coefficient[(N − k) mod N])` within tolerance, and DC and (even `N`) Nyquist imaginary parts are ≈ 0.

**I-9 Parseval.** `Σ |Coefficient|² == ScaleFactor² · N · Σ |input|²` within tolerance, for each normalization.

**I-10 Shift is a bijection.** `Shift` and `InverseShift` preserve elements bitwise and compose to the identity.

**I-11 Coordinate consistency with T1.** For every `k`, `Resolve(k, N).SignedIndex` uses the F04 convention (`s(k) = k` for `k ≤ ⌊(N − 1)/2⌋`, else `k − N`). The relation to the accepted T1 one-sided representation is `|SignedIndex| / N == T1.FrequencyCyclesPerSample` for `0 ≤ k ≤ N/2`, and the Nyquist bin maps as `|s(N/2)| / N == 0.5`. T6's signed coordinates extend, and do not contradict, T1's; T1 is not modified.

**I-12 Frequency axis matches T1.** `ResolveFrequencyAxis(N, ΔT, unit, context).FrequencyResolution == SpectralFrequencyResolution.Calculate(N, ΔT)` for every valid `N`, `ΔT`. This is the F14 allow-list boundary test: the only approved cross-namespace reuse in T6 is this call.

**I-13 Determinism.** Fixed runtime, pinned **private provider instance**, input, options ⇒ bitwise-identical output and identical failure classification. No cross-platform, cross-runtime, or cross-provider bitwise equality is promised.

**I-14 Cancellation is only observed at checkpoints.** No checkpoint exists inside the backend call; a request during one is honored at the next checkpoint after it.

**I-15 Atomic publication.** A result is constructed fully, then a final checkpoint precedes publication; a cancelled or deadline-exceeded operation publishes no partial result.

**I-16 Thread safety.** Concurrent calls on immutable inputs are value-deterministic and independent, subject to the documented shared vendor globals (`MathNet.Numerics.Threading.CommonParallel` scheduling only; the Fourier provider global is not read — see I-17).

**I-17 Provider isolation (F01).** No T6 code path reads or writes `FourierTransformControl.Provider`, calls `FourierTransformControl.UseManaged()`, `UseBest()`, `UseDefault()`, or `UseNativeMKL()`, or calls `Fourier.Forward`/`Fourier.Backward`. Each operation uses its own `ManagedFourierTransformProvider` instance. A test sets the global provider to a different value before a T6 call and asserts the T6 result is unchanged and `Backend.ProviderSource == "private-instance"`.

## 11. Algorithm descriptors

Following the accepted `AlgorithmDescriptor(id, version, capability, requiredSamplingAssumption, optionsSchemaVersion, outputSchemaVersion)` shape (F13: forward and inverse are **distinct** descriptors carrying direction):

| Operation | `id` | `capability` | `requiredSamplingAssumption` |
|---|---|---|---|
| Complex forward | `fourier.forward` | `Transform` | `"none"` |
| Complex inverse | `fourier.inverse` | `Transform` | `"none"` |
| Real-input forward | `fourier.real-forward` | `Transform` | `"none"` |
| Real reconstruction | `fourier.real-reconstruct` | `Transform` | `"none"` |
| Bin coordinate utilities | `fourier.bin-coordinate` | `Utility` | `"none"` |
| Frequency axis | `fourier.frequency-axis` | `Utility` | `"uniform-sample-interval"` |
| Shift | `fourier.shift` | `Utility` | `"none"` |
| Inverse shift | `fourier.inverse-shift` | `Utility` | `"none"` |

Direction is also carried as explicit result metadata (`FourierDirection`), so a consumer can branch on it without parsing the descriptor id (F13).

`"none"` is a literal, not an omission, because `AlgorithmDescriptor` requires a non-blank string (approved R1 decision: sampling-independent descriptor wording may use `"none"`). `optionsSchemaVersion` and `outputSchemaVersion` start at `"1"` for each new operation, following the existing TensorSpace descriptor id and schema-version conventions; no JSON schema is introduced or changed in T6.0.

## 12. Explicit non-API

T6 does **not** provide: frequency-component selection or masking, harmonic ranking, inverse-transform-from-partial-spectrum, chirp or window construction, padding/zero-padding, Bluestein or mixed-radix access, `SampledSeries` transforms, unit conversion, amplitude or PSD derivation (that remains T1's), peak detection (T1's), or any finance/interpretation type.
