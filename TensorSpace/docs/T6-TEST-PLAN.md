# T6 Fourier Test Plan

**Status:** historical design-plan record. The T6.1 subset, the T6.2 frequency-bin/shift utilities (§3.5, §3.6), the T6.3 real-input forward transform and real reconstruction (§3.7), the T6.3-R1 closure fixtures and the T6.4 scientific-integration and real-surface hardening classes are all implemented in `TensorSpace/tests/TensorSpace.SignalProcessing.Tests/Fourier/`; the current accepted regression total is 974, and the T6.4 round takes it to 990. Sections written before a stage was authorized keep their original wording and are labelled by that stage; nothing in this plan authorizes the next stage.

**Baseline:** `d4d84a195bc415e8ec0d87155f36f368efe69632` (refining `499e2dff34637386bdea82663d0871fe08fe6392`); T6.1 implementation baseline `e193613999024015c088989c3e7e089c84dead68`. The 588 accepted Release tests (Core 34, SignalProcessing 530, Serialization.Json 24) must remain green and unchanged.

---

## 1. Independent reference strategy

The reference is **not** the vendor and is **not** a second FFT. It is the defining double sum, evaluated in the same binary64 arithmetic:

```
Xref[k] = Σ_{n=0}^{N-1} x[n] · exp(-i 2π k n / N)      (forward, unscaled)
Yref[n] = Σ_{k=0}^{N-1} X[k] · exp(+i 2π k n / N)      (inverse, unscaled)
```

Rules:

- **O(N²) direct sums only**, for `N ≤ 64`. Production is compared against this reference for those lengths; larger lengths are covered by structural identities (round trip, Parseval, symmetry, shift) rather than by a second implementation.
- The reference is written inside the test project, in a test-only helper, and never in production code.
- Twiddles in the reference are computed from an **integer phase index reduced modulo `N` before the floating-point angle is formed** (F29): `phase = ((long)k * n) % N`, then `theta = 2π · (phase / N)` folded into `[-0.5, 0.5)` so `|theta| <= π`. Unreduced `theta` up to `2πN` carries up to `2π · N · u` of argument error (`≈ 7e-13` at `N = 1024`), which would dominate the comparison; the reduced form bounds argument error by `O(u)` per twiddle. The reference and production therefore do not share the vendor's twiddle construction.
- The reference uses **compensated (Neumaier) summation**. Its own error is **not negligible**: measured `7.8e-15 ≈ 1.1 · u · N` for `N ≤ 64`, `M = 1`. The acceptance thresholds of §2 are sized to cover reference error plus production error; the reference error is a stated component of the threshold, never an after-the-fact adjustment.
- **Analytical fixtures** (below) supply exact expected values for named inputs, so a whole class of tests does not depend on the reference at all.
- Where a fixture has an exact expected value (a monomial, a permutation, an integer), the assertion is exact and no tolerance is used. **A mathematically exact analytical result does not by itself justify bitwise equality**: exactness is asserted only where the contract establishes exact floating-point behavior — permutations and index arithmetic, integer signed coordinates, `N = 1` identity, and scale factors that are exactly representable (power-of-two `N` for `1/N`; `N = 2^p` with even `p` for `1/√N`).

## 2. Tolerances — predeclared constants, fixed before production results exist (F08)

The constants are **predeclared numbers**, justified from the corrected theoretical model in `T6-NUMERICAL-SPEC.md` §5 (F16) and from an independent reference implementation. They are **not** derived from any production-versus-reference margin, because no production Fourier code exists:

```
C₁ = 64      C₂ = 128     C₃ = 256     C₄ = 256
```

Justification (recorded verbatim in the test source): `L(N) ≤ 32` for every supported length (`N ≤ 2²⁹` radix-2, `m ≤ 2³⁰` Bluestein; the maximum is attained at `N = 2²⁹ − 1`, where `m = 2³⁰` and `L = ⌈log₂(2³⁰ + 1)⌉ + 1 = 32` — the figure `31` printed in the earlier design record understated it, corrected in T6.4-R2 without changing any constant, `T6-IMPLEMENTATION-PLAN.md` §4.3); the constants are powers of two so they are exact binary64 values and cannot round inside the tolerance computation; `C₂ = 2 · C₁` because a round trip composes two transforms and **no assumption is made that either single-transform constant falls below `C₁ / 2`** (F26); `C₃ = 4 · C₁` because the Parseval comparison squares magnitudes, sums `N` terms, and compares two independently computed transforms; the independent compensated reference's own error (`7.8e-15 ≈ 1.1 · u · N` at `N ≤ 64`, `M = 1`) is a **stated component** of the threshold against `E_abs = 64 · u · 7 · 64 ≈ 3.2e-12` at `N = 64` (F29: the earlier `2.9e-12` example used `u = 2⁻⁵³` rounded to `6.5e-17` per factor and is corrected here); and, as corroboration only, measured ratios against the corrected model `u · L(N) · N · M` are at most `0.13` (radix-2) and `17.2` (Bluestein), so `C₁ = 64` keeps a margin of at least `3.7×` at the worst measured length.

With `u = 2⁻⁵³`, `M = max|x[n]|` (**maximum complex modulus**, F35 — the test helper computes an overflow-safe hypotenuse per element, so `‖x‖₂ ≤ √N · M`; the component-wise variant would only support `√(2N) · M`), `‖x‖₂` the input 2-norm, `m = CeilingToPowerOfTwo(2N − 1)`, and the path-applicable stage-count model `L(N) = ⌈log₂(N + 1)⌉` (radix-2) or `⌈log₂(m + 1)⌉ + 1` (Bluestein):

| Comparison | Tolerance |
|---|---|
| Per-element transform vs reference | `C₁ · u · L(N) · \|α\| · N · M` |
| Round trip (per element) | `C₂ · u · L(N) · \|β\| · √N · M`, with `β = α_f · α_i · N` formed from the **reported binary64 `ScaleFactor` values** of the two operations (F26) |
| Parseval sums (relative) | `C₃ · u · L(N)` |
| Relative reconstruction error `‖computed − expected‖₂ / ‖expected‖₂` | `C₄ · u · L(N)` — **β-invariant** (F35): the `\|β\|` in the numerator model cancels the `\|β\|` in `‖expected‖₂ = \|β\| · \|x‖₂` |
| Conjugate-symmetry residual | `2 · C₁ · u · L(N) · \|α\| · N · M` (two independent computations) |
| 2-norm comparison, only where used | derived as `√N · E_abs` — **no separate constant is claimed** (F16) |
| Bluestein lengths | the same formulas with `L(N)` already carrying `m`; **no multiplier is measured or asserted** and no ordering law versus radix-2 exists (F02) |
| Normalized transforms | the `\|α\|` factor **is** the normalization dependence; where the target is the exact normalized value the scaling-rounding term `u · \|α · X̂[k]\|` is added |

The `√N` of the Fourier-matrix norm and the `√N` implicit in `M → ‖x‖₂` both appear in the per-element form as the single factor `N` (F16); the earlier `√N`-only per-element form is removed everywhere. Normal-range assumptions are not extended to subnormal arithmetic: fixtures with subnormal inputs assert only finiteness, the underflow warning, and the reported count.

Three tiers are kept distinct in every test source comment: theoretical model (unspecified `c_bt`, `c_bl`), engineering threshold (`C₁`, `C₂`, `C₃`, `C₄`), measured backend behavior (informational only).

**Provenance of the predeclared policy (F37).** The constants and formulas above were fixed in **this document during the T6.0 design milestone**, before any production Fourier code existed, and were transcribed into the T6.1 test source (`FourierReference.cs`) unchanged. No earlier commit is claimed as their origin, and no T6.1 test result was used to adjust them; the only post-design change is the magnitude-convention correction above, which is mathematical rather than measurement-driven.

**No test asserts bitwise equality between production and the reference.** No test asserts bitwise equality across platforms, runtimes, or providers.

## 3. Fixture catalogue

### 3.1 Analytical signals (exact expected values)

| Fixture | Expected transform | Lengths |
|---|---|---|
| Zero signal | all-zero output | all |
| Constant signal `x[n] = c` | `X[0] = N·c`, all other bins `0` | all |
| Impulse `x[0] = 1` | `X[k] = 1` for all `k` | all |
| Shifted impulse `x[m] = 1` | `X[k] = exp(-i 2π k m / N)` | all |
| Negative-index impulse `x[N−1] = 1` | `X[k] = exp(+i 2π k / N)` | all |
| Complex exponential `x[n] = exp(+i 2π q n / N)`, `0 < q < N` | `X[q] = N`, all other bins `0` | all |
| Real sinusoid `x[n] = cos(2π q n / N)` | `X[q] = X[N−q] = N/2`, others `0` | `2q < N` |
| Real sinusoid `x[n] = sin(2π q n / N)` | `X[q] = −iN/2`, `X[N−q] = +iN/2`, others `0` | `2q < N` |
| Nyquist oscillation `x[n] = (−1)^n`, even `N` | `X[N/2] = N`, others `0` | even |
| Half-period oscillation with offset | `X[N/2] = N · exp(-iπ m)` for impulse-shifted variant | even |
| Multiple frequency components | linear combination of the above, each bin checked | mixed |
| Sum of two sinusoids at `q₁ ≠ q₂` | four nonzero conjugate bins | mixed |
| Self-conjugate real signal | output equals its own conjugate reversal | odd, even |

### 3.2 Length classes

Every transform test is run across all of:

- `N = 1` (identity; every normalization factor is exactly `1`; round trip exact)
- `N = 2` (smallest even; DC and Nyquist both present)
- `N = 3`, `N = 5`, `N = 7`, `N = 11`, `N = 13` (odd, prime → Bluestein)
- `N = 4`, `N = 8`, `N = 16`, `N = 32`, `N = 64` (power of two → radix-2)
- `N = 6`, `N = 10`, `N = 12`, `N = 24`, `N = 100`, `N = 1000` (even, composite, non-power-of-two → Bluestein)
- `N = 9`, `N = 15`, `N = 27`, `N = 45` (odd composite → Bluestein)
- `N = 1024`, `N = 2048` (radix-2 parallel path boundary; `N ≥ 1024` is the vendor's parallel threshold)
- `N = 1023`, `N = 1025` (immediately around the threshold, non-power-of-two)
- `N = 46340`, `N = 46341`, `N = 46342` (the vendor's `BluesteinSequenceLengthThreshold` boundary — asserted only for structural correctness and finite output, with the numerical discontinuity documented)

The `1024` and `46341` classes are **explicitly required** because they are verified discontinuities in the vendor path, not arbitrary sizes.

### 3.3 Normalization

For each of `Backward`, `Forward`, `Orthonormal`, `None`:

- **`ScaleFactor` is asserted against the specified binary64 computation (F23), not against a hypothetical correctly rounded result.** The assertion is `reported == <expression>` where the expression is `1.0`, `1.0 / (double)N`, or `1.0 / Math.Sqrt((double)N)` evaluated in binary64 — i.e. the reported factor is the factor applied. **No test requires the value to differ from the correctly rounded mathematical result**: a composed computation may happen to equal it, and that outcome is permitted. Required length classes: `N = 1`; powers of two with **odd** exponent (`N = 2, 8, 32`, where `√N` is irrational so the factor is inexact); powers of two with **even** exponent (`N = 4, 16, 64`, where `1/√N` is exactly representable); non-power-of-two lengths (`N = 3, 6, 1000`). For power-of-two `N` the `1/N` factor is exactly representable so the assertion is exact; for `1/√N` with odd exponent the assertion is still exact **against the expression**, never against a mathematical `1/√N`.
- Forward output equals `α_f` times the unscaled reference, within tolerance.
- Inverse output equals `α_i` times the unscaled inverse reference, within tolerance.
- Parseval identity for that mode, relative tolerance `C₃ · u · log₂(N+1)`.
- `Inverse(Forward(x, mode), mode)` round trip for the three round-trip-safe modes; `Inverse(Forward(x, None), None) == N·x` pinned separately. **Every general round-trip comparison uses the tolerance policy above, including power-of-two lengths (F27)**: the previously proposed requirement that a power-of-two round trip be exact is removed, because the two transforms still contribute error even where `α = 1/N` is exactly representable. Only the `N = 1` identity is asserted exact.
- Cross-check: `Forward(x, Backward)` and `Forward(x, None)` are bitwise identical (same code path, same `α = 1`). The comparison against the transform inside `SpectralEstimator` is a **tolerance** comparison, not bitwise: T1 dispatches through the process-global provider while T6 dispatches through a private instance. The measured agreement of the two paths is recorded as evidence, not as an assertion (F01, F10).

### 3.4 Round trips and identities

- Forward→inverse and inverse→forward for every round-trip-safe mode, every length class.
- Parseval for both directions and all four modes.
- Linearity: `Forward(a·u + b·v) ≈ a·Forward(u) + b·Forward(v)` within a tolerance built from both inputs.
- Circular-shift/phase relation: `Forward(shift_n(x)) ≈ exp(-i 2π k s / N) · Forward(x)` for explicit shifts `s`, checked at several `k`.
- Conjugate symmetry for every real fixture, including DC and Nyquist imaginary parts.
- Selective component reconstruction: choose a subset `S` of bins, form `z = Σ_{k∈S} c_k exp(+i2πkn/N) / N` from the production output, and compare against an independently constructed reference signal. This is a **test-only** capability; no production selection API exists (by design).

### 3.5 Frequency-bin mappings

- `SignedIndex` table pinned exactly for `N = 1…16` under the F04 convention (`s(k) = k` for `k ≤ ⌊(N − 1)/2⌋`, else `k − N`): `N = 8 → 0, 1, 2, 3, −4, −3, −2, −1`; `N = 7 → 0, 1, 2, 3, −3, −2, −1`.
- `CyclesPerSample ∈ [−0.5, 0.5)`, with `−0.5` only at even-`N` Nyquist; `+0.5` never appears.
- `IsDc` true only at index `0`; `IsNyquist` true only at `N/2` for even `N`, false everywhere for odd `N`.
- `partner(k) = (N − k) mod N`, `partner(partner(k)) == k`, `partner(0) == 0`, `partner(N/2) == N/2` for even `N`.
- `s(partner(k)) == −s(k)` except at self-paired bins.
- **I-11 against T1:** for `0 ≤ k ≤ N/2`, `|s(k)| / N == SpectrumBin.FrequencyCyclesPerSample` from the accepted T1 estimator for the same `N`, and `|s(N/2)| / N == 0.5` — the mapping that preserves T1's positive one-sided Nyquist (F04).
- **I-12 against T1:** `ResolveFrequencyAxis(N, ΔT, unit, context).FrequencyResolution == SpectralFrequencyResolution.Calculate(N, ΔT)` for a table of `N` and `ΔT` including subnormal, tiny, and large intervals.
- **Literal frequency-axis fixtures (F03, F17, independently specified):** `N = 8`, `ΔT = 0.5` ⇒ resolution `0.25`, `Frequency = 0, 0.25, 0.5, 0.75, −1, −0.75, −0.5, −0.25`, `SignedCyclesPerSample = 0, 0.125, 0.25, 0.375, −0.5, −0.375, −0.25, −0.125`. Second fixture `N = 4`, `ΔT = 0.25` ⇒ resolution `1`, `SignedIndex = 0, 1, -2, -1`, `Frequency = 0, 1, -2, -1`, `SignedCyclesPerSample = 0, 0.25, -0.5, -0.25`. Third fixture `N = 6`, `ΔT = 2` ⇒ resolution `1/12`, `SignedIndex = 0, 1, 2, -3, -2, -1` (exact integers), `Frequency = 0, 1/12, 1/6, -1/4, -1/6, -1/12` and `SignedCyclesPerSample = 0, 1/6, 1/3, -1/2, -1/3, -1/6`, both asserted by tolerance because only `0` and the dyadic entries are exact. The earlier `N = 4` axis `0, 1, 2, -3` was a positive-Nyquist mis-mapping and is removed (F17).
- Frequency-axis rejection, one code per condition: non-finite or non-positive `ΔT` and null/blank unit → `fourier.invalid_sampling_interval`; `N < 1` → `fourier.invalid_length`; `N > MaxSupportedTransformLength` → `fourier.unsupported_length`; a `ΔT` so small or large that the computed `FrequencyResolution` is not representable → `fourier.frequency_resolution_invalid`. All argument rejections are asserted to occur before allocation, matching the accepted T1 ordering. **No normalization argument is accepted or reported by the axis** (F03): a test asserts the axis result type has no `Normalization` member.

### 3.6 FFT shift and inverse shift

- Exact index tables pinned for `N = 1…12`, both directions, with the single `h = ⌈N/2⌉` definition and `InverseShift` as the exact inverse permutation (F04).
- `h` reported in the result and asserted; **no `SourceIndex` array is published (F22)**. Instead `OriginalIndexAtShiftedPosition` and `ShiftedPositionOfOriginalIndex` are asserted to be exact inverses of each other and to agree with the permutation `Shift` actually performs, for `N = 1…12` (odd and even).
- For all `N`: `Shift ∘ InverseShift == InverseShift ∘ Shift == identity`; for even `N`, additionally `Shift ∘ Shift == identity`.
- Element multiset preserved **bitwise**, including signed zero and subnormals: `-0.0` must stay `-0.0`.
- Shifted axis labels pinned: even `N` → `−N/2 … N/2 − 1`; odd `N` → `−(N − 1)/2 … (N − 1)/2`.
- **Coordinates follow coefficients, not positions (F04):** for `N = 8`, shifted positions `0…7` hold bins `4, 5, 6, 7, 0, 1, 2, 3` with signed coordinates `−4, −3, −2, −1, 0, 1, 2, 3`; asserted exactly.
- Index arithmetic is asserted total at the adopted limits: `N = 2²⁹` accepted, `N = 2²⁹ + 1` rejected with `fourier.unsupported_length`, and the branch-form mapping utilities asserted free of `int` overflow at `N = 2²⁹` (F18, F22 — pure arithmetic tests, no array allocation).
- The Nyquist signed coordinate is `−N/2` in **both** unshifted and shifted conventions (F04); the mapping to T1's `+0.5` one-sided bin is pinned by a separate test so the convention cannot drift silently.

### 3.7 Real-input conveniences and reconstruction

- `ForwardReal` equals `Forward` on the zero-imaginary expansion, bitwise (identical code path after expansion).
- `Reconstruct` success on genuinely symmetric inputs, with `MaxSymmetryResidual` and `MaxOutputImaginaryResidual` reported and within tolerance.
- **Conjugate-pair count (F20):** the number of comparisons is asserted to be `floor(N/2) + 1` — `N = 7` gives three ordinary pairs plus the self-paired DC bin; `N = 8` gives three ordinary pairs plus DC and Nyquist. A test asserts the engine does not compare a pair twice.
- **Conjugate-pair preservation during reconstruction (F06, F20):** for each compared pair, the test asserts the two partner residuals are each within tolerance and that the reported maximum equals the largest observed pair residual computed by the test's own independent comparison — i.e. the engine's reported diagnostic is not merely a presence flag.
- **Unit separation (F20):** `MaxSymmetryResidual` is asserted to be in **original input coefficient units** (a fixture scales the input by a power of two and asserts the reported symmetry residual scales identically, **not** by `ScaleFactor`), while `MaxOutputImaginaryResidual` is asserted in **normalized inverse-output units** (it scales with the output `ScaleFactor`).
- `Reconstruct` failure with `fourier.conjugate_symmetry_violation` on: a single perturbed partner, a nonzero DC imaginary part, a nonzero Nyquist imaginary part (even `N`), and a near-miss at exactly the tolerance boundary on **both** sides (inclusive boundary: `residual == tolerance` passes, `nextafter(tolerance, +∞)` fails) (F06).
- `Reconstruct` never repairs: the input is unchanged and no symmetrized output is produced on failure.
- Tolerance composition asserted with the **four-component scale** `max(|a.re|,|a.im|,|b.re|,|b.im|)` and the overflow-safe comparison form; asserted that a pair whose difference overflows to `±Inf` fails rather than passing (F06).
- Post-inverse imaginary-residual acceptance asserted against the **separate** output threshold `E_imag = E_abs(N, x, α_i)` in normalized inverse-output units with an inclusive boundary: an output imaginary part above it fails with `fourier.real_part_not_representable` and publishes no result. A fixture with deliberately approximate (within-tolerance) input symmetry is asserted to be **accepted at the input** and still bounded at the output — the two concerns are not conflated (F20).
- **T6.3.0 / T6.3.0-R1 predeclared fixture set (F28 resolution, literals from
  `scripts/t6-3-0-conjugate-symmetry-reference-output.txt`).** Boundary family around
  `rho = tau = 3`: `rho == tau` accepts (boundary equality); `absTol = 0x1.7fffffffffffffp+1`
  (the binary predecessor of `3.0`) against `rho = 3.0` **rejects**; `absTol = 0x1.8000000000001p+1`
  (the binary successor of `3.0`) against `rho = 3.0` accepts; a residual one ULP above
  `3.0` (`0x1.8000000000001p+1`) against `tau = 3.0` rejects; a fixture whose residual and
  tolerance share a binary exponent but differ in value rejects (the exponent-only rule would
  accept - this is the discriminating case). Zero, signed-zero and subnormal fixtures assert that
  `rho = 0` accepts against any nonnegative tolerance, that `-0.0` and `+0.0` residuals decide
  identically, and that a subnormal residual is compared as-is with no promotion. `DBL_MAX`
  fixtures assert that `rho` stays finite for maximal finite components and that no spurious
  tolerance overflow is inferred. A tolerance-overflow fixture (`absTol = DBL_MAX`, `relTol = 2`,
  `sigma = DBL_MAX`) asserts rejection with the operands reported and no published result. Odd
  and even lengths, DC and Nyquist self-paired bins (`N = 1` has the DC bin only and no Nyquist
  bin), and an approximate-symmetry fixture that passes input validation but fails output
  imaginary-residual acceptance are asserted from the same literals.
- **T6.3.0-R1 additional fixture families (same reference output).** Component-rounding fixtures
  `CR1`, `CR2` (`a=(3.0,0)`, `b=(-2^-52,0)`): the computed `dr` is `3.0` while the exact
  difference is `3 + 2^-52`, so computed acceptance at boundary equality and exact-mathematical
  acceptance are asserted as **different contracts**, and the same pair with
  `absTol = 0x1.7fffffffffffffp+1` rejects. Two-component norm-overflow fixtures `NO1`
  (`dr = di = 1.3e308`, both finite, `rho = +Inf` fails as a nonrepresentable residual with the
  operands reported) and `NO2` (`dr = di = 1.2e308`, `rho = 1.697056274847714e+308` stays finite
  and accepts). Ordinary 3-4-5 fixtures `PY1`-`PY3` assert `rho == 5.0` bitwise, acceptance at
  `absTol = 5.0` (boundary equality), rejection at `absTol = 0x1.3ffffffffffffp+2`, and
  independence of the sign of the imaginary component. Output-acceptance boundary fixtures
  `E1`-`E8` assert the inclusive boundary at `E_imag = 2.2737367544323206e-13`, one-ULP-above
  rejection, one-ULP-below acceptance, the zero-threshold rule (`M = +0.0` requires exactly-zero
  imaginary parts), the subnormal-threshold rule, and that a non-finite `E_imag` fails with the
  operands reported and publishes nothing. Budget-boundary fixtures assert the literal work,
  memory and checkpoint figures of `T6.3.0-NUMERICAL-REFINEMENT.md` section 5.11 (`N = 1`, `8`,
  `1023`, `65536`, `2^29`) at budget equality and one unit/byte below, plus the `3*N + floor(N/2) + 5`
  observer count and its eight-label set, **before** any production reconstruction exists.

### 3.8 Invalid and extreme inputs

- Empty input → `fourier.empty_input`, for all four normalizations and both directions.
- `NaN`, `+Inf`, `-Inf` in any position → `fourier.non_finite_input`. **Backend invocation observation (F08, F21):** failure codes and backend metadata do **not** prove whether the backend was called. The seam is the internal deterministic backend adapter of `T6-IMPLEMENTATION-PLAN.md` §9.1 (no public test-only API, no mutable global production counter), which supports an actual invocation count. Asserted: count `0` after empty-input rejection, after `fourier.non_finite_input`, after `fourier.unsupported_length`, and after either preflight failure; count `1` for a successful transform; count `1` with publication suppressed for final-publication cancellation and deadline expiry; simulated cancellation and simulated deadline expiry **during** backend execution are honored at the next checkpoint. **Approved completion-checkpoint test pattern (F29):** the simulated backend mutates the cancellation or elapsed-time state and then **returns normally**, so the operation's completion checkpoint — not a simulated backend exception — is what the test exercises. "Absence of a warning is not evidence that the backend was never called" — the count, not the warning list, is the observation. Real-backend integration tests remain in addition to these controlled execution tests.
- `N < 1` argument rejection; `N > MaxSupportedTransformLength` → `fourier.unsupported_length`; unsupported enum value → `ArgumentOutOfRangeException` via the accepted `ValidateEnum` pattern.
- Extreme scale: inputs near `DBL_MAX` with large `N` producing vendor `Inf`/`NaN` → `fourier.non_finite_output`, with no partial result published.
- Tiny scale: subnormal inputs and `1/N` scaling underflow to zero — asserted as an accepted, documented outcome with the warning `fourier.normalization_underflow` and the reported element count (F05, Q-13).
- Mixed scale in one array (one huge, one tiny) — the vendor's intermediate overflow must still be caught by the output check.

### 3.9 Resource limits and execution failures

- Work estimate above `MaxIterations` → `fourier.resource_budget_exceeded` before any allocation; memory estimate above `MaxMemoryMegabytes` → same code, before any allocation. **Preflight ordering asserted (F19):** the §3 step order is implemented exactly — constant-time argument/length validation, initial checkpoint, checked estimate calculation, work/memory preflight, **then** checkpointed finite-input validation. Asserted by the adapter invocation count of §3.8 and by a `MaxIterations`-sized seam. **Documented precedence asserted:** an unaffordable operation with a non-finite input reports `fourier.resource_budget_exceeded`, not `fourier.non_finite_input`.
- Bluestein estimate is strictly greater than the radix-2 estimate for the same `N`, asserted at `N = 1000` versus `N = 1024` — this pins the **formula's** direction (resource accounting), which is the compatibility risk identified in T1. It is not a statement about numerical error (F02).
- Checked arithmetic asserted: `2N − 1`, `m = CeilingToPowerOfTwo(2N − 1)`, byte sizes, and work estimates are computed with checked arithmetic; asserted at `N = 2²⁹` (accepted) and `N = 2²⁹ + 1` (rejected) **as pure arithmetic tests with no array allocation** (F18). The vendor's own `CeilingToPowerOfTwo` guard at `2³⁰` is asserted by a direct call in the arithmetic test, so the limit is derived rather than asserted as a magic number. **No overflow-to-failure-code test is asserted (F41):** throughout `1 ≤ N ≤ 2²⁹` the largest derived work estimate is `106,837,311,485` and the largest memory estimate `60,129,543,120` bytes, both far below `9,223,372,036,854,775,807`, so the `checked(...)` guards are defensive and unreachable; the asserted rejections are length-eligibility failures carrying `fourier.unsupported_length`, not overflow failures.
- Cancellation requested before start, during input copy, during output validation, and during normalization → `fourier.cancellation_requested`, no result published. **Checkpoint coverage asserted (F07):** every linear pass (validation, copy/expansion, output validation, normalization, result collection) has a checkpoint.
- Deadline exceeded at each checkpoint → `fourier.time_budget_exceeded`, no result published, using `elapsed >= deadline` semantics consistent with the accepted T1–T5 contracts.
- **Invocation counts are asserted through the adapter itself (F31, F32, T6.1-R1).** Every execution fact obtains its count from the counting adapter that wraps the delegates actually handed to the operation (`CountingAdapter(counter)`), never from a counter attached to a delegate the operation never receives. The matrix covers empty input, invalid normalization, null context, work-only preflight failure, memory-only preflight failure, non-finite input, initial cancellation, initial deadline expiry, cancellation during backend execution, deadline expiry during backend execution, final-publication cancellation, final-publication deadline expiry and successful execution — in **both directions** — asserting zero invocations for every rejection before dispatch, one invocation for every post-dispatch failure and success, and the `3·N + 4` observer-call inventory with per-label counts for success. Deadline fixtures include `elapsed` **exactly equal** to the deadline (`>=` semantics) and one tick past it.
- The complete `NumericResult` success object is constructed **before** the final publication checkpoint; a cancellation at that checkpoint publishes no result (F07, I-15).
- **No shared-budget-across-operations test is proposed (F07):** the first draft's cumulative wall-clock assertion across a sequence of transforms is removed, since no shared execution contract exists across independent operations and no new shared-budget framework is authorized.

### 3.10 Concurrency and immutability

- Caller input array unchanged bitwise after success, after failure, and after cancellation.
- Two concurrent calls on the same input produce bitwise-identical outputs and identical classification.
- Two concurrent calls on different inputs produce the same results as sequential calls.
- **Provider isolation (F01, F34, F38):** the behavioral test is implementable because `MathNet.Numerics` is already **transitively** nameable from the test assembly (the `SignalProcessing` production project depends on it and the test project references `SignalProcessing`); no dependency is added merely to satisfy the test. The test reads the current `FourierTransformControl.Provider`, replaces it with a freshly constructed private managed instance, re-runs the same transform, and asserts **bitwise-identical** coefficients, identical backend metadata and agreement with the independent reference; the previous provider value is restored in a `finally` block. Native/MKL providers are **not** required or referenced (they are absent in the `netstandard2.0` flavor). A structural test additionally asserts no T6 production path references `FourierTransformControl`. **Discriminating strengthening (F38):** replacing the global selection with an *equivalent* managed instance cannot distinguish a private-instance implementation from one that wrongly uses the global selection, so a test-only `internal sealed class DiscriminatingFourierTransformProvider : MathNet.Numerics.Providers.FourierTransform.IFourierTransformProvider` implements all fifteen members, records every complex one-dimensional entry point in **instance** counters, and delegates the recorded call to its own private managed instance. Installed as the global selection, it records **zero** invocations across a forward and an inverse T6 transform at `N = 64` with `FourierNormalization.None` while both succeed and match the independent reference; an explicit `FourierTransformControl.Provider.Forward(work, FourierTransformScaling.NoScaling)` on the same installed instance records exactly **one** call and reproduces the published forward coefficients bitwise, which rules out a vacuous zero. All provider-mutating facts live in one test class declared `[Collection("FourierProviderSelection")]`, where that collection is declared in the same file with `DisableParallelization = true`, so the runner executes those facts with no other test in the assembly running concurrently; `finally` restoration alone would not provide that exclusion (an unguarded run showed a parallel T1 spectral fact adding spurious invocations).
- **Result ownership (F08):** "mutating an unrelated copy is not evidence of result ownership." The ownership test mutates the **caller's original input buffer** after the call and asserts the published result is unchanged, and asserts at the type level that the result element type is `ImmutableArray<Complex>` (no writable view is reachable from the result).
- Sequential-versus-concurrent equivalence asserted for the same fixture set, not only for a single input.

### 3.11 Boundary and regression

- The Fourier namespace introduces no finance type, no pipeline framework, no new dependency, and does not reference `…Spectral` internals except through an **explicit allow-list of exactly one approved reuse: `SpectralFrequencyResolution.Calculate`** (F14). The boundary test enumerates referenced cross-namespace symbols and fails on any symbol outside that list; it is no longer phrased as a blanket "no reference to `…Spectral`".
- All 588 accepted baseline tests still pass unchanged.
- `DftScalingConvention` still has exactly one member.
- No JSON schema file changes.
- **Backend dispatch observation (F08):** `BackendPath` and `InternalTransformLength` in the result are asserted for each length class (radix-2 at powers of two, Bluestein elsewhere, with `m` equal to `CeilingToPowerOfTwo(2N − 1)`), and the `N = 1024`/`N = 1023` and `N = 46340/46341/46342` boundaries are observed through metadata rather than through warnings.

### 3.12 T6.1-R1 contract and independence additions

- **Result invariants (F33).** `FourierTransformResult` and `FourierBackendProvenance` constructors are `internal`; the types and all consumer-facing properties remain public and immutable. Contract tests assert that the only reachable construction path is `FourierTransform.Forward`/`Inverse`, that the constructor rejects an unsupported length, an inconsistent backend path/internal length pair, a direction/normalization/scale-factor mismatch and a non-finite coefficient array, and that no additional O(N) validation pass was added to duplicate the production output-validation pass.
- **Internal planning helper (F36).** `FourierTransformPlan.Create(length)` is asserted directly (no array allocation) at `N = 1`, representative odd/even lengths, representative powers of two, `N = 2²⁹ − 1`, `N = 2²⁹` and `N = 2²⁹ + 1`, checking backend selection, required internal length, internal transform length and the checked work/memory estimates; the production transform is cross-checked against the same helper at the boundary lengths. Independent literal arithmetic fixtures are retained alongside.
- **Independent mathematical round-trip targets (F35).** Retaining the existing round trips that use the reported `ScaleFactor` values, new facts derive the expected target **mathematically** from the requested modes: matching `Backward`/`Forward`/`Orthonormal` pairs target `x`, the `None` pair targets `N · x`, and mixed pairs use the independently derived composition factor (`Backward`+`Forward` → `N`, `Forward`+`Backward` → `1/N`, `Orthonormal`+`Forward` → `√N`). Expected values are not read from production metadata.
- **Genuine relative reconstruction error (F35).** The norm-preservation fact is renamed to say what it tests, and a new fact computes `‖computed − expected‖₂ / ‖expected‖₂` against the independent target with the β-invariant threshold `C₄ · u · L(N)`, plus an explicit zero-reference fact.
- **Concurrency extension (F34).** Sequential-versus-concurrent equivalence is exercised at `N = 256`, `1024`, `1023` and `1025` for both directions on one service instance, comparing coefficients bitwise, metadata, warnings and the caller-input bits.

### 3.13 T6.1 closure additions (F38–F40)

- **Discriminating provider isolation (F38).** The four facts in `FourierProviderIsolationTests.cs` are described in §3.10 above; the two new facts are `ThePrivateBackendInstanceNeverReachesTheDiscriminatingGlobalProvider` and `DiscriminatingProviderSelectionIsInstalledAndRestored`. The class is declared `[Collection("FourierProviderSelection")]` against a `[CollectionDefinition("FourierProviderSelection", DisableParallelization = true)]` in the same file, so the runner never executes another test during a global-provider window.
- **Plan-derived result invariants (F39).** `FourierTransformResult`'s internal constructor revalidates the length through `FourierTransformPlan.Create(length)`, so an inconsistent `BackendPath`/`InternalTransformLength` pair is rejected against the planned values. Literal counterexamples asserted: `N = 3` with `Radix2`/internal 3 (planned path is Bluestein), `N = 5` with `Bluestein`/internal 8 (planned internal length is 16), and `N = 8` with `Bluestein`/internal 16 (planned path is Radix2). Valid radix-2 and Bluestein constructions remain asserted, the canonical algorithm descriptor's complete metadata is validated, and no O(N) coefficient pass is added.
- **Argument-naming assertion (F40).** This SDK exposes no `Exception.ParameterName` accessor, so the parameter name embedded in `ArgumentOutOfRangeException.Message` (`… (Parameter 'name')`) is the assertion target; a local helper asserts it for the `length`, `backendPath` and `internalTransformLength` rejections.
- **Concurrency selection (F40).** The sequential-versus-concurrent equivalence fact records the requested `FourierDirection` per invocation index and selects the matching sequential expectation from that index and direction, and warning comparison now asserts each warning's `Code` and `Message`, not only the count.
- **Publication-suppression evidence (F40).** The two backend-completion-checkpoint facts assert `2N + 3` observer observations, that the final label is `"fourier backend completion"`, and that `"output normalization"` and `"result publication"` are observed zero times; the publication-checkpoint deadline fact records the phase labels and asserts the exact `elapsed == deadline` equality at that checkpoint.

### 3.14 T6.2 implementation additions (frequency utilities)

Six new files, **105 facts** after the T6.2 final-closure obligations (91 at T6.2, +10 in T6.2-R1, +4 at closure), all implemented and passing (see `T6.2-VALIDATION.md` §10, §15 and §16 for the full fact list and the finding resolutions):

- **Signed coordinates (`FourierFrequencyBinTests.cs`, 22 facts).** `Resolve` returns literal coordinates for every bin of `N = 1…16`; signed indices against literal tables for prime, composite and power-of-two lengths; `ArgumentOutOfRangeException` for `length < 1`, out-of-range index and `length > 2^29`; signed indices unique and covering the signed range; conjugate-partner tables and involution; DC is bin zero for every supported length; Nyquist exists only for even lengths at signed `-N/2`; DC and even-length Nyquist are self-paired; non-self-paired partners have opposite signed indices; `CyclesPerSample == SignedIndex / N`; the two shift-coordinate helpers match literal permutation tables and are mutual inverses in both directions; helper agreement with `Resolve` across every bin; supported-length boundary arithmetic without large allocations; both utility descriptors asserted as the approved utility descriptors.
- **Physical axes (`FourierFrequencyAxisTests.cs`, 22 facts).** The three approved literal fixtures (`N = 8, ΔT = 0.5`; `N = 4, ΔT = 0.25`; `N = 6, ΔT = 2`); resolution matches T1 `SpectralFrequencyResolution.Calculate` numerically (I-12) and signed cycles match T1 one-sided `FrequencyCyclesPerSample` (I-11) with T1's positive Nyquist preserved; derived unit matches T1; no normalization input or output is exposed; DC coordinate is `+0.0` bitwise; counts and endpoints match length; extreme small interval keeps every coordinate finite; a non-representable coordinate yields `fourier.non_finite_output` naming the first offending bin with no partial axis; `fourier.frequency_resolution_invalid` when the resolution is not representable; **F43** a subnormal resolution is accepted with literal positive and negative nonzero coordinates for `N = 2` and `N = 3` (underflow to zero is impossible for a nonzero index); **F43** every published coordinate equals ordinary binary64 multiplication of the exactly converted signed index by the stored resolution; failure precedence (length before interval, null context before any work); unsupported length rejected and the limit itself reaches `fourier.resource_budget_exceeded` with the exact revised byte figure.
- **Shift permutations (`FourierShiftTests.cs`, 16 facts).** Literal source-order tables for `Shift` and `InverseShift` for every `N = 1…12` (including the approved `N = 1, 2, 7, 8` fixtures); helpers agree with the permutation performed and are exact inverses; both composition orders are bitwise identity; `Shift` is its own inverse for even lengths; coefficient bits preserved including signed zero, subnormals and `±DBL_MAX`; caller input not modified; **F42** result metadata matches length and direction, with the literal applied offsets (`N = 7` shift 4 / inverse 3; `N = 8` both 4; `N = 1` shift 1 / inverse 0, both identity); **F44** `FourierPointOne` coefficients compose directly through `AsSpan()` with no caller-side full-array allocation and the composed result is independent of later caller mutation; shifted axis labels follow signed coordinates; **F44** empty view, null context and non-finite rejections; helpers reject unsupported lengths and are overflow-safe at `N = 2^29`.
- **Execution and resources (`FourierFrequencyExecutionTests.cs`, 27 facts).** Initial cancellation and deadline expiry stop both operations before any allocation; exact work and memory budget boundaries for both at the revised figures (axis `7N + 19 + 2U` work and `20N + 1024` bytes, so the `N = 1024, U = 6` boundary message is "7199 work units and 21504 additional bytes"; permutation `6N + 13` work and `16N + 512` bytes, with the `N = 16` boundary at 109 work units and 768 bytes and the `N = 2^29` boundary at 3 221 225 485 work units and 8 589 935 104 bytes); cancellation during coordinate construction publishes no axis; deadline expiry during coefficient permutation publishes no result; exact `elapsed == deadline` equality at the publication checkpoint stops publication for both; cancellation and deadline expiry at the final publication checkpoint stop publication; the checkpoint inventory is exactly `length + 2` observer observations for both operations; resource rejection precedes coordinate construction; successful execution publishes complete results; **F48** the six mirrored `InverseShift` facts cover cancellation, deadline expiry, exact deadline equality, final-publication cancellation, final-publication deadline expiry and successful execution, each asserting the revised work and memory figures; **F50** four facts call the internal `FourierFrequencyPlan` helpers directly and assert independently calculated literal work and memory figures at `N = 1`, `2, 7, 8, 16, 1024`, `N = 2^29` and sampling-unit character counts `1, 6, 1000, 4096, 1000000`, without allocating large coefficient or coordinate arrays.
- **Result invariants (`FourierFrequencyInvariantTests.cs`, 12 facts).** Consistent axes and shift results are reconstructible through the internal constructors; the constructors reject unsupported lengths, non-finite/non-positive intervals, blank units, a resolution that is not the accepted T1 value, coordinate-count mismatch, wrong signed-index endpoints, a misplaced most-negative coordinate, a `-0.0` DC coordinate, and inconsistent shift metadata; **F46** counterexample table for the independent finite-positive resolution rule, including the `N = 1, ΔT = 5e-324` case where the T1 helper itself returns `+Infinity` (so no axis is publishable at that interval), plus zero, negative and `NaN` resolution.
- **Concurrency (`FourierFrequencyConcurrencyTests.cs`, 6 facts).** Concurrent axis resolution and concurrent shifts on one service are bitwise deterministic; axis and shift operations interleave without interference; caller-owned input is not mutated; concurrent results carry identical metadata and no warnings; concurrent scalar helpers match literal references.

### 3.15 T6.4 scientific-integration and hardening additions

T6.4 adds no new fixture family and no new tolerance. It adds two classes of facts against the
already accepted contracts:

* **Scientific integration** (`FourierScientificIntegrationTests`, 8 facts): complex forward and inverse
  against the defining DFT sums on both backend paths, closed-form impulse/sinusoid/Nyquist targets,
  the `ForwardReal` + `FourierRealReconstructor` scientific loop, frequency coordinates and shifting,
  caller-composed forward-then-shift-then-inverse composition inside the accepted round-trip model
  (`beta = 1` for `Backward`+`Forward` then `Backward`+`Inverse`), Parseval at `N = 1023, 1024, 4095, 4096`,
  and conjugate symmetry of real inputs. Closed-form fixtures stay in the accepted short-length family
  because the accepted absolute single-transform bound is a function of `N` while the Bluestein chirp
  convolution's error tracks the padded internal length `m`; that limitation is asserted, not worked around.
* **Real-surface hardening** (`FourierRealSurfaceHardeningTests`, 8 facts): bitwise stability of the real
  forward and reconstruction under 8-way `Parallel.For` at `N = 256, 1024, 1023, 1025`, non-interference at
  `N = 512`, caller-owned non-mutation, publication independence from the caller-owned arrays, independent
  service instances producing bitwise identical results, reference agreement on both paths, loop closure
  inside `C4*u*L`, and - inside the existing `FourierProviderSelection` collection - the real surface never
  reaching the discriminating global provider or the complex entry points.

No new `CollectionDefinition` was introduced and no existing test file was edited.

### 3.16 T6.4-R2 numerical-diagnostic probe (evidence, not a gate)

T6.4-R2 adds **no fact, no fixture and no tolerance**. It adds one non-gating executable diagnostic,
`TensorSpace/samples/TensorSpace.Fourier.NumericalDiagnostics`, which re-measures the three reported
Bluestein closed-form sinusoid counterexamples (`N = 1023, f = 1022`; `N = 4095, f = 0`; `N = 4095, f = 4094`,
all with normalization `None`) and prints, per scenario, the transform length, the padded internal length,
the stage count, the input magnitude, the worst coefficient index under the established comparison
convention, the expected and actual coefficients there, the absolute error, the original predeclared
threshold, the error-to-threshold ratio and whether the observed error exceeds that threshold. It also
exports the actual binary64 input component bit patterns so the independent Python reference can
evaluate the identical fixture inputs. The probe distinguishes an **execution failure** (a failed
`NumericResult`, which is not a numerical overrun) from an **observed numerical-model overrun**, which
is a reported measurement: no test asserts any probe figure, the probe is not run by the CI gate, and a
known overrun never fails a regression gate. The accepted Bluestein accuracy limitation stays accepted,
with further improvement deferred.

## 4. Test-count expectations

Approximate additions per stage, for review only (not a gate): T6.1 ≈ 90–120, T6.2 ≈ 70–90, T6.3 ≈ 50–70, T6.4 ≈ 20–40 (the T6.4 round added 16). Aggregate test counts are not evidence of individual fixture retention; each fixture above is named in the test source.

**T6.1-R1 actual (informational):** 91 Fourier facts across 14 files (64 at T6.1, +27 in T6.1-R1), inside a 679-test regression suite (652 before T6.1-R1). The framework is **xUnit** (`xunit.core` / `xunit.assert` 2.9.3 via `Microsoft.NET.Test.Sdk` 17.14.1), not MSTest.

**T6.1 closure actual (informational):** 94 Fourier facts across 14 files (64 at T6.1, +27 in T6.1-R1, +3 in the closure), inside a 682-test regression suite (Core 34, SignalProcessing 624, Serialization.Json 24).

**T6.2 actual (informational):** 185 Fourier facts across 20 files (94 carried from T6.1 closure, +91 in T6.2), inside a 773-test regression suite (Core 34, SignalProcessing 715, Serialization.Json 24) with zero failed and zero skipped tests, zero build warnings and zero build errors, three `1.0.0` packages, and both the scientific consumer and the extended external package-only consumer passing.

**T6.2-R1 actual (informational, F42–F48):** 195 Fourier facts across 20 files (94 carried from the T6.1 closure, +91 in T6.2, +10 in T6.2-R1), inside a **783**-test regression suite (Core 34, SignalProcessing 725, Serialization.Json 24) with zero failed and zero skipped tests, zero build warnings and zero build errors, three `1.0.0` packages, and both the scientific consumer and the extended external package-only consumer passing. Independently inspected hosted evidence: workflow **#78**, run ID **49063003195**, exact commit `1c7bad0d749e96940654da8f53c6c910ed3275d5`, Windows job **150918770394** and Ubuntu job **150918770050**, both platforms 773/773 at the T6.2 implementation commit and 783/783 at the T6.2-R1 documentation commit.

**T6.2 final closure actual (informational, F49–F50):** 199 Fourier facts across 20 files (94 carried from T6.1 closure, +91 in T6.2, +10 in T6.2-R1, +4 at closure), inside a **787**-test regression suite (Core 34, SignalProcessing 729, Serialization.Json 24) with zero failed and zero skipped tests, zero build warnings and zero build errors, three `1.0.0` packages, and both the scientific consumer and the extended external package-only consumer passing. The T6.2 frequency-utility files now hold 105 facts across 2 453 lines. Tests that asserted the superseded contracts (inverse-shift offset, array-only shift signatures, the old budget-boundary figures) were revised to assert the newly approved contracts rather than retained unchanged.

**T6.4 actual (informational):** 16 new Fourier facts across 2 new files (8 scientific integration, 8 real-surface hardening), inside a **990**-test expected regression suite (Core 34, SignalProcessing 932, Serialization.Json 24). All 974 accepted regression tests are preserved unchanged; no tolerance, fixture or accepted assertion was retuned. Locally the Release build reports `0 Warning(s) / 0 Error(s)`, SignalProcessing runs 932/932 and Serialization.Json 24/24; `TensorSpace.Core.Tests.dll` remains blocked by a Windows Application Control policy (`0x800711C7`), so the hosted gate is authoritative for Core 34.

**T6.4-R2 actual (informational, F106–F108):** no new fact and no new fixture; the test total stays **990** (Core 34, SignalProcessing 932, Serialization.Json 24) with all 990 accepted regression tests byte-identical. The round adds the non-gating numerical-diagnostic sample project and regenerates the independent reference output (290 lines, exit 0).

## 5. Preservation of existing coverage

No existing test file is edited. `SpectralEstimator`, `SpectrumResult`, `SpectrumBin`, `SpectralPeakDetector`, and the T5 spectral-description tests remain exactly as accepted. **Verified (F15):** the existing spectral tests exercise only power-of-two lengths (`128, 256, 16, 32, 64, 2`, plus `sampleCount = 8` in the parameterized cases); T6 is the first place where odd, prime, and non-power-of-two lengths are defined and tested, and no T1 claim is extended to cover them. That gap is recorded as a **pre-existing T1 limitation**, not as a T6 defect, and T1 is not modified.

**Hosted validation reconciliation (F25, resolved).** The following exact-SHA hosted conclusions were verified by the **independent reviewer** (not re-verified with this session's tooling, which cannot read the private repository's Actions pages):

| Workflow | Commit | Run ID | Result |
|---|---|---|---|
| #68 | `2a776425cbc27c469f5f8df4653eb39394423e3f` | 48831788997 | Success |
| #69 | `689c9a1257f8d29a86c92a114a55e34e71fc938f` | 48832894071 | Success |
| #70 | `17284d988792fef76dcac48e83185fd02b8018ad` | 48927484368 | Success |
| #71 | `d4d84a195bc415e8ec0d87155f36f368efe69632` | 48927656258 | Success |

The reviewer inspected the actual Windows and Ubuntu logs for #69 and #71: both platforms passed **588/588** tests with zero failures, zero skipped tests, zero build warnings and zero build errors, and the isolated external package-only consumer passed. This is recorded as **independent-reviewer evidence**, distinct from developer-executed verification; the earlier "hosted-run reconciliation" blocker is removed. **Attribution note (F41):** #71 carries the T6.0-R1 commit `d4d84a1…`; no exact-SHA hosted run is recorded for the T6.1 starting baseline `e193613…`, so the 588-test figure is the accepted T0–T5 count carried forward, reproduced locally.

**Closure hosted evidence (independently inspected, F41).** Workflow **#75**, run ID **49008702329**, exact commit `dbad597535f64d2f6e72cce43faac1b9eec07a7a`, Windows job **150742372425** and Ubuntu job **150742372620**: Core 34/34, SignalProcessing 621/621, Serialization.Json 24/24 (**679/679** total), zero failed and zero skipped tests, zero build warnings and zero build errors, all three production `1.0.0` packages created, and the isolated external package-only consumer passed with the Fourier output recorded in `T6.1-VALIDATION.md` §14. Hosted validation for the T6.1 closure commit (682/682) is still pending independent verification.
