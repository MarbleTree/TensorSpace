# T6 Fourier Contracts — Proposed Public API (design only)

**Status:** T6.0 design. Nothing below is implemented, and no signature below is a published API. Signatures are proposals for independent review; they are written in the repository's established C# style so that review can be judged against the accepted Core contracts.

**Baseline:** `499e2dff34637386bdea82663d0871fe08fe6392`.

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
		Complex[] input,
		FourierNormalization normalization = FourierNormalization.Backward,
		NumericContext context = null);

	// Complex inverse: full N-point complex output.
	public NumericResult<FourierTransformResult> Inverse(
		Complex[] input,
		FourierNormalization normalization = FourierNormalization.Backward,
		NumericContext context = null);

	// Real-valued input, full complex output. No padding, no half-spectrum.
	public NumericResult<FourierTransformResult> ForwardReal(
		double[] real,
		FourierNormalization normalization = FourierNormalization.Backward,
		NumericContext context = null);
}
```

Notes for review:

- `context = null` resolves to `NumericContext.Default` inside the operation, matching how `NumericBudget.Default` is used elsewhere; alternatively the parameter may be required. **Open item for review (Q-10):** required `NumericContext` (explicit at every call site) versus defaulted. T1 requires it explicitly; the proposal is to **require it** for consistency with the accepted T1/T2/T5 call sites, and the default shown above is provisional.
- No `SampledSeries` overload is proposed (Q-5).
- No in-place variant is proposed. Inputs are never mutated (D-4/§4.6).
- No `Complex` sequence type other than `Complex[]` for input is proposed; results use `ImmutableArray<Complex>`.

## 4. Real reconstruction convenience

Separate operation (Q-3), because it carries a mathematical precondition the general inverse does not have:

```csharp
public sealed class FourierRealReconstructor
{
	public NumericResult<FourierRealReconstructionResult> Reconstruct(
		Complex[] input,
		FourierNormalization normalization = FourierNormalization.Backward,
		NumericContext context = null);
}
```

Contract:

- Requires `input[k] == conj(input[N − k mod N])` within tolerance, and requires the DC and Nyquist (when `N` is even) imaginary parts to be zero within tolerance.
- Tolerance is composed from `context.RelativeTolerance` and `context.AbsoluteTolerance` as `abs ≤ context.AbsoluteTolerance + context.RelativeTolerance · max(|re|, |im|)` per component; the composition rule is fixed in `T6-NUMERICAL-SPEC.md`.
- On violation: failure with code `fourier.conjugate_symmetry_violation`, and the message reports the first offending index and the largest observed residual.
- On success: the returned sequence is real (`ImmutableArray<double>`), and the result reports the **maximum observed symmetry residual** so the caller can see how well the precondition actually held.
- The operation does **not** symmetrize, average, or repair an asymmetric input. It rejects it.

## 5. Frequency-bin utilities

Pure, total, unit-free index arithmetic. No allocation, no failure path except invalid arguments.

```csharp
namespace TensorSpace.SignalProcessing.Fourier;

public readonly record struct FourierBinCoordinate(
	int Index,                  // original bin index, 0 <= Index < Length
	int SignedIndex,            // -floor((N-1)/2) .. floor(N/2)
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
	public NumericResult<FourierFrequencyAxis> ResolveFrequencyAxis(
		int length,
		double sampleInterval,
		string sampleIntervalUnit,
		FourierNormalization normalization,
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
public FourierNormalization Normalization;
public ImmutableArray<double> SignedCyclesPerSample;  // SignedIndex / Length
public ImmutableArray<double> Frequency;              // SignedCyclesPerSample * FrequencyResolution
public ImmutableArray<int> SignedIndex;
```

`FrequencyResolution` uses the same exponent-scaled computation as the accepted `SpectralFrequencyResolution.Calculate(length, interval)` so that a T6 axis and a T1 spectrum agree numerically for the same `N` and `ΔT`. **This is a reuse requirement, not a reimplementation.**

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
- `InverseShift`: `output[j] = input[(j + g) mod N]` with `g = ⌊N/2⌋`.

Properties that become test obligations:

- For even `N`, `h = g = N/2` and `Shift` is its own inverse.
- For odd `N`, `Shift ∘ InverseShift = InverseShift ∘ Shift = identity`.
- `Shift` places the signed-index order `−⌊N/2⌋ … ⌈N/2⌉−1` at positions `0 … N−1`.
- `Shift` is a bijection: multiset of elements is preserved exactly, element-for-element bitwise.

`FourierShiftResult` (sealed class): `Length`, `ImmutableArray<Complex> Coefficient`, `int ShiftAmount` (`h` or `g`).

## 7. Transform result type

```csharp
namespace TensorSpace.SignalProcessing.Fourier;

public sealed class FourierTransformResult
{
	public int Length { get; }
	public FourierNormalization Normalization { get; }
	public double ScaleFactor { get; }              // the factor actually applied
	public ImmutableArray<Complex> Coefficient { get; }   // exactly Length elements
	public FourierBackendPath BackendPath { get; }  // Radix2 | Bluestein
	public int InternalTransformLength { get; }     // N for Radix2, m for Bluestein
	public AlgorithmDescriptor Algorithm { get; }
}
```

```csharp
public enum FourierBackendPath
{
	Radix2 = 0,
	Bluestein = 1,
}
```

Rationale for exposing backend path and internal length: they are observable, machine-dependent facts (§4.4) that materially change the error and resource characteristics. Hiding them would let a caller assume radix-2 accuracy for a prime length.

`FourierRealReconstructionResult` (sealed class): `Length`, `Normalization`, `ScaleFactor`, `ImmutableArray<double> Value`, `double MaxSymmetryResidual`, `AlgorithmDescriptor`.

## 8. Error codes

New `static` code-holder class in the Fourier namespace, following the `SpectrumErrorCodes` pattern exactly (dotted, lower-case, prefixed):

```csharp
public static class FourierErrorCodes
{
	public const string EmptyInput              = "fourier.empty_input";
	public const string InvalidLength           = "fourier.invalid_length";
	public const string NonFiniteInput          = "fourier.non_finite_input";
	public const string NonFiniteOutput         = "fourier.non_finite_output";
	public const string ScaleNotRepresentable   = "fourier.scale_not_representable";
	public const string ConjugateSymmetryViolation = "fourier.conjugate_symmetry_violation";
	public const string RealPartNotRepresentable   = "fourier.real_part_not_representable";
	public const string FrequencyResolutionInvalid = "fourier.frequency_resolution_invalid";
	public const string CancellationRequested   = "fourier.cancellation_requested";
	public const string ResourceBudgetExceeded  = "fourier.resource_budget_exceeded";
	public const string TimeBudgetExceeded      = "fourier.time_budget_exceeded";
	public const string BackendUnavailable      = "fourier.backend_unavailable";
	public const string NumericalFailure        = "fourier.numerical_failure";
}
```

`fourier.backend_unavailable` is reserved for the pinned-provider decision (Q-1/D-1): if the pinned managed provider cannot be selected, the operation fails rather than silently using a different backend.

## 9. Warning codes

```csharp
public static class FourierWarningCodes
{
	public const string NonPowerOfTwoBackend = "fourier.non_power_of_two_backend";
	public const string InputCopyRequired    = "fourier.input_copy_required";
}
```

- `NonPowerOfTwoBackend` accompanies every successful Bluestein-path result: the transform used an internal length `m = CeilingToPowerOfTwo(2N − 1)`, larger temporaries, and additional rounding.
- `InputCopyRequired` is **not** proposed as a per-call warning (it is a permanent property, not a per-call event). It is listed here as **considered and rejected**; the property is documented in the contracts instead. Reviewers should confirm rejection.

## 10. Invariants (every one is a test obligation)

**I-1 Length.** `Coefficient.Length == Length == input.Length`. No padding, truncation, or half-spectrum anywhere.

**I-2 No input mutation.** After a successful or failed call, every element of the caller's input array is bitwise unchanged, including when the backend path mutates internally.

**I-3 Finite input required.** Any non-finite element (NaN, ±∞) in the input fails with `fourier.non_finite_input` before the backend is called. Empty input fails with `fourier.empty_input`. `Length == 1` is valid.

**I-4 Finite output required.** Any non-finite element in the output fails with `fourier.non_finite_output`. The backend is not trusted to stay finite for extreme-scale inputs.

**I-5 Normalization is explicit and reported.** `ScaleFactor` is the exact factor applied: `1`, `1/N`, `1/√N`, or `1`. The backend is always asked for the unscaled transform (D-2), so `ScaleFactor` is the only scaling applied.

**I-6 Sign convention.** Forward uses the negative exponent, inverse the positive exponent — identical to the accepted T1 convention. `Forward(x, None)` and `Inverse(x, None)` are the raw vendor transforms.

**I-7 Round trip.** `Inverse(Forward(x, Backward), Backward)` reproduces `x` within the documented tolerance; the tolerance is derived independently of production results (see `T6-TEST-PLAN.md`).

**I-8 Conjugate symmetry.** For real input, `Coefficient[k] ≈ conj(Coefficient[(N − k) mod N])` within tolerance, and DC and (even `N`) Nyquist imaginary parts are ≈ 0.

**I-9 Parseval.** `Σ |Coefficient|² == ScaleFactor² · N · Σ |input|²` within tolerance, for each normalization.

**I-10 Shift is a bijection.** `Shift` and `InverseShift` preserve elements bitwise and compose to the identity.

**I-11 Coordinate consistency.** For every `k`, `Resolve(k, N)` agrees with the T1 one-sided representation for `0 ≤ k ≤ N/2`: `FrequencyCyclesPerSample(T1) == |SignedIndex| / N` and the sign is positive in that range. T6's signed coordinates extend, and do not contradict, T1's.

**I-12 Frequency axis matches T1.** `ResolveFrequencyAxis(N, ΔT, unit, …).FrequencyResolution == SpectralFrequencyResolution.Calculate(N, ΔT)` for every valid `N`, `ΔT`.

**I-13 Determinism.** Fixed runtime, pinned provider, input, options ⇒ bitwise-identical output and identical failure classification.

**I-14 Cancellation is only observed at checkpoints.** No checkpoint exists inside the backend call; a request during one is honored at the next checkpoint after it.

**I-15 Atomic publication.** A result is constructed fully, then a final checkpoint precedes publication; a cancelled or deadline-exceeded operation publishes no partial result.

**I-16 Thread safety.** Concurrent calls on immutable inputs are value-deterministic and independent, subject to the documented shared vendor globals.

## 11. Algorithm descriptors

Following the accepted `AlgorithmDescriptor(id, version, capability, requiredSamplingAssumption, optionsSchemaVersion, outputSchemaVersion)` shape:

| Operation | `id` | `capability` | `requiredSamplingAssumption` |
|---|---|---|---|
| Complex forward / inverse | `fourier.transform` | `Transform` | `"none"` |
| Real-input forward | `fourier.real-forward` | `Transform` | `"none"` |
| Real reconstruction | `fourier.real-reconstruct` | `Transform` | `"none"` |
| Bin coordinate utilities | `fourier.bin-coordinate` | `Utility` | `"none"` |
| Frequency axis | `fourier.frequency-axis` | `Utility` | `"uniform-sample-interval"` |
| Shift / inverse shift | `fourier.shift` | `Utility` | `"none"` |

`"none"` is a literal, not an omission, because `AlgorithmDescriptor` requires a non-blank string. Reviewers should confirm the wording (Q-11). `optionsSchemaVersion` and `outputSchemaVersion` start at `"1"` for each new operation; no JSON schema is introduced or changed in T6.0.

## 12. Explicit non-API

T6 does **not** provide: frequency-component selection or masking, harmonic ranking, inverse-transform-from-partial-spectrum, chirp or window construction, padding/zero-padding, Bluestein or mixed-radix access, `SampledSeries` transforms, unit conversion, amplitude or PSD derivation (that remains T1's), peak detection (T1's), or any finance/interpretation type.
