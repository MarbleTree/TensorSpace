# T6 Fourier Numerical Specification (design only)

**Status:** T6.0 design. No production Fourier API exists. Every numeric statement below is either a definition, a derivation, or a statement about the verified backend; none is a claim of measured production behavior.

**Baseline:** `499e2dff34637386bdea82663d0871fe08fe6392`.

---

## 1. Definitions

For a length-`N` sequence `x[0 … N−1]` of complex values, with `W_N = exp(-i 2π / N)`:

**Forward DFT (unnormalized):**

```
X[k] = Σ_{n=0}^{N-1} x[n] · W_N^(kn)      k = 0 … N−1
	 = Σ_{n=0}^{N-1} x[n] · exp(-i 2π k n / N)
```

**Inverse DFT (unnormalized):**

```
Y[n] = Σ_{k=0}^{N-1} X[k] · W_N^(-kn)
	 = Σ_{k=0}^{N-1} X[k] · exp(+i 2π k n / N)
```

These are exactly the conventions requested, and they are the conventions the accepted T1 spectral contract already uses (`docs/NUMERICAL-SPEC.md`, T1.3). The verified backend sign convention matches: the managed radix-2 butterfly uses twiddle exponent `exponentSign · k · π / levelSize` with `exponentSign = -1` for `Forward` and `+1` for `Inverse`.

**Composition (derivation).**

```
Y[n] = Σ_k Σ_m x[m] exp(-i 2π k m / N) · exp(+i 2π k n / N)
	 = Σ_m x[m] · Σ_k exp(+i 2π k (n − m) / N)
```

The inner sum is `N` when `n ≡ m (mod N)` and `0` otherwise, because it is a full set of `N`-th roots of unity raised to power `(n−m)`. Hence:

```
Inverse ∘ Forward = N · identity
```

## 2. Normalization

Each direction carries an explicit scale factor. `α_f` = forward factor, `α_i` = inverse factor.

| `FourierNormalization` | `α_f` | `α_i` | `α_f · α_i · N` | Round trip? |
|---|---|---|---|---|
| `Backward` | `1` | `1/N` | `1` | Yes |
| `Forward` | `1/N` | `1` | `1` | Yes |
| `Orthonormal` | `1/√N` | `1/√N` | `1` | Yes |
| `None` | `1` | `1` | `N` | No — composition multiplies by `N` |

`None` is provided for callers who want the raw sums and will divide themselves. **The design must not present `None` as round-trip safe**, and a test pins that `Inverse(Forward(x, None), None) == N·x`.

**Applied scaling (decision D-2, restated):** the backend is always invoked with `FourierOptions.NoScaling`, and `α` is applied by TensorSpace in a separate pass. The value applied is reported as `FourierTransformResult.ScaleFactor`.

`ScaleFactor` computation, fixed:

```
None, Backward(forward)      → 1.0
Forward(forward), Backward(inverse) → 1.0 / (double)N
Orthonormal                  → 1.0 / Math.Sqrt((double)N)
```

Rounding note: for `N` a power of two, both `1/N` and `1/√N` are exactly representable binary64 values. For other `N` they are correctly rounded (`Math.Sqrt` is IEEE-correctly rounded on the target platforms; the division is correctly rounded). `N ≤ 2^31 − 1` because `Length` is `int`, so no scale factor can overflow or underflow on its own: `1/N ≥ 4.66e-10`, `1/√N ≥ 6.7e-6`.

**Compatibility with the existing T1 convention:** T1's forward transform is unnormalized, i.e. `α_f = 1`. `FourierNormalization.None` and `FourierNormalization.Backward` both give `α_f = 1`, so `Forward(x, None)` and `Forward(x, Backward)` are bitwise-comparable with the transform inside `SpectralEstimator` for the same `N` and the same provider. This is a required cross-check test, not an assumption.

## 3. Parseval / energy identities

Let `S(x) = Σ_n |x[n]|²` and `S(X) = Σ_k |X[k]|²`.

**Derivation.** With `F[k][n] = W_N^(kn)`, the conjugate transpose product is

```
(FᴴF)[n][m] = Σ_k conj(F[k][n]) · F[k][m] = Σ_k exp(i 2π k(n−m)/N) = N · δ_{n,m}
```

so `FᴴF = N·I` and `S(X) = xᴴFᴴF x = N·S(x)`. With scaling `α`:

```
S(αX) = α² · N · S(x)
```

| Normalization | `α_f` | Identity |
|---|---|---|
| `None` | `1` | `S(X) = N · S(x)` |
| `Backward` | `1` | `S(X) = N · S(x)` |
| `Forward` | `1/N` | `S(X) = S(x) / N` |
| `Orthonormal` | `1/√N` | `S(X) = S(x)` |

The same identities hold for the inverse direction with `α_i` in place of `α_f`, because the inverse matrix is `N·F⁻¹ = conj(F)` and satisfies the same `GᴴG = N·I`.

**Test obligation:** the sums in tests are computed with compensated (Neumaier) summation of `re² + im²` so that summation error does not masquerade as transform error; the comparison is relative, with tolerance derived in §5.

## 4. Conjugate symmetry for real inputs

**Exact statement.** If `x[n] ∈ ℝ` for all `n`, then

```
X[N − k mod N] = conj(X[k])
```

*Proof.* `X[N−k] = Σ x[n] exp(-i 2π (N−k) n / N) = Σ x[n] exp(+i 2π k n / N) = conj(X[k])`, using `x[n]` real. ∎

**Self-paired bins.** A bin equal to its own partner satisfies `k ≡ N − k (mod N)`, i.e. `k = 0` (DC) and, for even `N`, `k = N/2` (Nyquist). Both must be real for real input:

```
X[0]   = Σ_n x[n]                    (DC)
X[N/2] = Σ_n x[n] · exp(-i π n) = Σ_n (−1)^n x[n]     (even N, Nyquist)
```

**Numerical statement.** The two partner values are produced by different arithmetic paths, so the residuals are independent. The symmetry residual is therefore bounded by the sum of two per-element error bounds, not by one. Tests assert

```
|X[k] − conj(X[N−k mod N])| ≤ 2 · E_abs(N, x)
```

with `E_abs` from §5, and assert the DC and Nyquist imaginary parts are within `E_abs` of zero. **No test asserts an exactly zero imaginary part** for a real input, because the backend does not guarantee it.

## 5. Floating-point error model

binary64: machine epsilon `ε = 2⁻⁵² ≈ 2.2204e-16`, unit roundoff `u = 2⁻⁵³ ≈ 1.1102e-16`.

**Model (radix-2 path).** A radix-2 FFT of length `N = 2^p` performs `p = log₂N` stages of `N/2` butterflies. The standard forward-stability result for the FFT algorithm gives, for the computed transform `X̂`:

```
‖X̂ − X‖₂  ≤  c · u · log₂N · ‖x‖₂
```

where `c` is an implementation constant that this design does **not** claim a value for. The per-element consequence used by tests is

```
|X̂[k] − X[k]|  ≤  c · u · log₂N · ‖x‖₂   ≤   c · u · log₂N · √N · max|x[n]|
```

**Model (Bluestein path).** For non-power-of-two `N` the backend computes a length-`m = CeilingToPowerOfTwo(2N − 1)` convolution. Additional error sources, verified in source: per-butterfly `Complex.Cos`/`Complex.Sin` twiddle evaluations (each correctly rounded to ≈1 ulp of its argument, but the argument `π k² / N` is itself rounded), the chirp sequence `exp(i π k² / N)`, the pointwise complex multiply, and the final rescale by `1/m` and conjugate multiply. Therefore:

```
E_abs_Bluestein(N)  ≥  E_abs_Radix2(m)   and   includes additional u-scaled terms
```

The design states the relationship, **not** a closed-form constant. Tolerances for non-power-of-two lengths are fixture-derived and are required to be no smaller than the radix-2 tolerance for the same `N`.

**Tolerance definitions used by tests (defined independently of production output).** For a fixture with input magnitude scale `M = max|x[n]|` and length `N`:

```
E₂(N, x)      = C₂ · u · log₂(N + 1) · ‖x‖₂                 (2-norm comparison)
E_abs(N, x)   = C₁ · u · log₂(N + 1) · √N · M               (per-element comparison)
E_rel(N)      = C₃ · u · log₂(N + 1)                        (Parseval relative comparison)
```

`C₁`, `C₂`, `C₃` are safety constants fixed **before** production results exist, chosen from the independent reference comparisons in `T6-TEST-PLAN.md`, and recorded in the test plan with the observed margin. They are not tuned to make a production result pass.

**Relation to `NumericContext` tolerances.** `context.RelativeTolerance` (default `1e-8`) and `context.AbsoluteTolerance` (default `1e-10`) are **consumer-facing** tolerances used for precondition checks (conjugate symmetry in `FourierRealReconstructor`) and are always looser than the numerical model above. The numerical model is never expressed in terms of `NumericContext` tolerances, so a caller cannot weaken the engine's own accuracy statement by loosening them.

**Round-trip error.** Composing forward then inverse (both `Backward`) applies two transforms plus one scaling. The expected per-element error is the sum of the two transform errors plus the scaling rounding:

```
|x̂[n] − x[n]| ≤ 2 · c · u · log₂N · ‖x‖₂ / N · N  =  2 · c · u · log₂N · ‖x‖₂
```

i.e. round-trip relative 2-norm error is `O(u log₂N)`, roughly twice the single-transform factor. For `N = 1` the round trip is exact (identity transform, scale factor exactly `1`). For power-of-two `N`, the `1/N` scaling is exact, so round-trip error is pure transform error.

**No exactness claims.** The design does **not** claim correctly rounded FFT results, does not claim a specific error constant, and does not claim cross-platform bitwise equality. The determinism promise is scoped to fixed runtime, pinned provider, input, and options.

## 6. DC and Nyquist conventions

- **DC** is bin index `0`, signed index `0`, `CyclesPerSample = 0`. Always present.
- **Nyquist** exists if and only if `N` is even, at bin index `N/2`, signed index `+N/2`, `CyclesPerSample = +0.5`. It is its own conjugate partner.
- **Odd `N` has no Nyquist bin.** `IsNyquistIndex` is `false` for every index.
- The Nyquist signed coordinate is **positive** `+N/2` in the unshifted convention. This matches the accepted T1 one-sided representation, whose final bin is `k = N/2` with `FrequencyCyclesPerSample = 0.5` and positive `Frequency`.
- `+0.5` and `−0.5` denote the same frequency modulo one cycle per sample. The convention is recorded so that the shifted axis (below) can label the same bin as `−N/2` without contradiction.

## 7. Signed frequency ordering

**Signed bin index (unshifted).** For `0 ≤ k ≤ N−1`:

```
s(k) =  k            for 0 ≤ k ≤ ⌊N/2⌋
s(k) = k − N         for ⌊N/2⌋ < k ≤ N − 1
```

Range: `−⌊(N−1)/2⌋ … ⌊N/2⌋`. `CyclesPerSample = s(k) / N ∈ [−0.5, +0.5]`, with `+0.5` reached only at the even-`N` Nyquist bin.

Examples: `N = 8` → `s = 0,1,2,3,4,−3,−2,−1`. `N = 7` → `s = 0,1,2,3,−3,−2,−1`.

**Conjugate partner.** `partner(k) = (N − k) mod N`. `partner(0) = 0`; for even `N`, `partner(N/2) = N/2`; otherwise `s(partner(k)) = −s(k)`.

**Shifted axis (fftshift ordering).** `Shift` moves bin `k` to position `(k − h) mod N` with `h = ⌈N/2⌉`. The increasing-frequency axis labels are:

- even `N`: `−N/2, −N/2 + 1, …, −1, 0, +1, …, N/2 − 1`, with position `0` holding bin `N/2` (Nyquist, labeled `−N/2` here rather than `+N/2`);
- odd `N`: `−(N−1)/2, …, 0, …, (N−1)/2`, position `0` holding bin `(N + 1)/2`.

The Nyquist sign difference between the unshifted (`+N/2`) and shifted (`−N/2`) labels is a documented consequence of choosing an increasing, half-open frequency window; both labels denote the same frequency. Any consumer that needs one label everywhere must choose explicitly; the engine reports the bin index so no ambiguity is hidden.

## 8. Overflow, underflow, and extreme-scale behavior

**Input contract.** All elements finite. Any NaN or ±∞ fails with `fourier.non_finite_input` before the backend is called. Empty input fails with `fourier.empty_input`.

**Overflow.** Finite inputs can still overflow inside the transform: a radix-2 partial sum can reach `Σ|x[n]|`, which exceeds `DBL_MAX ≈ 1.7977e308` for large inputs. The vendor performs no overflow trapping, so `±Inf` and `NaN` can appear in the output. T6 validates every output element and fails with `fourier.non_finite_output`. **The engine never returns a non-finite coefficient.**

**Magnitude computation.** Where a magnitude is needed (utilities, symmetry residual), T6 uses the scaled form already used by T1 — `larger · √(1 + (smaller/larger)²)` — so the intermediate `re² + im²` cannot overflow. This is a reuse of the accepted `SpectralEstimator.CalculateMagnitude` strategy, not a new idea.

**Underflow.** Scaling by `1/N` or `1/√N` can flush a tiny nonzero coefficient to zero. Unlike T1's windowing check, which rejects a nonzero sample underflowed to zero, T6 **accepts** scaling underflow to zero and documents it, because it is a property of the requested normalization rather than of a data window. Flagged for review (Q-13).

**Extreme-scale limitation, stated as a limitation.** The engine does not scale inputs to a safe exponent range, does not use compensated or multiprecision accumulation, and does not detect intermediate overflow before it happens. Callers needing headroom must keep `N · max|x[n]|` comfortably below `DBL_MAX`. An optional preflight check using `Math.ILogB` is proposed but not adopted (Q-14) — cost is one pass and `Math.ILogB` is cheap, but it duplicates the post-check's protection and has no evidence of consumer need.

**Denormals.** Subnormal intermediates are neither promoted nor rejected; results may be subnormal. No flush-to-zero behavior is claimed or relied upon.

## 9. Backend numerical behavior (verified, must be documented to callers)

1. **Twiddles are computed per butterfly**, via `Complex.Cos`/`Complex.Sin` of a rounded exponent argument — there is no precomputed twiddle table in the managed radix-2 path. Accuracy of each twiddle is ≈1 ulp of its own argument; the accumulation of that is inside the `c` constant of §5.
2. **Non-power-of-two lengths use Bluestein**, with internal length `m = CeilingToPowerOfTwo(2N − 1)`, three length-`m` radix-2 transforms, a chirp sequence built from `exp(i π k² / N)`, and a final `(1/m) · conj(sequence[i]) · a[i]` combine. Extra rounding and larger temporaries are inherent.
3. **`BluesteinSequenceLengthThreshold = 46341`** switches the chirp index expression to avoid `int` overflow in `k²`. Above that length the vendor's arithmetic form changes, which is a numerical discontinuity to note if such lengths are ever exercised.
4. **The provider is not pinned by the current code** (§4.2 in `T6-ARCHITECTURE.md`): a native MKL Fourier provider, where present, produces different numerics. T6 pins the managed provider (D-1) and reports the path; the residual T1 exposure is an open item (Q-1).
5. **The vendor mutates its input array in place.** T6 always dispatches on a private copy.
6. **`Fourier.Forward` without an options argument applies `1/√N`**, not identity. T6 always passes `FourierOptions.NoScaling` explicitly.
7. **No mixed-radix Cooley–Tukey path exists** in the managed provider; every non-power-of-two length goes through Bluestein.

## 10. What is not claimed

- No correctly rounded or minimal-error FFT.
- No error bound with a proven constant.
- No bitwise equality across platforms, runtimes, or providers.
- No bounded cancellation latency inside a transform.
- No peak-live memory or cumulative-allocation guarantee — estimates are operation-owned engineering estimates, in the same sense as the accepted T1–T5 formulas.
- No hidden normalization, padding, windowing, smoothing, or detrending anywhere in the engine.
