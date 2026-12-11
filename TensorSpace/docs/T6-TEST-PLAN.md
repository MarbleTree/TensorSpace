# T6 Fourier Test Plan (design only)

**Status:** T6.0 design. No test is written or claimed. This plan fixes the independent reference strategy and the fixture catalogue **before** any production Fourier result exists, so that tolerances cannot be tuned to production output.

**Baseline:** `499e2dff34637386bdea82663d0871fe08fe6392`. The 588 accepted Release tests (Core 34, SignalProcessing 530, Serialization.Json 24) must remain green and unchanged.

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
- Twiddles in the reference are computed as `exp(±iθ)` with `θ` reduced modulo `2π` before the exponential, so the reference and production do not share the vendor's twiddle construction.
- **Analytical fixtures** (below) supply exact expected values for named inputs, so a whole class of tests does not depend on the reference at all.
- Where a fixture has an exact expected value (a monomial, a permutation, an integer), the assertion is exact and no tolerance is used.

## 2. Tolerances — fixed before production results exist

Constants `C₁`, `C₂`, `C₃` are chosen from the observed margin of the independent reference comparison for the **smallest** lengths, then held fixed for all lengths. They are recorded in the test source with the observed margin and the date of derivation. They are never re-fitted to make a production result pass.

With `u = 2⁻⁵³`, `M = max|x[n]|`, `‖x‖₂` the input 2-norm:

| Comparison | Tolerance |
|---|---|
| Per-element transform vs reference | `C₁ · u · log₂(N + 1) · √N · M` |
| 2-norm transform vs reference | `C₂ · u · log₂(N + 1) · ‖x‖₂` |
| Parseval sums (relative) | `C₃ · u · log₂(N + 1)` |
| Round trip (per element) | `2 · C₁ · u · log₂(N + 1) · √N · M` |
| Conjugate-symmetry residual | `2 · C₁ · u · log₂(N + 1) · √N · M` |
| Bluestein lengths | the same formulas with `log₂(m + 1)` in place of `log₂(N + 1)`, `m = CeilingToPowerOfTwo(2N − 1)`, and a measured multiplier recorded in the test source |

Test sums use compensated (Neumaier) summation so summation error cannot masquerade as transform error.

**No test asserts bitwise equality between production and the reference.** No test asserts bitwise equality across platforms.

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

- `ScaleFactor` is asserted exactly (`1`, `1/N`, `1/√N`, `1`) — for power-of-two `N` these are exact binary64 values, so the assertion is exact.
- Forward output equals `α_f` times the unscaled reference, within tolerance.
- Inverse output equals `α_i` times the unscaled inverse reference, within tolerance.
- Parseval identity for that mode, relative tolerance `C₃ · u · log₂(N+1)`.
- `Inverse(Forward(x, mode), mode)` round trip for the three round-trip-safe modes; `Inverse(Forward(x, None), None) == N·x` pinned separately.
- Cross-check: `Forward(x, Backward)` and `Forward(x, None)` are bitwise identical, and both are bitwise identical to the transform inside `SpectralEstimator` for the same `N` and provider (the accepted T1 convention).

### 3.4 Round trips and identities

- Forward→inverse and inverse→forward for every round-trip-safe mode, every length class.
- Parseval for both directions and all four modes.
- Linearity: `Forward(a·u + b·v) ≈ a·Forward(u) + b·Forward(v)` within a tolerance built from both inputs.
- Circular-shift/phase relation: `Forward(shift_n(x)) ≈ exp(-i 2π k s / N) · Forward(x)` for explicit shifts `s`, checked at several `k`.
- Conjugate symmetry for every real fixture, including DC and Nyquist imaginary parts.
- Selective component reconstruction: choose a subset `S` of bins, form `z = Σ_{k∈S} c_k exp(+i2πkn/N) / N` from the production output, and compare against an independently constructed reference signal. This is a **test-only** capability; no production selection API exists (by design).

### 3.5 Frequency-bin mappings

- `SignedIndex` table pinned exactly for `N = 1…16`: `N = 8 → 0,1,2,3,4,−3,−2,−1`; `N = 7 → 0,1,2,3,−3,−2,−1`.
- `CyclesPerSample ∈ [−0.5, +0.5]`, with `+0.5` only at even-`N` Nyquist.
- `IsDc` true only at index `0`; `IsNyquist` true only at `N/2` for even `N`, false everywhere for odd `N`.
- `partner(k) = (N − k) mod N`, `partner(partner(k)) == k`, `partner(0) == 0`, `partner(N/2) == N/2` for even `N`.
- `s(partner(k)) == −s(k)` except at self-paired bins.
- **I-11 against T1:** for `0 ≤ k ≤ N/2`, `|s(k)|/N == SpectrumBin.FrequencyCyclesPerSample` from the accepted T1 estimator for the same `N`.
- **I-12 against T1:** `ResolveFrequencyAxis(N, ΔT, unit).FrequencyResolution == SpectralFrequencyResolution.Calculate(N, ΔT)` for a table of `N` and `ΔT` including subnormal, tiny, and large intervals.
- Frequency-axis rejection: non-finite or non-positive `ΔT`, blank or null unit, `N < 1` → `fourier.frequency_resolution_invalid` / argument exception, matching the accepted T1 rejection wording.

### 3.6 FFT shift and inverse shift

- Exact index tables pinned for `N = 1…12`, both directions.
- `h = ⌈N/2⌉`, `g = ⌊N/2⌋` reported in the result and asserted.
- Even `N`: `Shift ∘ Shift == identity`. Odd `N`: `Shift ∘ InverseShift == InverseShift ∘ Shift == identity`.
- Element multiset preserved **bitwise**, including NaN-free but signed-zero and subnormal values: `-0.0` must stay `-0.0`.
- Shifted axis labels pinned: even `N` → `−N/2 … N/2−1`; odd `N` → `−(N−1)/2 … (N−1)/2`.
- The Nyquist label convention (`+N/2` unshifted, `−N/2` shifted) is pinned by an explicit test so the convention cannot drift silently.

### 3.7 Real-input conveniences and reconstruction

- `ForwardReal` equals `Forward` on the zero-imaginary expansion, bitwise.
- `Reconstruct` success on genuinely symmetric inputs, with `MaxSymmetryResidual` reported and within tolerance.
- `Reconstruct` failure with `fourier.conjugate_symmetry_violation` on: a single perturbed partner, a nonzero DC imaginary part, a nonzero Nyquist imaginary part (even `N`), and a near-miss at exactly the tolerance boundary (both sides).
- `Reconstruct` never repairs: the input is unchanged and no symmetrized output is produced on failure.
- Tolerance composition rule asserted: `abs ≤ AbsoluteTolerance + RelativeTolerance · max(|re|,|im|)`.

### 3.8 Invalid and extreme inputs

- Empty input → `fourier.empty_input`, for all four normalizations and both directions.
- `NaN`, `+Inf`, `-Inf` in any position → `fourier.non_finite_input`, and the backend is provably not called (asserted by a test-visible counter or by observing that no warning is attached).
- `N < 1` argument rejection; unsupported enum value → `ArgumentOutOfRangeException` via the accepted `ValidateEnum` pattern.
- Extreme scale: inputs near `DBL_MAX` with large `N` producing vendor `Inf`/`NaN` → `fourier.non_finite_output`, with no partial result published.
- Tiny scale: subnormal inputs and `1/N` scaling underflow to zero — asserted as an accepted, documented outcome (Q-13), with the count of underflowed elements reported.
- Mixed scale in one array (one huge, one tiny) — the vendor's intermediate overflow must still be caught by the output check.

### 3.9 Resource limits and execution failures

- Work estimate above `MaxIterations` → `fourier.resource_budget_exceeded` before any allocation.
- Memory estimate above `MaxMemoryMegabytes` → same code, before any allocation.
- Bluestein estimate is strictly greater than the radix-2 estimate for the same `N`, asserted at `N = 1000` versus `N = 1024` — this pins the formula's direction, which is the compatibility risk identified in T1.
- Cancellation requested before start, during input copy, during output validation, and during normalization → `fourier.cancellation_requested`, no result published.
- Deadline exceeded at each checkpoint → `fourier.time_budget_exceeded`, no result published.
- Cancellation requested **during** the backend call is asserted only as "honored at the next checkpoint", with no latency claim.
- A shared budget across a sequence of transforms asserts cumulative wall-clock accounting, matching the accepted T5.3 shared-time pattern.

### 3.10 Concurrency and immutability

- Caller input array unchanged bitwise after success, after failure, and after cancellation.
- Two concurrent calls on the same input produce bitwise-identical outputs and identical classification.
- Two concurrent calls on different inputs produce the same results as sequential calls.
- The pinned provider selection is race-free: many threads start the first transform simultaneously and all observe the same backend path.
- Results are independent arrays: mutating one result's backing storage (via a test-only copy) does not affect another.

### 3.11 Boundary and regression

- Fourier namespace introduces no finance type, no pipeline framework, no new dependency, and does not reference `…Spectral` internals except through the accepted `SpectralFrequencyResolution` reuse.
- All 588 accepted baseline tests still pass unchanged.
- `DftScalingConvention` still has exactly one member.
- No JSON schema file changes.

## 4. Test-count expectations

Approximate additions per stage, for review only (not a gate): T6.1 ≈ 90–120, T6.2 ≈ 70–90, T6.3 ≈ 50–70, T6.4 ≈ 20–40. Aggregate test counts are not evidence of individual fixture retention; each fixture above is named in the test source.

## 5. Preservation of existing coverage

No existing test file is edited. `SpectralEstimator`, `SpectrumResult`, `SpectrumBin`, `SpectralPeakDetector`, and the T5 spectral-description tests remain exactly as accepted. The existing spectral tests exercise only power-of-two lengths (`128, 256, 16, 32, 64, 2`); T6 is the first place where odd, prime, and non-power-of-two lengths are defined and tested, and no T1 claim is extended to cover them.
