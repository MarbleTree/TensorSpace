# T6 Fourier Contracts — Public API

**Status:** the **T6.1 subset is implemented** (`FourierNormalization`, complex `Forward`/`Inverse`, `FourierTransformResult`, direction/backend-path enums, provenance, descriptors, error and warning codes, resource preflight, checkpoints, internal backend adapter) and the **T6.2 subset is implemented including the reviewer-approved T6.2-R1 refinements** (`FourierBinCoordinate`, `FourierFrequencyUtility`, `FourierFrequencyAxis`, `FourierShift`, `FourierShiftResult`, `FourierShiftDirection`, the four utility descriptors, the frequency-axis error codes `fourier.frequency_resolution_invalid` and `fourier.invalid_sampling_interval`, and the shift codes `fourier.empty_input`/`fourier.non_finite_input` as producers). **`ForwardReal` and `FourierRealReconstructor` are now implemented in T6.3** (see `T6.3-VALIDATION.md`); the T6.3 implementation is proposed and not yet independently accepted. See §13 for the implementation record and §12 for the T6.2 validation evidence.

**Baseline:** `d4d84a195bc415e8ec0d87155f36f368efe69632` (refining `499e2dff34637386bdea82663d0871fe08fe6392`; R1 baseline `689c9a1257f8d29a86c92a114a55e34e71fc938f`). **T6.1 implementation baseline:** `e193613999024015c088989c3e7e089c84dead68`.

---

## 1. Namespace

```
TensorSpace.SignalProcessing.FourierTransforms
```

A sibling namespace of the existing `TensorSpace.SignalProcessing.Spectral`, `…Windows`, `…Preprocessing`, `…Analysis.*` and `…Harmonic*` namespaces, inside the **existing** `TensorSpace.SignalProcessing` assembly. No new project, package, or dependency.

**Namespace rename (F30, found during T6.1 implementation).** The T6.0-R2 design specified `TensorSpace.SignalProcessing.Fourier`. That name is rejected: inside `TensorSpace.SignalProcessing.Spectral`, an enclosing scope already declares a namespace member called `Fourier`, so the T1 call site `SpectralEstimator.cs` line 162 `Fourier.Forward(transform, FourierOptions.NoScaling)` resolves to the T6 namespace instead of MathNet's `Fourier` class (`error CS0234: 'Forward' does not exist on 'TensorSpace.SignalProcessing.Fourier'`). T1 must not be modified, so the T6 namespace is renamed `FourierTransforms`, which resolves the collision without touching T1. Verified: with the original name the Release build fails; with the renamed namespace the build is clean at zero warnings and zero errors. Every occurrence of the namespace in this design set is updated here.

`System.Numerics.Complex` is the element type (already used by `SpectralEstimator`).

## 2. Normalization enum

```csharp
namespace TensorSpace.SignalProcessing.FourierTransforms;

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
namespace TensorSpace.SignalProcessing.FourierTransforms;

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

- **Implemented T6.1 surface.** `Forward` and `Inverse` are implemented exactly as above, plus `public const int MaxSupportedTransformLength = 1 << 29` (an implicitly static public constant) and a `public FourierTransform()` construction. `ForwardReal` is implemented in **T6.3** (not in T6.1) with the signature above, together with `public AlgorithmDescriptor RealForwardAlgorithmDescriptor`.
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

Contract (F06, corrected by F20 — fully specified, no silent repair):

- **Precondition: pairwise conjugate symmetry.** `input[k] ≈ conj(input[(N − k) mod N])` for every `k`, plus self-paired checks: DC (`k = 0`) and, for even `N`, Nyquist (`k = N/2`) must each have imaginary part within tolerance of zero. Each pair is compared **once**, so the number of unique comparisons, self-paired bins included, is

```
floor(N/2) + 1
```

  For `N = 7`: three ordinary pairs `(1,6), (2,5), (3,4)` plus the self-paired DC bin — **four** comparisons. For `N = 8`: three ordinary pairs `(1,7), (2,6), (3,5)` plus the two self-paired bins DC (`k = 0`) and Nyquist (`k = 4`) — **five** comparisons. For `N = 1`: one self-paired bin, the DC bin, and **no** Nyquist bin (`N/2 = 0.5` is not a bin index and `N` is odd) — **one** comparison. The earlier `⌈N/2⌉` count is replaced (F20).
- **Comparison scale and residual norm.** For an ordinary pair the residual is the complex difference `r = a − conj(b)` with `a = input[k]`, `b = input[(N − k) mod N]`, and the scale is the maximum of the four component magnitudes `max(|a.re|, |a.im|, |b.re|, |b.im|)` — no squaring, no Euclidean norm, so no intermediate can overflow. For a self-paired bin the residual is `|input[k].im|` and the scale is `max(|input[k].re|, |input[k].im|)`.
- **Superseded comparison (F28, corrected at T6.3.0).** The exponent-only form drafted here is
  **rejected and must not be implemented**; it is retained only as a record of the decision:

```
AcceptPair(a, b, absTol, relTol):        (SUPERSEDED - exponent-only, F28)
    r      = a - conj(b)                                (complex; may be non-finite)
    if r.re or r.im is NaN or infinite -> FAIL            (nonrepresentable residual)
    scale  = max(|a.re|, |a.im|, |b.re|, |b.im|)
    eResid = max(ILogB(|r.re|), ILogB(|r.im|))          (-inf for an exact zero residual)
    bound  = AddChecked(absTol, TryMultiplyDivide(relTol, scale))
    ACCEPT iff eResid <= ILogB(bound)                   (inclusive boundary)
```

  Comparing binary **exponents** discards the significand: any residual in `[bound, 2*bound)`
  accepts, so unequal values that share a binary exponent are accepted as equal. Six of the 32
  pair and self-paired fixtures in `scripts/t6-3-0-conjugate-symmetry-reference-output.txt`
  (B2, B3, B4, P3, CR2, PY2) are decided wrongly by this rule against the replacement contract
  and against exact rational arithmetic.

- **Replacement conjugate-symmetry acceptance contract (F28 resolution, proposed at T6.3.0).**
  The decision keeps the residual significand and compares in binary64; full derivation, lemmas
  and fixtures are in `T6.3.0-NUMERICAL-REFINEMENT.md` sections 2-5:

```
ValidateTolerances(absTol, relTol):
    reject NaN, +/-Inf, and negative values before any loop        (accepted rule)

AcceptPair(a, b, absTol, relTol) -> {decision, rho, sigma, tau}:
    dr = a.re - b.re ; di = a.im + b.im
    if dr or di is not finite          -> FAIL nonrepresentable residual
    rho = ComplexNorm(dr, di)
    if rho is not finite               -> FAIL nonrepresentable residual
    sigma = max(|a.re|, |a.im|, |b.re|, |b.im|)
    term = relTol * sigma
    tau  = absTol + term
    if tau is not finite               -> FAIL nonrepresentable tolerance
    return (rho <= tau)                                           (inclusive)

AcceptSelfPaired(re, im, absTol, relTol) -> {decision, rho, sigma, tau}:
    rho = |im|
    sigma = max(|re|, |im|)
    tau = absTol + relTol * sigma
    if tau is not finite               -> FAIL nonrepresentable tolerance
    return (rho <= tau)
```

  `dr` and `di` are **ordinary rounded binary64 operations** - one IEEE subtraction and one
  IEEE addition. Nothing claims they are exact: Sterbenz's lemma is conditional (`y/2 <= x <= 2y`
  for `x >= y > 0`) and the operands of a conjugate-pair residual do not satisfy that hypothesis.
  Of the reference counterexamples, `3.0 - 2^-52 = 3.0` **is** rounded (the exact difference lies
  strictly between adjacent binary64 values spaced `2^-51` near 3), while `1.0 - 2^-53 = 0x1.fffffffffffffp-1`
  is **exact** (the value immediately below 1, whose spacing there is `2^-53`); Sterbenz covers
  neither pair, so the second exactness is established directly (fixture `CR1` makes the
  consequence of the first case observable in the decision). `ComplexNorm` is the accepted overflow-safe scaled
  2-norm of section 8 (`larger * sqrt(1 + (smaller/larger)^2)`), never `sqrt(dr^2 + di^2)`; no
  intermediate can overflow, and the only overflow risk is the final multiplication, which rounds
  `+Infinity` only at or above `2^1024 - 2^970` - half an ULP above `DBL_MAX`, with equality
  rounding to `+Infinity`. A `rho` of `+Infinity` - from a non-finite component or from two finite
  components whose norm overflows (fixture `NO1`, `dr = di = 1.3e308`) - is a nonrepresentable
  residual failure with the operands reported. The tolerance product **is** materialized in
  binary64, so an overflowing tolerance is observable and reportable; `Math.ILogB`, `Math.ScaleB`
  and `TryMultiplyDivide` are not used by the decision. Failure precedence is fixed: a non-finite
  residual component is reported before a non-finite tolerance is ever considered. A non-finite
  `tau` fails with the operands (`absTol`, `relTol`, `sigma`) reported in the diagnostic rather
  than a fabricated `+Infinity` bound. The boundary is inclusive: `rho == tau` accepts. For a
  self-paired bin the residual is the single imaginary component, so `relTol >= 1` makes the
  relative term vacuous and only `absTol` is meaningful there.
- **Reported diagnostics, with units (F20).** On success the result reports two residuals in **different** units, and they are never conflated:
  * `MaxSymmetryResidual` — the largest accepted pair residual, in **original input coefficient units** (the units in which the caller supplied `input`). It is **not** scaled by the inverse normalization factor.
  * `MaxOutputImaginaryResidual` — the largest absolute imaginary part of the inverse-transform output, in **normalized inverse-output units** (after `ScaleFactor` has been applied).
- **Four separate concerns, kept separate (F20).**
  1. **Input conjugate-symmetry acceptance** — the pairwise test above, in input units, against the caller-supplied `context.AbsoluteTolerance` / `context.RelativeTolerance`.
  2. **Genuine imaginary content arising from approximate symmetry** — an input that is symmetric only within tolerance contributes real imaginary content to the inverse output. That content is *not* numerical error and is **not** bounded by the transform error model.
  3. **Numerical inverse-transform error** — the model bound `E_abs(N, x, α)` of `T6-NUMERICAL-SPEC.md` §5.
  4. **Output imaginary-residual acceptance** — a separately documented threshold in normalized inverse-output units, `E_imag = E_abs(N, x, α_i)`, with an **inclusive** boundary (`residual ≤ E_imag` passes). `E_imag` is evaluated in the overflow-safe order `((C₁·u)·L)·(|α_i|·N)·M` (F97), with `M` the **maximum complex modulus** of the input spectrum under the accepted F35 convention, not the maximum of the individual components; that ordering keeps `E_imag` finite for every finite `M` because `2⁻⁴⁷·31·2²⁹·(1+u) < 1`. A zero `M` gives a zero threshold that requires exactly-zero imaginary parts; a subnormal threshold is compared as an ordinary binary64 value; a non-finite `E_imag` (reachable only through a non-finite `M`) is a nonrepresentable output threshold that **fails** with the operands reported and publishes nothing. Because concern 2 exists, approximate input symmetry does **not** guarantee that the output imaginary part contains only numerical error; `E_imag` is stated as its own acceptance criterion rather than derived from concern 1. Full derivation and fixtures `E1`-`E8` are in `T6.3.0-NUMERICAL-REFINEMENT.md` sections 3.2 and 5.10.
- **Post-inverse acceptance.** The returned `ImmutableArray<double>` is published only if every output imaginary part satisfies concern 4. Violation fails with `fourier.real_part_not_representable` and publishes no partial result.
- **Nonrepresentable diagnostics (F20, consistent with `NumericResult` failure semantics).** A non-finite residual, or a tolerance bound that overflows, is a **failure**: the operation returns the failure `NumericResult` (`fourier.conjugate_symmetry_violation` for a symmetry failure, `fourier.real_part_not_representable` for an output-residual failure). No `+∞` diagnostic is smuggled into a success object.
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
public ImmutableArray<double> Frequency;                     // SignedIndex * FrequencyResolution
```

There is **no** `Normalization` field (F03): the frequency axis is independent of the normalization applied to coefficients.

Numerical contract for the axis (F03):

- `FrequencyResolution` is computed by the accepted `SpectralFrequencyResolution.Calculate(length, interval)` — exponent-scaled, so it neither overflows nor underflows prematurely. **Reuse requirement, not reimplementation** (F14: the boundary test is an allow-list that names this single approved reuse). The helper is used **unchanged** in T6.2-R1 (F43).
- `Frequency[k] = (double)SignedIndex[k] * FrequencyResolution` (an **ordinary binary64 multiply**, F43) and `SignedCyclesPerSample[k] = (double)SignedIndex[k] / (double)Length`. Every supported signed index converts to `double` exactly (`|s(k)| <= 2^28 < 2^53`), so the physical coordinate contract is exactly the binary64 product of the signed index and the stored binary64 resolution. No exponent-scaled product helper exists and none is claimed; no correctly-rounded evaluation of the whole mathematical expression `s/(N·ΔT)` is claimed, because the resolution is itself already rounded.
- **Finite output required.** Any non-finite `Frequency` element fails with `fourier.non_finite_output`, naming the **first offending bin** in the message; a `FrequencyResolution` that is not finite and positive fails with `fourier.frequency_resolution_invalid` before the coordinate loop. No partial axis is published, and no coordinate is clamped, saturated or substituted.
- **Overflow/underflow.** `Length · SampleInterval` can overflow (resolution then underflows toward zero) or underflow (resolution overflows); both are detected by the accepted T1 computation and classified, never silently wrapped. A **nonzero coordinate cannot underflow to zero** (F43): for nonzero integer `s` and finite positive representable `df`, `abs(s * df) >= df > 0`, so a subnormal resolution is accepted and yields genuine nonzero coordinates.
- **Signed-zero policy.** `Frequency[0]` is `+0.0` and `SignedCyclesPerSample[0]` is `+0.0`; no other coordinate is zero, so no negative zero appears on the axis.
- **Invalid-argument handling.** `sampleInterval` NaN, `±∞`, `0`, or negative fails with `fourier.invalid_sampling_interval` before allocation; a null, blank, or non-`string` unit fails with `fourier.invalid_sampling_interval`; a `length` argument below 1 fails with `fourier.invalid_length`; `length` above `MaxSupportedTransformLength` fails with `fourier.unsupported_length`. All argument rejections precede allocation, matching the accepted T1 rejection-before-allocation ordering.

Literal fixtures (F03, F17, independently specified):

```
length = 8 , sampleInterval = 0.5
  FrequencyResolution   = 1 / (8 · 0.5) = 0.25
  SignedIndex           = 0, 1, 2, 3, -4, -3, -2, -1
  SignedCyclesPerSample = 0, 0.125, 0.25, 0.375, -0.5, -0.375, -0.25, -0.125
  Frequency             = 0, 0.25, 0.5, 0.75, -1, -0.75, -0.5, -0.25

length = 4 , sampleInterval = 0.25
  FrequencyResolution   = 1 / (4 · 0.25) = 1
  SignedIndex           = 0, 1, -2, -1
  SignedCyclesPerSample = 0, 0.25, -0.5, -0.25
  Frequency             = 0, 1, -2, -1

length = 6 , sampleInterval = 2
  FrequencyResolution   = 1/12   (not exactly representable; asserted by tolerance)
  SignedIndex           = 0, 1, 2, -3, -2, -1
  SignedCyclesPerSample = 0, 1/6, 1/3, -1/2, -1/3, -1/6   (only 0 and -1/2 exact)
  Frequency             = 0, 1/12, 1/6, -1/4, -1/6, -1/12 (only 0 and -1/4 exact)
```

The `length = 4` axis carries **negative** Nyquist (`-2`); the earlier draft's `0, 1, 2, -3` was a positive-Nyquist mis-mapping and is removed (F17). The `length = 6` fixture is corrected in the same review pass: `s(3) = 3 − 6 = −3`, so the signed indices are `0, 1, 2, -3, -2, -1` (F17).

## 6. FFT shift and inverse shift

Exact index permutations; no arithmetic, no rounding, no tolerance.

```csharp
public sealed class FourierShift
{
	public NumericResult<FourierShiftResult> Shift(
		ReadOnlySpan<Complex> input,
		NumericContext context);

	public NumericResult<FourierShiftResult> InverseShift(
		ReadOnlySpan<Complex> input,
		NumericContext context);
}
```

**F44 (reviewer-approved API refinement).** Both operations take a read-only view and a **required** context, matching the T6.1 `Forward`/`Inverse`/`Shift`-family shape; the array-only signatures and the optional-context behaviour are removed. A `ReadOnlySpan<Complex>` has no distinct null state, so the only argument rejections are a null `context` (`ArgumentNullException`, before any work) and an empty view (`fourier.empty_input`, without reading any element). The operation never writes the caller's elements; the caller must not mutate the viewed elements concurrently with execution. `ImmutableArray<Complex>.AsSpan()` composes directly with T6.1 coefficients, with no caller-side full-array allocation.

Definitions (fixed, and the only definitions):

- `Shift`: `output[j] = input[(j + h) mod N]` with `h = ⌈N/2⌉`.
- `InverseShift`: `output[k] = input[(k − h) mod N]` with the **same** `h = ⌈N/2⌉`, i.e. the exact inverse permutation of `Shift` (F04). The previous draft used `g = ⌊N/2⌋` for the inverse; that is replaced by the explicit inverse-permutation definition, which is the only definition and removes the odd-`N` ambiguity.

**Allocation-free index mapping (F22).** The mapping between shifted positions and original bin indices is exposed as two total utilities on `FourierFrequencyUtility`, not as an allocated array:

```csharp
// in FourierFrequencyUtility — pure, no allocation, total for length >= 1
public int OriginalIndexAtShiftedPosition(int shiftedPosition, int length);   // (j + h) mod N
public int ShiftedPositionOfOriginalIndex(int originalIndex, int length);    // (k − h) mod N
```

Both are exact inverses of each other for odd and even `N`, and both use overflow-safe branch arithmetic:

```
OriginalIndexAtShiftedPosition :  j ≥ N − h ? j − (N − h) : j + h
ShiftedPositionOfOriginalIndex :  k ≥ h     ? k − h       : k + (N − h)
```

With the adopted `MaxSupportedTransformLength = 2²⁹` (F18) the branch form below never overflows, and it stays total independently of that limit; the limit itself is retained as an **approved Fourier API consistency policy** (every Fourier operation accepts the same domain, matching T6.1's Bluestein guard), not as a bound required by this scalar arithmetic (F48 removes the earlier integer-overflow justification).

**F47 (shared implementation).** Both mappings live in one internal static helper, `FourierShiftCoordinates`, which `FourierFrequencyUtility`'s public scalar utilities delegate to and `FourierShift`'s permutation calls directly. The public scalar API surface is unchanged and no new public API is introduced; independent literal permutation fixtures still pin both operations.

**The nullable `ImmutableArray<int> SourceIndex` contract is removed (F22).** An optional allocated mapping whose absence was represented by `null` was ambiguous and priced inconsistently; it is replaced by the two utilities above. A caller that wants a materialized table builds one itself, and its cost (`4·N` bytes plus `N` work) is outside the engine's inventory.

Properties that become test obligations:

- For even `N`, `h = N/2` and `Shift` is its own inverse.
- For all `N`, `Shift ∘ InverseShift = InverseShift ∘ Shift = identity`.
- `Shift` places the signed-index order `−⌊N/2⌋ … ⌊(N − 1)/2⌋` at positions `0 … N − 1` (F04 convention).
- **Coordinates follow coefficients, not positions (F04).** The coefficient at output position `j` is original bin index `k = (j + h) mod N` and keeps `s(k)`. For `N = 8` (`h = 4`): positions `0…7` hold bins `4, 5, 6, 7, 0, 1, 2, 3` with signed coordinates `−4, −3, −2, −1, 0, 1, 2, 3`.
- `Shift` is a bijection: the multiset of elements is preserved exactly, element-for-element bitwise.
- Index arithmetic is overflow-safe as described above; under the adopted length limit no `int` overflow is reachable, and the branch form keeps the utilities total independently of that limit (F22).

`FourierShiftResult` (sealed class, internal constructor): `Length`, `FourierShiftDirection Direction` (F42), `ImmutableArray<Complex> Coefficient`, `int ShiftAmount` — the **applied source-index offset for that direction**, `⌈N/2⌉` for `Shift` and `⌊N/2⌋` for `InverseShift`. There is **no** `SourceIndex` field (F22); position-to-bin mapping is obtained from the two utilities above. The constructor validates the direction, a positive supported length, the applied offset for that direction and the coefficient count.

## 7. Transform result type

```csharp
namespace TensorSpace.SignalProcessing.FourierTransforms;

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

Constructor accessibility (F33, T6.1-R1; strengthened by F39 in the T6.1 closure): the *type* and every consumer-facing property above stay `public` and immutable; only the **constructor** is `internal`. `FourierTransformResult` and `FourierBackendProvenance` are therefore obtainable only from `FourierTransform.Forward`/`Inverse`, so a caller cannot assemble an inconsistent result (mismatched direction/normalization/scale factor, unsupported length, non-finite coefficients, wrong backend path). The constructor still performs only O(1) invariant checks — the supported length, the expected backend path and the expected internal transform length are validated by calling the same `FourierTransformPlan.Create(length)` helper the operation uses, so an inconsistent `BackendPath`/`InternalTransformLength` pair is rejected against the planned values rather than against ad-hoc rules; the direction/normalization pairing, the scale factor, the complete algorithm-descriptor metadata (`Version`, `Id`, `Capability`, `RequiredSamplingAssumption`, `OptionsSchemaVersion`, `OutputSchemaVersion`) and coefficient finiteness are all established by the existing production output-validation pass, and no additional O(N) validation pass is introduced to duplicate it. Literal counterexamples are asserted: `N = 3` with `Radix2`/internal 3, `N = 5` with `Bluestein`/internal 8, and `N = 8` with `Bluestein`/internal 16. Contract tests assert the resulting accessibility and invariant behaviour, and assert the offending argument name in each rejection message.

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

`FourierBackendProvenance` (sealed class, get-only; the single canonical provenance type used identically by architecture, contracts, diagnostics and implementation plan — F12): `ProviderName` (`"ManagedFourierTransformProvider"`), `ProviderSource` (`"private-instance"`), `DependencyVersion` (`"MathNet.Numerics 5.0.0"`), `ScalingRequested` (`"NoScaling"`), `BackendPath`, `InternalTransformLength`. No field exposes a mutable global; `ProviderSource` records that the provider **instance** is a private one held by the `FourierTransform` service (service-owned, constructed once per service and never read from or written to `FourierTransformControl.Provider`), while the **working buffer** is operation-owned — a fresh private copy of the caller's input allocated per call. `FourierBackendProvenance` itself is also constructed through an `internal` constructor only (F33).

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

`fourier.backend_unavailable` is **reserved and is not produced by any T6.1 code path**: the private `ManagedFourierTransformProvider` instance is constructed once per `FourierTransform` service and MathNet's managed provider reports no availability state, so there is nothing to query at call time. The code exists so that a future backend that *can* be unavailable fails with a dedicated code rather than falling back to the process-global provider selection (F01). T6.1 asserts the code is declared but never emitted.

`fourier.unsupported_length` is a **new** code (F07, limit corrected by F18): lengths above `MaxSupportedTransformLength = 2²⁹ = 536_870_912` (see `T6-IMPLEMENTATION-PLAN.md` §4.3) are rejected in preflight, before allocation, because the Bluestein internal length `m = CeilingToPowerOfTwo(2N − 1)` would exceed the vendor's `2³⁰` guard in `MathNet.Numerics.Euclid`. The earlier `2^29 + 1` was off by one and is removed.

The two sampling-related codes are disjoint and neither duplicates an existing T1 code (the accepted `SpectrumErrorCodes` set has no resolution code at all, so both are new to the `fourier.` prefix):

- `fourier.invalid_sampling_interval` — the **argument** is unusable: `sampleInterval` NaN, `±∞`, zero, or negative, or the unit string is null/blank. Rejected before allocation.
- `fourier.frequency_resolution_invalid` — the arguments are usable but the computed `FrequencyResolution = 1 / (N · ΔT)` is **not representable** (overflow or underflow of the exponent-scaled computation). Rejected after the resolution computation, before the axis arrays are built.

`fourier.scale_not_representable` remains reserved for the **normalization** path (F05) and for a scale factor that is not representable; the reconstruction path's nonrepresentable diagnostics use `fourier.conjugate_symmetry_violation` and `fourier.real_part_not_representable` instead (F20), and it is not used on the frequency-axis path.

## 9. Warning codes

```csharp
public static class FourierWarningCodes
{
	public const string NormalizationUnderflow = "fourier.normalization_underflow";
}
```

- `NormalizationUnderflow` accompanies a successful result when the TensorSpace scaling pass flushed one or more nonzero coefficients to zero; the element count is carried **in the warning message text** (`The normalization scaling pass flushed {n} nonzero coefficient(s) to zero.`) — there is no typed diagnostic field for it, and the public diagnostics API is not expanded (F37). It is the only routine warning proposed.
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

## 13. T6.2 implementation record

Implemented at commit `046f748fc2e22958239768aa24bfa62560e408fd` from the accepted T6.1 closure baseline `a29f1f7c0c826d608e79664a96a8175a2b046f9a`, with the full evidence record in `T6.2-VALIDATION.md`. The approved signatures above are implemented exactly; no alternative or duplicate public API was introduced.

Contract refinements made during implementation (each reported rather than silently absorbed):

1. **Supported-length rejection in the scalar utilities.** `ValidateIndexAndLength` additionally rejects `length > FourierTransform.MaxSupportedTransformLength` (`2^29`) with `ArgumentOutOfRangeException`. The drafted contract only required `length >= 1`; the bound is retained as an **approved Fourier API consistency policy** so the scalar utilities accept exactly the lengths the transform path accepts, reusing the limit T6.1 already publishes and introducing no new policy constant. It is **not** an integer-overflow guard: for `0 <= index < length <= 2^29` the forms `index - length` and `length - index` are total, and the branch-form index mappings are overflow-safe independently of the limit (F22). The earlier integer-overflow justification was incorrect and is removed (F48).
2. **Finite resolution with a non-representable coordinate.** The accepted text requires "representable positive frequency resolution" and "representability of the published physical frequency coordinates" but names no code for the intermediate case. Adopted rule: `fourier.non_finite_output` naming the first offending bin, publication suppressed atomically (no partial axis). No coordinate is clamped, saturated or substituted.
3. **`FourierShiftResult.ShiftAmount` reported `ceil(N/2)` for both directions**, as the original contract's `int ShiftAmount` (`h`) wording specified; for odd lengths the inverse permutation's own offset is `h - 1`, so exact mapping came from the two coordinate utilities, not from `ShiftAmount`. **Resolved in T6.2-R1 (F42, reviewer-approved refinement):** `ShiftAmount` is now the applied source-index offset for the operation's direction and `FourierShiftDirection` distinguishes the directions - see §13.2 below.

4. **Descriptor access is via service accessors** (`FourierFrequencyUtility.BinCoordinateAlgorithmDescriptor`, `FrequencyAxisAlgorithmDescriptor`, `FourierShift.ShiftAlgorithmDescriptor`, `InverseShiftAlgorithmDescriptor`); the approved result types carry no descriptor field and none was added.
5. **Endpoint invariants in the axis constructor** were corrected during implementation to the actual signed convention: `SignedIndex[0] == 0`, `SignedIndex[N-1] == -1` (`0` for `N = 1`), and the most-negative coordinate at bin `N/2` (even, value `-N/2`) or bin `(N+1)/2` (odd, value `-(N-1)/2`).

### 13.2 T6.2-R1 reviewer-approved refinements

Recorded against the T6.2 baseline `1c7bad0d749e96940654da8f53c6c910ed3275d5`, independently verified by hosted workflow **#78** (run ID `49063003195`, Windows job `150918770394`, Ubuntu job `150918770050`, **773/773** on both platforms, zero failures/skips/warnings/errors, three `1.0.0` packages, external package-only consumer passed). Mathematical conventions accepted in T6.2 are unchanged; F42 and F44 are reviewer-approved refinements to the original design, not developer implementation defects.

1. **F42 - shift-result direction and applied offset.** `FourierShiftDirection { Shift, InverseShift }` added; `ShiftAmount` is the applied source-index offset (`⌈N/2⌉` for `Shift`, `⌊N/2⌋` for `InverseShift`); the internal constructor validates direction, length, applied offset and coefficient count. Permutation algorithms unchanged.
2. **F43 - ordinary binary64 coordinate product.** The exponent-scaled product helper is removed; the coordinate is `(double)s(k) * FrequencyResolution` with non-finite results rejected by `fourier.non_finite_output` naming the first offending bin. The coordinate-underflow limitation is removed because `abs(s * df) >= df > 0` for nonzero `s` and finite positive `df`.
3. **F44 - span-based shift inputs.** `Shift`/`InverseShift` take `ReadOnlySpan<Complex>` and a required `NumericContext`; the array-only and optional-context signatures are removed. Caller ownership and the no-concurrent-mutation requirement are documented; `ImmutableArray<Complex>.AsSpan()` composes directly with T6.1 coefficients.
4. **F45 - reconciled resource estimates.** Axis `7N + 19 + 2U` work (final form after F49) / `20N + 1024` bytes; permutation `6N + 13` work / `16N + 512` bytes, inventoried in the internal `FourierFrequencyPlan` with checked arithmetic; the blank-unit scan runs after the resource preflight so unit validation cannot spend unbounded work before the budget check.
5. **F46 - axis constructor invariants.** The internal constructor requires a finite positive `FrequencyResolution` before the T1-consistency comparison (numeric `==`, not bitwise), rejecting the counterexample where the supplied resolution matches the helper's own `+Infinity`.
6. **F47 - shared shift-coordinate helper.** One internal static `FourierShiftCoordinates` holds both index mappings, used by `FourierFrequencyUtility` and `FourierShift`.

### 13.3 T6.2 final-closure obligations (F49, F50)

Recorded against the independently accepted T6.2-R1 implementation `5b697f3cbd3a31c08bd457b1874c57c732491004` and documentation `28fb06f0fab5634531ebad25c43eef515bd1601b`, verified by hosted workflow **#79** (run ID `49078453833`, Windows job `150967789600`, Ubuntu job `150967789826`, **783/783** on both platforms).

1. **F49 - frequency-axis work estimate covers both sampling-unit scans.** `W_axis = 7N + 19 + 2U`, because the supplied sampling-unit string is validated once in `ResolveFrequencyAxis` and once again by the internal `FourierFrequencyAxis` constructor. The two admitted scans are **not** individually checkpointed per character; cancellation and the wall-clock deadline remain observed at the `N + 2` documented checkpoints, and no claim is made that every potentially linear operation is checkpointed per element. The memory inventory no longer attributes a derived unit string to the operation: `FrequencyUnit` is generated when the property is accessed, so its string is not an allocation performed by `ResolveFrequencyAxis`, and the `1024`-byte fixed overhead remains conservative. Coordinate mathematics, checkpoint counts and the exact-capacity allocation strategy are unchanged.
2. **F50 - direct plan-helper evidence.** The internal `FourierFrequencyPlan` helpers are exercised directly at `N = 1`, representative lengths, the supported boundary `N = 2^29` and large sampling-unit character counts, with independently calculated literal work and memory figures and no large coefficient or coordinate array allocated. The existing axis fact verifies that the actual public axis API has no `FourierNormalization` input or output.

Invariant I-12 is satisfied by calling the accepted T1 `SpectralFrequencyResolution.Calculate` unchanged and requiring the published `FrequencyResolution` to be finite and positive and **numerically equal** (`==`) to the helper's result in the internal constructor; invariant I-11 is asserted against actual T1 one-sided `FrequencyCyclesPerSample` output with T1's positive Nyquist unchanged and no T1 file modified.

### 13.4 T6.3 implementation record (`ForwardReal`, `FourierRealReconstructor`)

Implemented from the T6.3.0-R1 closure head `ae6c8479de56d78f89f0520d8f994442a13defcf` with the full evidence record in `T6.3-VALIDATION.md`. The approved signatures of §3 and §4 are implemented exactly; no alternative or duplicate public API was introduced.

1. **`ForwardReal` reuses the accepted complex pipeline.** The real signal is expanded into the operation-owned complex working buffer with imaginary part exactly `+0.0`, then the accepted backend call, scale factor, fused output pass and publication sequence run unchanged, so `ForwardReal` is bitwise equal to `Forward` on the zero-imaginary expansion. No half-spectrum storage form and no second numerical engine exist.
2. **The accepted F28 comparison is shared, not duplicated.** One internal `FourierConjugateSymmetry` decision helper serves both the public `Reconstruct` validation and the fixture facts; each ordinary pair is compared once, DC and (even lengths only) Nyquist are self-paired, and the comparison count is `floor(N/2) + 1`.
3. **The reconstruction output pass is fused.** Finite-output validation, normalization, imaginary-residual acceptance and real-value extraction share one checkpointed pass, so no intermediate published complex inverse result is materialized; the threshold check itself runs **before** backend dispatch, once input and symmetry validation have succeeded.
4. **Rows verified against the allocation and pass inventories.** `ForwardReal` work `W_path(N) + 4N` and memory `32N + 1024` / `48N + 32m + 1024` (unchanged from the complex plan row); reconstruction work `W_path(N) + 9N` and memory `24N + 1024` / `40N + 32m + 1024` (the plan row minus the `8N` saved by publishing real rather than complex values); reconstruction checkpoints `3N + floor(N/2) + 5` over eight labels. The `9N` term is conservative against the counted per-element inventory and was not lowered.
5. **`relativeTolerance > 0` reachability.** The accepted `NumericContext` contract rejects `relativeTolerance = 0`, so the predeclared `relTol = 0` fixtures are asserted against the shared internal comparison helper and the public-API boundary fixtures use `relTol = double.Epsilon` with a negligible relative term. No tolerance is widened.

### 13.5 T6.4-R2 numerical-limitation record (F106)

Recorded against the T6.4-R2 head. No contract, public signature, tolerance constant, error or warning code, invariant, resource estimate or production path changed here; the record below is evidence and terminology only.

1. **Accepted accuracy limitation, restated as a contract-level statement.** The accepted per-element bound `C1 * u * L(N) * |alpha| * N * M` bounds a transform of length `N`. The Bluestein chirp convolution's observed error tracks the padded internal length `m = CeilingToPowerOfTwo(2N - 1)`, so a unit-modulus closed-form sinusoid can sit outside the accepted model at lengths where `m > N`. This is stated as a limitation of the accepted numerical model, not as an API defect, and no bound was widened, no fixture excluded and no backend path changed. The real-reconstruction imaginary-residual acceptance policy (`E_imag`) is unchanged.
2. **Reproducible non-gating diagnostic.** `TensorSpace/samples/TensorSpace.Fourier.NumericalDiagnostics` re-measures the three reported counterexamples (`N = 1023, f = 1022`; `N = 4095, f = 0`; `N = 4095, f = 4094`, normalization `None`) and commits its raw stdout as `scripts/t6-4-r2-bluestein-probe-output.txt` (131 lines, exit 0). Per scenario it reports the transform length, internal length, stage count, input magnitude, worst coefficient index, expected and actual coefficients, absolute error under the established comparison convention, the original predeclared threshold, the error-to-threshold ratio and whether the threshold is exceeded. A model overrun is a reported measurement; an execution failure (a failed `NumericResult`) is reported distinctly and is not a numerical overrun. No test asserts any probe figure and the CI gate does not consume the artefact.
3. **Stage-count correction applied to the documentation.** The maximum stage count over the admissible lengths is `L(N) <= 32`, attained at `N = 2^29 - 1` with `m = 2^30`; the figure `31` in earlier records understated it. The corrected bound leaves every finiteness conclusion unchanged, because `(C * u) * L <= 2^-47 * 32 = 2^-42` is still exact and `2^-42 * 2^29 * (1 + u) < 1`.
4. **No bound is claimed from the padded length.** Evaluating the same algebraic expression with `m` substituted for `N` is recorded as a diagnostic observation only; it does not establish a proven numerical bound for the Bluestein chirp construction, and the backend's accuracy limitation is accepted by the architect with further improvement deferred.

