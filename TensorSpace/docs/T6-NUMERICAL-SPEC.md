# T6 Fourier Numerical Specification (design only)

**Status:** T6.0-R1 design refinement. No production Fourier API exists. Every numeric statement below is either a definition, a derivation, or a statement about the verified backend; none is a claim of measured production behavior.

**Baseline:** `689c9a1257f8d29a86c92a114a55e34e71fc938f` (T6.0 accepted in principle; this document is the R1 refinement of `499e2dff34637386bdea82663d0871fe08fe6392`).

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

**Applied scaling (decision D-2, restated):** the backend is always invoked with **no scaling** — `FourierTransformScaling.NoScaling` on the private provider instance (F01, F11) — and `α` is applied by TensorSpace in a separate pass. The value applied is reported as `FourierTransformResult.ScaleFactor`.

`ScaleFactor` is **the binary64 factor actually computed and applied** (F05), not a mathematical ideal:

```
None, Backward(forward), Forward(inverse)      →  1.0
Forward(forward), Backward(inverse)            →  1.0 / (double)N
Orthonormal                                    →  1.0 / Math.Sqrt((double)N)
```

Exactness of those factors, corrected (F05):

- `1.0` is exact.
- `1.0 / (double)N` is exactly representable **only when `N` is a power of two**; for every other `N` it is the correctly rounded quotient of two exactly represented values, and the reciprocal itself is generally inexact.
- `1.0 / Math.Sqrt((double)N)` is **two roundings**. `1/√N` is exactly representable for `N = 2^p` **only when `p` is even** (so that `√N = 2^(p/2)` is a power of two); for `N = 2^p` with `p` odd, `√N` is irrational and the factor is inexact even though `N` is a power of two. Even when both `Math.Sqrt` and the division are individually correctly rounded, that does **not** establish that the composition is the correctly rounded value of `1/√N`. No claim is made that `Math.Sqrt` is correctly rounded on any platform; the model absorbs transcendental error into the implementation constants.
- `N ≤ 2^31 − 1` because `Length` is `int`, so no scale factor overflows or underflows on its own: `1/N ≥ 4.66e-10`, `1/√N ≥ 6.7e-6`.
- Power-of-two scaling is exact **only for normal results**; multiplying a subnormal coefficient by a power of two can round (and can flush to zero). See §8.

**Compatibility with the existing T1 convention:** T1's forward transform is unnormalized, i.e. `α_f = 1`. `FourierNormalization.None` and `FourierNormalization.Backward` both give `α_f = 1`, so `Forward(x, None)` and `Forward(x, Backward)` are comparable with the transform inside `SpectralEstimator` for the same `N` and the same provider. This is a required cross-check test, not an assumption; the comparison is a tolerance comparison, because T1 uses the process-global provider while T6 uses a private instance (see `T6-IMPLEMENTATION-PLAN.md` §9, which records measured agreement of the two paths for the tested lengths).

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

**Comparison arithmetic must be overflow-safe (F06).** `a − b` can overflow to `±Inf` and a relative tolerance term `rel · scale` can overflow to `Inf`, so both the difference and the tolerance comparison use the exponent-scaled form already used by the accepted T1/T5 contracts (`Math.ILogB` / `Math.ScaleB` / `TryMultiplyDivide`), and the comparison scale is the maximum of the four component magnitudes `|a.re|, |a.im|, |b.re|, |b.im|`. The boundary rule is inclusive: `residual ≤ tolerance` passes.

## 5. Floating-point error model

binary64: machine epsilon `ε = 2⁻⁵² ≈ 2.2204e-16`, unit roundoff `u = 2⁻⁵³ ≈ 1.1102e-16`.

**Model (radix-2 path).** A radix-2 FFT of length `N = 2^p` performs `p = log₂N` stages of `N/2` butterflies. The standard forward-stability result for the FFT algorithm gives, for the computed transform `X̂`:

```
‖X̂ − X‖₂  ≤  c_bt · u · log₂N · ‖x‖₂
```

where `c_bt` is an implementation constant that this design does **not** claim a value for.

**Fourier-matrix norm (F02 correction).** The unnormalized DFT matrix `F` satisfies `FᴴF = N·I` (§3), hence `‖F‖₂ = √N`. Any operator-norm bound on the *output* therefore carries `√N` relative to the input 2-norm, and any bound expressed only in terms of the elementwise input scale `M = max|x[n]|` carries `N`, because `‖x‖₂ ≤ √N · M`. The previous draft wrote the per-element bound with a single `√N` substitution and no statement of where it came from; the canonical forms, with the matrix norm identified, are:

```
‖X̂ − X‖₂       ≤  c_bt · u · log₂N · ‖x‖₂
|X̂[k] − X[k]|   ≤  ‖X̂ − X‖₂  ≤  c_bt · u · log₂N · ‖x‖₂  ≤  c_bt · u · log₂N · √N · M
```

**Normalization-dependent scaling.** Applying the TensorSpace scale factor `α` (§2) adds one correctly rounded multiply per element, so for a normalized transform with factor `α`:

```
|α·X̂[k] − α·X[k]|        ≤  α · c_bt · u · log₂N · √N · M
|α·X̂[k] − X_target[k]|   ≤  α · c_bt · u · log₂N · √N · M  +  u · |α·X̂[k]|
```

where `X_target[k] = α · X[k]` is the exact normalized value and the second term is the rounding of the scaling multiplication itself. Substituting the three normalized factors gives absolute bounds `c_bt · u · log₂N · √N · M` (`None`/`Backward` forward), `c_bt · u · log₂N · M / √N` (`Forward`), and `c_bt · u · log₂N · M` (`Orthonormal`).

**Model (Bluestein path).** For non-power-of-two `N` the backend computes a length-`m = CeilingToPowerOfTwo(2N − 1)` convolution. Additional error sources, verified in source: per-butterfly `Complex.Cos`/`Complex.Sin` twiddle evaluations (each correctly rounded to ≈1 ulp of its argument, but the argument `π k² / N` is itself rounded), the chirp sequence `exp(i π k² / N)`, the pointwise complex multiply, and the final rescale by `1/m` and conjugate multiply. The Bluestein path therefore has its **own** implementation constant `c_bl`, and the model is

```
‖X̂ − X‖₂  ≤  c_bl · u · log₂m · ‖x‖₂ ,   m = CeilingToPowerOfTwo(2N − 1)
```

**No ordering law (F02).** Nothing in the source and nothing in the analysis establishes that `c_bl ≥ c_bt`, or that Bluestein error is larger than radix-2 error for the same `N`: the chirp twiddles are evaluated at angles up to `2π` while the radix-2 twiddles reach `π`, and the convolution result is itself scaled by `1/m`, which shrinks intermediates. The previous draft asserted `E_abs_Bluestein ≥ E_abs_Radix2`; that assertion is **removed**. Non-power-of-two lengths are covered by the same formula with the internal length `m` available in the result metadata (`InternalTransformLength`) and by a separate, larger safety constant `C₃` (§5.3). The design states the model, **not** a closed-form constant, and does not compare the two paths.

**Tolerance definitions used by tests (defined independently of production output).** For a fixture with input magnitude scale `M = max|x[n]|`, transform length `N`, and Bluestein internal length `m`:

```
E₂(N, x)      = C₂ · u · log₂(N + 1) · ‖x‖₂                 (2-norm comparison)
E_abs(N, x)   = C₁ · u · log₂(N + 1) · √N · M               (per-element comparison)
E_rel(N)      = C₃ · u · log₂(N + 1)                        (Parseval relative comparison)
```

**Predeclared constants, fixed before any production Fourier code exists (F08):**

```
C₁ = 64      C₂ = 64      C₃ = 256
```

Justification, independent of production output:

- `log₂(N + 1)` bounds the stage count for both paths and is `≤ 31` for every supported length, so the model factor is at most `31 · u ≈ 3.5e-15` times `√N · M`.
- `C₁ = C₂ = 64 = 2⁶` and `C₃ = 256 = 2⁸` are powers of two, so the constants themselves are exact binary64 values and cannot introduce rounding into the tolerance computation.
- `C₃ = 4 · C₁` because the Parseval comparison squares magnitudes (doubling the exponent range), sums `N` terms, and compares two independently computed transforms.
- Corroboration, not calibration: an independent compensated, angle-reduced direct DFT (§5.6) measured absolute error `7.8e-15` for `N ≤ 64` with `M = 1`, i.e. `≈ 1.1 · u · N`. `E_abs` at `N = 64` is `64 · u · 7 · 8 ≈ 3.9e-13`, about `50×` that measured reference error. The constants are a safety margin over the **theoretical** model; they are **not** read off any production-versus-reference margin, because no production Fourier code exists.

Three tiers are kept distinct throughout: (i) **theoretical models** — the formulas above with unspecified `c_bt`, `c_bl`; (ii) **engineering test thresholds** — the same formulas with `C₁`, `C₂`, `C₃`; (iii) **measured backend behavior** — the probe data in §9.4, informational only, never used to define (i) or (ii).

**Relation to `NumericContext` tolerances.** `context.RelativeTolerance` (default `1e-8`) and `context.AbsoluteTolerance` (default `1e-10`) are **consumer-facing** tolerances used for precondition checks (conjugate symmetry in `FourierRealReconstructor`) and are always looser than the numerical model above. The numerical model is never expressed in terms of `NumericContext` tolerances, so a caller cannot weaken the engine's own accuracy statement by loosening them.

**Round-trip error (F02 re-derivation).** Composing forward then inverse applies two transforms plus at most one scaling. In the 2-norm, for normalization with factors `α_f`, `α_i` and `α_f · α_i · N = 1` (the three round-trip-safe modes):

```
‖x̂ − x‖₂ / ‖x‖₂  ≲  c_bt,forward · u · log₂N  +  c_bt,inverse · u · log₂N
```

i.e. round-trip **relative** 2-norm error is `O(u log₂N)`, roughly twice the single-transform factor, independent of `N`. In the **absolute** per-element form the normalization matters: the `None` mode composes to `N · x`, so the absolute bound scales with `N · M`, while `Backward`/`Forward`/`Orthonormal` keep the absolute bound at the scale of `M`. For `N = 1` the round trip is the identity with scale factor exactly `1`, so it is exact. For power-of-two `N`, `α = 1/N` is exact, so round-trip error is pure transform error; for other `N` the scaling rounding term `u · |α·X̂[k]|` of §5 also applies.

**Parseval comparison tolerance (F02).** `S(X) = α² · N · S(x)` is checked as a **relative** comparison. Both sides are independently computed (one from the input, one from the output), each with compensated (Neumaier) summation of `re² + im²`, and each summand carries the transform error of §5 squared in magnitude. The relative tolerance is `E_rel(N) = C₃ · u · log₂(N + 1)`, which is `2 ·` the single-transform relative factor plus the summation and squaring slack; no claim is made that compensated summation is error-free.

**Conjugate-symmetry comparison tolerance (F02).** The residual `|X[k] − conj(X[N − k mod N])|` is the difference of two independently computed values, so its bound is the **sum** of two per-element bounds: `2 · E_abs(N, x)`. DC and Nyquist imaginary parts are bounded by one `E_abs(N, x)`. Comparison arithmetic is overflow-safe (§4).

**Independent reference-computation error (F02).** The reference DFTs in `T6-TEST-PLAN.md` are `O(N²)` and are **not** negligible against the production error at the lengths where they are used. A naive reference accumulates `≈ N` terms per output, so its own absolute error is `O(u · N · M)`; measured, an independent compensated reference reached `7.8e-15 ≈ 1.1 · u · N` for `N ≤ 64`, `M = 1`. Two further reference requirements follow from the same analysis: (a) the reference must **reduce the twiddle angle** `2π k n / N` modulo `2π` before calling `Cos`/`Sin`, otherwise the argument itself carries up to `2π · N · u` of representation error, which at `N = 1024` is `≈ 7e-13` and would dominate; (b) the reference must use compensated summation. Test comparisons are `production − reference`, so the acceptance threshold must cover **both** errors; the constants above are sized for that, and the reference error is a stated component, not an after-the-fact adjustment.

**No exactness claims (F02).** The design does **not** claim correctly rounded FFT results, does not claim a value for `c_bt` or `c_bl`, does not claim a MathNet-specific proven error bound, does not claim `Math.Sqrt`/`Math.Cos`/`Math.Sin` are correctly rounded on any platform, and does not claim cross-platform bitwise equality. The determinism promise is scoped to fixed runtime, pinned provider instance, input, and options.

## 6. DC and Nyquist conventions

- **DC** is bin index `0`, signed index `0`, `CyclesPerSample = 0`. Always present.
- **Nyquist** exists if and only if `N` is even, at bin index `N/2`. In the full complex transform the signed coordinate is **negative** (F04): `s(N/2) = N/2 − N = −N/2`, so `CyclesPerSample = −0.5`. It is its own conjugate partner.
- **Odd `N` has no Nyquist bin.** `IsNyquistIndex` is `false` for every index.
- **Mapping to the accepted T1 convention.** T1's one-sided spectrum reports the Nyquist bin with `FrequencyCyclesPerSample = 0.5` and a positive `Frequency`. The two conventions denote the same frequency modulo one cycle per sample, and the mapping is `|s(N/2)| / N = 0.5`, i.e. `−0.5 ≡ +0.5 (mod 1 cycle/sample)`. T1 is not modified; T6 chooses the negative representative so that `CyclesPerSample ∈ [−0.5, 0.5)` is half-open (F04).
- `+0.5` and `−0.5` denote the same frequency modulo one cycle per sample; T6 always chooses `−0.5` for the full complex coordinate.

## 7. Signed frequency ordering

**Signed bin index (F04).** For valid `k` and `N`:

```
s(k) = k       when k ≤ ⌊(N − 1) / 2⌋
s(k) = k − N   otherwise
```

Range: `−⌊N/2⌋ … ⌊(N − 1)/2⌋`. `CyclesPerSample = s(k) / N ∈ [−0.5, 0.5)`, with `−0.5` reached only at the even-`N` Nyquist bin.

Examples: `N = 8` → `s = 0, 1, 2, 3, −4, −3, −2, −1`. `N = 7` → `s = 0, 1, 2, 3, −3, −2, −1`.

**Conjugate partner.** `partner(k) = (N − k) mod N`. `partner(0) = 0`; for even `N`, `partner(N/2) = N/2`; otherwise `s(partner(k)) = −s(k)`.

**Physical frequency coordinates (F03).** With sampling interval `ΔT > 0` and transform length `N`:

```
FrequencyResolution = 1 / (N · ΔT)          (reuses SpectralFrequencyResolution.Calculate)
Frequency[k]        = s(k) · FrequencyResolution
CyclesPerSample[k]  = s(k) / N
```

`FourierNormalization` is **not** an input to, or a field of, the frequency-axis operation or result (F03): bin coordinates are properties of the transform length and the sampling interval, not of a scaling convention. Finite-output requirement, overflow/underflow, signed-zero policy (`Frequency[0]` is `+0.0`, and a negative signed index times a positive resolution yields a negative zero only when the index is zero, which it is not) and invalid-argument handling (`ΔT` non-finite, zero, or negative, or a null/blank unit → `fourier.invalid_sampling_interval`) and non-representable-resolution handling (the computed `1 / (N · ΔT)` overflows or underflows → `fourier.frequency_resolution_invalid`) are specified in `T6-FOURIER-CONTRACTS.md` §5.

Literal fixture (F03): `N = 8`, `ΔT = 0.5` ⇒ `FrequencyResolution = 1 / (8 · 0.5) = 0.25`, and

```
Frequency = 0, 0.25, 0.5, 0.75, −1, −0.75, −0.5, −0.25
```

**FFT shift changes positions, not coordinates (F04).** `Shift` is defined by `output[j] = input[(j + h) mod N]` with `h = ⌈N/2⌉`, so the coefficient at output position `j` is original bin index `k = (j + h) mod N` and keeps the signed coordinate `s(k)` of that bin index. `InverseShift` is the exact inverse permutation `input[k] = output[(k − h) mod N]`. For `N = 8` (`h = 4`) the shifted positions hold original bins `4, 5, 6, 7, 0, 1, 2, 3` with signed coordinates `−4, −3, −2, −1, 0, 1, 2, 3`, which is increasing in frequency. Index arithmetic is overflow-safe: `j + h ≤ 2N − 2` can exceed `INT_MAX` for `N` near `2^30`, so the shift uses `long` intermediates or the branch form `j ≥ N − h ? j − (N − h) : j + h` (see `T6-IMPLEMENTATION-PLAN.md` §4.3).

## 8. Overflow, underflow, and extreme-scale behavior

**Input contract.** All elements finite. Any NaN or ±∞ fails with `fourier.non_finite_input` before the backend is called. Empty input fails with `fourier.empty_input`.

**Overflow.** Finite inputs can still overflow inside the transform: a radix-2 partial sum can reach `Σ|x[n]|`, which exceeds `DBL_MAX ≈ 1.7977e308` for large inputs. The vendor performs no overflow trapping, so `±Inf` and `NaN` can appear in the output. T6 validates every output element and fails with `fourier.non_finite_output`. **The engine never returns a non-finite coefficient.**

**Magnitude computation.** Where a magnitude is needed (utilities, symmetry residual), T6 uses the scaled form already used by T1 — `larger · √(1 + (smaller/larger)²)` — so the intermediate `re² + im²` cannot overflow. This is a reuse of the accepted `SpectralEstimator.CalculateMagnitude` strategy, not a new idea.

**Underflow (F05, resolving Q-13).** Scaling by `1/N` or `1/√N` can flush a tiny nonzero coefficient to zero. T6 **accepts** scaling underflow to zero and reports it: the engine counts output elements whose magnitude was nonzero before the scaling pass and zero after it, and emits the warning `fourier.normalization_underflow` carrying that count in the result diagnostics. This is a property of the requested normalization rather than of a data window, which is why T6 does not mirror T1's windowing rejection. **No claim is made that underflow inside the vendor's own intermediates is detected** — only the underflow introduced by the TensorSpace scaling pass is observable.

**Extreme-scale limitation, stated as a limitation (F05).** Because the backend is always invoked unnormalized, its intermediates can overflow **even when the final mathematically normalized result would have been representable**: for `Forward` or `Orthonormal`, `Σ|x[n]|` may exceed `DBL_MAX` while `Σ|x[n]| / N` would not. Such a transform fails with `fourier.non_finite_output` rather than returning a scaled result. The engine does not scale inputs to a safe exponent range, does not use compensated or multiprecision accumulation, and does not detect intermediate overflow before it happens. Callers needing headroom must keep `N · max|x[n]|` comfortably below `DBL_MAX`. **No magnitude-based conservative preflight rejection is authorized (F05)**: the `Math.ILogB` preflight proposed in the first draft (Q-14) is **rejected**, not deferred, because it would reject valid requests whose normalized results are representable.

**Denormals.** Subnormal intermediates are neither promoted nor rejected; results may be subnormal. No flush-to-zero behavior is claimed or relied upon.

## 9. Backend numerical behavior (verified, must be documented to callers)

1. **Twiddles are computed per butterfly**, via `Complex.Cos`/`Complex.Sin` of a rounded exponent argument — there is no precomputed twiddle table in the managed radix-2 path. Accuracy of each twiddle is ≈1 ulp of its own argument; the accumulation of that is inside the `c` constant of §5.
2. **Non-power-of-two lengths use Bluestein**, with internal length `m = CeilingToPowerOfTwo(2N − 1)`, three length-`m` radix-2 transforms, a chirp sequence built from `exp(i π k² / N)`, and a final `(1/m) · conj(sequence[i]) · a[i]` combine. Extra rounding and larger temporaries are inherent.
3. **`BluesteinSequenceLengthThreshold = 46341`** switches the chirp index expression to avoid `int` overflow in `k²`. Above that length the vendor's arithmetic form changes, which is a numerical discontinuity to note if such lengths are ever exercised.
4. **Provider isolation (F01).** T6 never calls `FourierTransformControl.UseManaged()` and never reads `FourierTransformControl.Provider`. It holds a private `ManagedFourierTransformProvider` instance and calls its `Forward`/`Backward` methods directly with `FourierTransformScaling.NoScaling`. A native MKL Fourier provider selected by unrelated code in the same process therefore cannot change T6's numerics. The residual process-global dependency is `MathNet.Numerics.Threading.CommonParallel`, used by the radix-2 parallel path for `N ≥ 1024` and by Bluestein; it affects scheduling, not results (see `T6-IMPLEMENTATION-PLAN.md` §9).
5. **The vendor mutates its input array in place.** T6 always dispatches on a private copy.
6. **`Fourier.Forward` without an options argument applies `1/√N`** (`FourierOptions.Default` selects `SymmetricScaling`), not identity. T6 never calls `Fourier.Forward` or `Fourier.Backward`; it calls the private provider instance with `FourierTransformScaling.NoScaling` (F01, F11).
7. **No mixed-radix Cooley–Tukey path exists** in the managed provider; every non-power-of-two length goes through Bluestein.

### 9.4 Measured backend behavior (informational only)

From a throwaway probe against the installed MathNet.Numerics 5.0.0 package, comparing the private managed instance against an independent compensated reference (complex-exponential fixture, `M = 1`). These numbers are **measurements**, not bounds, and are not used to define any tolerance:

| `N` | path | forward error vs reference | round-trip error |
|---|---|---|---|
| 8 | radix-2 | 4.44e-16 | — |
| 16 | radix-2 | 9.44e-16 | — |
| 128 | radix-2 | 2.13e-14 | — |
| 1024 | radix-2 (parallel) | 7.11e-13 | 6.80e-16 |
| 17 | Bluestein | 6.83e-15 | — |
| 1023 | Bluestein | 1.16e-10 | 1.89e-13 |
| 1025 | Bluestein | 7.23e-11 | 1.78e-13 |

The Bluestein entries are larger because the internal length is `m = 2048`, and the reference error itself grows `O(u · N)`. No ordering law between the paths is implied (§5).

## 10. What is not claimed

- No correctly rounded or minimal-error FFT.
- No error bound with a proven constant, and no claim of a MathNet-specific proven error bound.
- No claim that Bluestein error is greater than, less than, or equal to radix-2 error.
- No claim that `Math.Sqrt`, `Math.Cos`, or `Math.Sin` are correctly rounded on any platform, and no claim that a composition of individually correctly rounded operations is itself correctly rounded.
- No bitwise equality across platforms, runtimes, or providers.
- No bounded cancellation latency inside a transform.
- No peak-live memory or cumulative-allocation guarantee — estimates are operation-owned engineering estimates, in the same sense as the accepted T1–T5 formulas.
- No hidden normalization, padding, windowing, smoothing, or detrending anywhere in the engine.
