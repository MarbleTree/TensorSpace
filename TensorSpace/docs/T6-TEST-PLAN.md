# T6 Fourier Test Plan (design only)

**Status:** T6.0-R1 design refinement. No test is written or claimed. This plan fixes the independent reference strategy and the fixture catalogue **before** any production Fourier result exists, so that tolerances cannot be tuned to production output.

**Baseline:** `689c9a1257f8d29a86c92a114a55e34e71fc938f` (refining `499e2dff34637386bdea82663d0871fe08fe6392`). The 588 accepted Release tests (Core 34, SignalProcessing 530, Serialization.Json 24) must remain green and unchanged.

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
- Twiddles in the reference are computed as `exp(±iθ)` with `θ` reduced modulo `2π` before the exponential, so the reference and production do not share the vendor's twiddle construction. **Angle reduction is mandatory**: unreduced `θ` up to `2πN` carries up to `2π · N · u` of argument error (`≈ 7e-13` at `N = 1024`), which would dominate the comparison.
- The reference uses **compensated (Neumaier) summation**. Its own error is **not negligible**: measured `7.8e-15 ≈ 1.1 · u · N` for `N ≤ 64`, `M = 1`. The acceptance thresholds of §2 are sized to cover reference error plus production error; the reference error is a stated component of the threshold, never an after-the-fact adjustment.
- **Analytical fixtures** (below) supply exact expected values for named inputs, so a whole class of tests does not depend on the reference at all.
- Where a fixture has an exact expected value (a monomial, a permutation, an integer), the assertion is exact and no tolerance is used. **A mathematically exact analytical result does not by itself justify bitwise equality**: exactness is asserted only where the contract establishes exact floating-point behavior — permutations and index arithmetic, integer signed coordinates, `N = 1` identity, and scale factors that are exactly representable (power-of-two `N` for `1/N`; `N = 2^p` with even `p` for `1/√N`).

## 2. Tolerances — predeclared constants, fixed before production results exist (F08)

The constants are **predeclared numbers**, justified from the theoretical model in `T6-NUMERICAL-SPEC.md` §5 and from an independent reference implementation. They are **not** derived from any production-versus-reference margin, because no production Fourier code exists:

```
C₁ = 64      C₂ = 64      C₃ = 256
```

Justification (recorded verbatim in the test source): `log₂(N + 1) ≤ 31` for every supported length; the constants are powers of two so they are exact binary64 values and cannot round; `C₃ = 4 · C₁` because the Parseval comparison squares magnitudes, sums `N` terms, and compares two independently computed transforms; and the independent compensated reference measured `7.8e-15 ≈ 1.1 · u · N` at `N ≤ 64`, `M = 1`, against `E_abs = 64 · u · log₂(N+1) · √N ≈ 3.9e-13` at `N = 64` — a margin of about `50×` over the reference error alone.

With `u = 2⁻⁵³`, `M = max|x[n]|`, `‖x‖₂` the input 2-norm, `m = CeilingToPowerOfTwo(2N − 1)` the Bluestein internal length:

| Comparison | Tolerance |
|---|---|
| Per-element transform vs reference | `C₁ · u · log₂(N + 1) · √N · M` |
| 2-norm transform vs reference | `C₂ · u · log₂(N + 1) · ‖x‖₂` |
| Parseval sums (relative) | `C₃ · u · log₂(N + 1)` |
| Round trip (per element) | `2 · C₁ · u · log₂(N + 1) · √N · M` for the three round-trip-safe modes; `N · M`-scaled form for `None` (composition multiplies by `N`) |
| Conjugate-symmetry residual | `2 · C₁ · u · log₂(N + 1) · √N · M` (two independent computations) |
| Bluestein lengths | the same formulas with `log₂(m + 1)` in place of `log₂(N + 1)`; **no multiplier is measured or asserted** — the previous draft's "measured multiplier" is removed (F02), and `C₃` carries the chirp and combine slack |
| Normalized transforms | the same formulas multiplied by the result's `ScaleFactor`, plus the scaling-rounding term `u · |α · X̂[k]|` from `T6-NUMERICAL-SPEC.md` §5 |

Three tiers are kept distinct in every test source comment: theoretical model (unspecified `c_bt`, `c_bl`), engineering threshold (`C₁`, `C₂`, `C₃`), measured backend behavior (informational only).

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

- `ScaleFactor` is asserted **exactly** only where the contract establishes exactness: `1.0` for `None`/`Backward`-forward/`Forward`-inverse, and `1.0 / (double)N` for power-of-two `N`. For non-power-of-two `N`, `ScaleFactor` is asserted to equal the specified expression `1.0 / (double)N` or `1.0 / Math.Sqrt((double)N)` **as computed by the same expression** (i.e. the reported factor is the factor applied), not to equal a mathematical ideal (F05).
- Forward output equals `α_f` times the unscaled reference, within tolerance.
- Inverse output equals `α_i` times the unscaled inverse reference, within tolerance.
- Parseval identity for that mode, relative tolerance `C₃ · u · log₂(N+1)`.
- `Inverse(Forward(x, mode), mode)` round trip for the three round-trip-safe modes; `Inverse(Forward(x, None), None) == N·x` pinned separately (exact only for power-of-two `N`, tolerance otherwise).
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
- **Literal frequency-axis fixtures (F03, independently specified):** `N = 8`, `ΔT = 0.5` ⇒ resolution `0.25`, `Frequency = 0, 0.25, 0.5, 0.75, −1, −0.75, −0.5, −0.25`, `SignedCyclesPerSample = 0, 0.125, 0.25, 0.375, −0.5, −0.375, −0.25, −0.125`. Second fixture `N = 4`, `ΔT = 0.25` ⇒ resolution `1`, `Frequency = 0, 1, 2, −3`. Third fixture `N = 6`, `ΔT = 2` ⇒ resolution `1/12`, asserted by tolerance.
- Frequency-axis rejection, one code per condition: non-finite or non-positive `ΔT` and null/blank unit → `fourier.invalid_sampling_interval`; `N < 1` → `fourier.invalid_length`; `N > MaxSupportedTransformLength` → `fourier.unsupported_length`; a `ΔT` so small or large that the computed `FrequencyResolution` is not representable → `fourier.frequency_resolution_invalid`. All argument rejections are asserted to occur before allocation, matching the accepted T1 ordering. **No normalization argument is accepted or reported by the axis** (F03): a test asserts the axis result type has no `Normalization` member.

### 3.6 FFT shift and inverse shift

- Exact index tables pinned for `N = 1…12`, both directions, with the single `h = ⌈N/2⌉` definition and `InverseShift` as the exact inverse permutation (F04).
- `h` reported in the result and asserted; `SourceIndex` mapping (`(j + h) mod N`) asserted where requested.
- For all `N`: `Shift ∘ InverseShift == InverseShift ∘ Shift == identity`; for even `N`, additionally `Shift ∘ Shift == identity`.
- Element multiset preserved **bitwise**, including signed zero and subnormals: `-0.0` must stay `-0.0`.
- Shifted axis labels pinned: even `N` → `−N/2 … N/2 − 1`; odd `N` → `−(N − 1)/2 … (N − 1)/2`.
- **Coordinates follow coefficients, not positions (F04):** for `N = 8`, shifted positions `0…7` hold bins `4, 5, 6, 7, 0, 1, 2, 3` with signed coordinates `−4, −3, −2, −1, 0, 1, 2, 3`; asserted exactly.
- Overflow-safe index arithmetic asserted at `N = 2^30`-scale lengths by the branch form (no `int` overflow in `j + h`); asserted alongside the `fourier.unsupported_length` rejection above `MaxSupportedTransformLength`.
- The Nyquist signed coordinate is `−N/2` in **both** unshifted and shifted conventions (F04); the mapping to T1's `+0.5` one-sided bin is pinned by a separate test so the convention cannot drift silently.

### 3.7 Real-input conveniences and reconstruction

- `ForwardReal` equals `Forward` on the zero-imaginary expansion, bitwise (identical code path after expansion).
- `Reconstruct` success on genuinely symmetric inputs, with `MaxSymmetryResidual` and `MaxOutputImaginaryResidual` reported and within tolerance.
- **Conjugate-pair preservation during reconstruction (F06):** for each compared pair, the test asserts the two partner residuals are each within tolerance and that the reported maximum equals the largest observed pair residual computed by the test's own independent comparison — i.e. the engine's reported diagnostic is not merely a presence flag.
- `Reconstruct` failure with `fourier.conjugate_symmetry_violation` on: a single perturbed partner, a nonzero DC imaginary part, a nonzero Nyquist imaginary part (even `N`), and a near-miss at exactly the tolerance boundary on **both** sides (inclusive boundary: `residual == tolerance` passes, `nextafter(tolerance, +∞)` fails) (F06).
- `Reconstruct` never repairs: the input is unchanged and no symmetrized output is produced on failure.
- Tolerance composition asserted with the **four-component scale** `max(|a.re|,|a.im|,|b.re|,|b.im|)` and the overflow-safe comparison form; asserted that a pair whose difference overflows to `±Inf` fails rather than passing (F06).
- Post-inverse imaginary-residual acceptance asserted: an output imaginary part above `E_abs(N, x)` fails with `fourier.real_part_not_representable` and publishes no result.

### 3.8 Invalid and extreme inputs

- Empty input → `fourier.empty_input`, for all four normalizations and both directions.
- `NaN`, `+Inf`, `-Inf` in any position → `fourier.non_finite_input`. **Observation seam (F08):** "absence of a warning is not evidence that the backend was never called", and no production counter is authorized. The seam is a deterministic ordering test: a `NumericContext` whose `MaxIterations` is sized **exactly** to the input-validation pass, so that a call which reached the backend would report `fourier.resource_budget_exceeded` while the correct early rejection reports `fourier.non_finite_input`. Distinct failure codes prove the ordering; result metadata (`BackendPath`, `InternalTransformLength`) is the second observation seam and is asserted absent on failure.
- `N < 1` argument rejection; `N > MaxSupportedTransformLength` → `fourier.unsupported_length`; unsupported enum value → `ArgumentOutOfRangeException` via the accepted `ValidateEnum` pattern.
- Extreme scale: inputs near `DBL_MAX` with large `N` producing vendor `Inf`/`NaN` → `fourier.non_finite_output`, with no partial result published.
- Tiny scale: subnormal inputs and `1/N` scaling underflow to zero — asserted as an accepted, documented outcome with the warning `fourier.normalization_underflow` and the reported element count (F05, Q-13).
- Mixed scale in one array (one huge, one tiny) — the vendor's intermediate overflow must still be caught by the output check.

### 3.9 Resource limits and execution failures

- Work estimate above `MaxIterations` → `fourier.resource_budget_exceeded` before any allocation; memory estimate above `MaxMemoryMegabytes` → same code, before any allocation. **Preflight ordering asserted (F07):** finite-input validation precedes preflight, and preflight precedes substantial allocation and unbounded linear work; asserted by the `MaxIterations`-sized seam above.
- Bluestein estimate is strictly greater than the radix-2 estimate for the same `N`, asserted at `N = 1000` versus `N = 1024` — this pins the **formula's** direction (resource accounting), which is the compatibility risk identified in T1. It is not a statement about numerical error (F02).
- Checked arithmetic asserted: `2N − 1`, `m = CeilingToPowerOfTwo(2N − 1)`, byte sizes, and work estimates are computed with checked arithmetic; asserted at `N = MaxSupportedTransformLength` and just above it.
- Cancellation requested before start, during input copy, during output validation, and during normalization → `fourier.cancellation_requested`, no result published. **Checkpoint coverage asserted (F07):** every linear pass (validation, copy/expansion, output validation, normalization, result collection) has a checkpoint.
- Deadline exceeded at each checkpoint → `fourier.time_budget_exceeded`, no result published, using `elapsed >= deadline` semantics consistent with the accepted T1–T5 contracts.
- Cancellation requested **during** the backend call is asserted only as "honored at the next checkpoint", with no latency claim (the backend is uninterruptible).
- The complete `NumericResult` success object is constructed **before** the final publication checkpoint; a cancellation at that checkpoint publishes no result (F07, I-15).
- **No shared-budget-across-operations test is proposed (F07):** the first draft's cumulative wall-clock assertion across a sequence of transforms is removed, since no shared execution contract exists across independent operations and no new shared-budget framework is authorized.

### 3.10 Concurrency and immutability

- Caller input array unchanged bitwise after success, after failure, and after cancellation.
- Two concurrent calls on the same input produce bitwise-identical outputs and identical classification.
- Two concurrent calls on different inputs produce the same results as sequential calls.
- **Provider isolation (F01):** the process-global Fourier provider is set to a different value (or the `MathNetNumericsFFTProvider` environment variable is set) before a T6 call, and the T6 result is asserted unchanged with `Backend.ProviderSource == "private-instance"`; a test asserts no T6 code path references `FourierTransformControl`.
- **Result ownership (F08):** "mutating an unrelated copy is not evidence of result ownership." The ownership test mutates the **caller's original input buffer** after the call and asserts the published result is unchanged, and asserts at the type level that the result element type is `ImmutableArray<Complex>` (no writable view is reachable from the result).
- Sequential-versus-concurrent equivalence asserted for the same fixture set, not only for a single input.

### 3.11 Boundary and regression

- The Fourier namespace introduces no finance type, no pipeline framework, no new dependency, and does not reference `…Spectral` internals except through an **explicit allow-list of exactly one approved reuse: `SpectralFrequencyResolution.Calculate`** (F14). The boundary test enumerates referenced cross-namespace symbols and fails on any symbol outside that list; it is no longer phrased as a blanket "no reference to `…Spectral`".
- All 588 accepted baseline tests still pass unchanged.
- `DftScalingConvention` still has exactly one member.
- No JSON schema file changes.
- **Backend dispatch observation (F08):** `BackendPath` and `InternalTransformLength` in the result are asserted for each length class (radix-2 at powers of two, Bluestein elsewhere, with `m` equal to `CeilingToPowerOfTwo(2N − 1)`), and the `N = 1024`/`N = 1023` and `N = 46340/46341/46342` boundaries are observed through metadata rather than through warnings.

## 4. Test-count expectations

Approximate additions per stage, for review only (not a gate): T6.1 ≈ 90–120, T6.2 ≈ 70–90, T6.3 ≈ 50–70, T6.4 ≈ 20–40. Aggregate test counts are not evidence of individual fixture retention; each fixture above is named in the test source.

## 5. Preservation of existing coverage

No existing test file is edited. `SpectralEstimator`, `SpectrumResult`, `SpectrumBin`, `SpectralPeakDetector`, and the T5 spectral-description tests remain exactly as accepted. **Verified (F15):** the existing spectral tests exercise only power-of-two lengths (`128, 256, 16, 32, 64, 2`, plus `sampleCount = 8` in the parameterized cases); T6 is the first place where odd, prime, and non-power-of-two lengths are defined and tested, and no T1 claim is extended to cover them. That gap is recorded as a **pre-existing T1 limitation**, not as a T6 defect, and T1 is not modified.
