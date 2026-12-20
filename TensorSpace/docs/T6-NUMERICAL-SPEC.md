# T6 Fourier Numerical Specification (design only)

**Status:** T6.0-R2 design refinement, implemented by T6.1. Every numeric statement below is a definition, a derivation, or a statement about the verified backend; measured production behavior is recorded separately in `T6.1-VALIDATION.md`.

**Baselines:** T6.0 `499e2dff34637386bdea82663d0871fe08fe6392`; T6.0-R1 `689c9a1257f8d29a86c92a114a55e34e71fc938f`; T6.0-R2 `d4d84a195bc415e8ec0d87155f36f368efe69632` (findings F16–F25 in `T6.0-REVIEW-REFINEMENT.md` §9); T6.1 implementation baseline `e193613999024015c088989c3e7e089c84dead68` (findings F26–F30 in §11).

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

**Superseded for the symmetry decision (F28, proposed at T6.3.0).** The exponent-scaled helpers
above remain the accepted rule for tolerance validation and for overflow-safe magnitude reuse,
but they are **not** the conjugate-symmetry acceptance decision: comparing `ILogB` exponents
discards the significand and accepts residuals up to twice the bound. T6.3 implements the
replacement contract in `T6.3.0-NUMERICAL-REFINEMENT.md` sections 2-4 - ordinary rounded binary64
component differences `dr = fl(a.re - b.re)` and `di = fl(a.im + b.im)` (no exactness is claimed:
Sterbenz's lemma is conditional and does not apply to these operands), overflow-safe complex 2-norm
`rho`, four-component scale `sigma = max(|a.re|,|a.im|,|b.re|,|b.im|)`, checked-add tolerance
`tau = absTol + relTol*sigma`, and the inclusive binary64 decision `rho <= tau`. A non-finite
residual component, a non-finite `rho`, or a non-finite `tau` is a failure with the operands
reported, never a fabricated bound, and that precedence order is fixed once for the algorithm and
the reference.

## 5. Floating-point error model

binary64: machine epsilon `ε = 2⁻⁵² ≈ 2.2204e-16`, unit roundoff `u = 2⁻⁵³ ≈ 1.1102e-16`.

**The Fourier matrix norm (F16).** For the unnormalized DFT matrix `F` of order `N`, `FᴴF = N·I` (§3), so every singular value is `√N` and

```
‖F‖₂ = √N  ,   ‖F·x‖₂ = √N · ‖x‖₂
```

Any forward-error statement written against the input 2-norm therefore carries `√N`, and any statement written against the elementwise input scale `M = max|x[n]|` carries `N`, because

```
‖x‖₂ ≤ √N · M
```

The previous draft identified this norm in prose but left the actual equations with a single `√N` substitution; the corrected canonical forms below carry it explicitly.

**Normwise model.** `L` is the applicable logarithmic stage-count model and `c` an implementation constant this design does **not** claim a value for:

```
‖X̂ − X‖₂  ≲  c · u · L · √N · ‖x‖₂
```

**Per-element conservative model.** Because `max|e[k]| ≤ ‖e‖₂` and `‖x‖₂ ≤ √N · M`,

```
|X̂[k] − X[k]|  ≲  c · u · L · N · M
```

with `L = log₂N` for the radix-2 path. The `N` factor is the composition of the operator norm `√N` with the `√N` implicit in `M → ‖x‖₂`; it is **not** a stage-count factor and must not be reduced to `√N` in the per-element form.

**Normalization-dependent scaling.** Applying the TensorSpace factor `α` (§2) in a separate pass contributes two further terms, kept separate: the approximation of `α` itself relative to the mathematical factor (relative error at most `u`, absorbed into `c`), and the rounding of the scaling multiplication:

```
|α·X̂[k] − α·X[k]|        ≲  c · u · L · |α| · N · M
|α·X̂[k] − X_target[k]|   ≲  c · u · L · |α| · N · M  +  u · |α · X̂[k]|
```

with `X_target[k] = α · X[k]` the exact normalized value and the second term the rounding of the scaling multiplication itself. Normal-range scale relationships:

| Mode | `\|α\|` | Per-element scale |
|---|---|---|
| `None`; `Backward` forward; `Forward` inverse | `1` | `O(u · L · N · M)` |
| `Forward` forward; `Backward` inverse | `1/N` | `O(u · L · M)` |
| `Orthonormal` both directions | `1/√N` | `O(u · L · √N · M)` |

These relationships hold for **normal-range** arithmetic. They are **not** extended unconditionally to subnormal arithmetic: a subnormal operand changes the effective unit roundoff, and no relative-error statement is made about subnormal intermediates (§8, "Denormals").

**Model (Bluestein path).** For non-power-of-two `N` the backend computes a length-`m = CeilingToPowerOfTwo(2N − 1)` convolution, so the stage-count model is `L = ⌈log₂m⌉ + 1` and the path carries its **own** implementation constant `c_bl`:

```
‖X̂ − X‖₂  ≲  c_bl · u · L · √N · ‖x‖₂   ⇒   |X̂[k] − X[k]|  ≲  c_bl · u · L · N · M
```

Additional error sources verified in the pinned source are **named, not bounded**: per-butterfly `Complex.Cos`/`Complex.Sin` twiddles of a rounded exponent argument, the chirp sequence `exp(i π k² / N)` whose angle reaches `π N` (so the chirp argument alone carries representation error of order `π · N · u`, which the `N` factor of the per-element model absorbs but does not prove bounded), the pointwise complex multiply, and the internal `(1/m)` rescale with a chirp conjugate multiply. **A logarithmic stage-count model alone does not establish a proven error bound for the chirp construction** (§10).

**Accepted accuracy limitation, re-measured in T6.4-R2 (F106).** The non-gating diagnostic sample project `TensorSpace/samples/TensorSpace.Fourier.NumericalDiagnostics` re-measures the three reported closed-form sinusoid counterexamples on the Bluestein path (`N = 1023, f = 1022`; `N = 4095, f = 0`; `N = 4095, f = 4094`, normalization `None`) and commits its raw stdout as `scripts/t6-4-r2-bluestein-probe-output.txt` (131 lines, exit 0), including the actual binary64 input component bit patterns. Measured against the original predeclared threshold `C₁·u·L·|α|·N·M` the observed errors sit at ratios 1.49191, 1.13460 and 1.13460; each scenario is reported as a **numerical-model overrun (a measurement)**, never as a gate failure, and an execution failure would be reported distinctly. The independent reference rebuilds those exact inputs from the exported patterns and shows the input-generation deviation from the ideal spectrum to be at most `1.2926911e-13` and `5.0161907e-13` (exactly zero at `f = 0`), so the overruns are backend error of the chirp convolution. Evaluating the same algebraic expression with `m` substituted is recorded as a **diagnostic observation only** (ratios 0.807 with `L(m)` and 0.745 with `L(N)` at `N = 1023`; 0.608 and 0.567 at `N = 4095`) and establishes **no** numerical bound. The limitation is accepted by the architect, the real-reconstruction imaginary-residual acceptance policy is unchanged, and further improvement of the backend accuracy is deferred.

**No ordering law (F02).** Nothing in the source and nothing in the analysis establishes that `c_bl ≥ c_bt`, or that Bluestein error is larger than radix-2 error for the same `N`: the chirp twiddles are evaluated at angles up to `2π` while the radix-2 twiddles reach `π`, and the convolution result is itself scaled by `1/m`, which shrinks intermediates. The previous draft asserted `E_abs_Bluestein ≥ E_abs_Radix2`; that assertion is **removed**. Non-power-of-two lengths are covered by the same formula with the internal length `m` available in the result metadata (`InternalTransformLength`) and by a separate, larger safety constant `C₃` (§5.3). The design states the model, **not** a closed-form constant, and does not compare the two paths.

**Tolerance definitions used by tests (defined independently of production output).** For a fixture with input magnitude scale `M = max|x[n]|`, transform length `N`, and Bluestein internal length `m`, with the path-applicable stage-count model:

```
L(N)                    = ⌈log₂(N + 1)⌉                       radix-2 path (N a power of two)
L(N)                    = ⌈log₂(m + 1)⌉ + 1                   Bluestein path, m = CeilingToPowerOfTwo(2N − 1)
β(N, α_f, α_i)          = α_f · α_i · N                               (round-trip composition factor)

E_abs(N, x, α)          = C₁ · u · L(N) · |α| · N · M                 (per-element comparison)
E_rt(N, x, β)           = C₂ · u · L(N) · |β| · √N · M                (round-trip comparison)
E_rel(N)                = C₃ · u · L(N)                               (Parseval relative comparison)
```

`E_abs` is the acceptance criterion for every transform comparison in `T6-TEST-PLAN.md`. The normwise form of §5 carries **no engineering constant of its own**; where a 2-norm comparison is used it is derived from the per-element threshold through `‖e‖₂ ≤ √N · max|e[k]|`, the only relationship the design establishes between the two forms (§9.4 records why the measured normwise ratios are larger than the per-element ones).

**Magnitude convention (F35, T6.1-R1).** `M = max|x[n]|` above means the **maximum complex modulus**, and the test helper computes it that way with an overflow-safe hypotenuse (`m = max(|a|,|b|); |z| = m · sqrt(1 + (min/m)²)`), so `‖x‖₂ ≤ √N · M` exactly as used in the models above. The first T6.1 test helper instead took the maximum of the individual real and imaginary components, which only supports the looser `‖x‖₂ ≤ √(2N) · M`; the helper was corrected to the documented convention rather than the derivation being re-written. Because the corrected `M` is never smaller than the component-wise one, every bound in this section only becomes looser under the correction, and no predeclared constant changes.

**Evaluation order of the per-element threshold (F97, T6.3.0-R1).** Every threshold of the form
`C · u · L(N) · |α| · N · M` is evaluated as `((C · u) · L) · (|α| · N) · M`, left to right as
written, and never with `M · N` formed first. `C₁ = 64 = 2⁶`, `C₂ = 128 = 2⁷` and `C₃ = 256 = 2⁸`
are powers of two, so `C · u` is exact; `L(N) ≤ 32` for every admissible length (the maximum is
attained at `N = 2²⁹ − 1`, where `m = 2³⁰` and `L = ⌈log₂(2³⁰ + 1)⌉ + 1 = 32`; the figure `31` in the
earlier record understated it and is corrected here without changing any constant), so `(C · u) · L`
is exact; and `|α| · N ≤ N · (1 + u) ≤ 2²⁹ · (1 + u)` because `α` is the reported binary64
`ScaleFactor` and `N ≤ 2²⁹`. For the per-element threshold the leading factor is therefore at most
`2⁻⁴⁷ · 32 · 2²⁹ · (1 + u) < 1`, so `E_abs` (and the output threshold `E_imag = E_abs(N, x, α_i)`
of `T6-FOURIER-CONTRACTS.md` §4) cannot overflow for finite `M`, while forming `M · N` first does
overflow at `N = 2²⁹`, `M = DBL_MAX` (`+Inf` against the mandated order's `2.057296525797633e+304`).
A threshold that rounds to a subnormal value is compared as an ordinary binary64 value, and a
non-finite threshold (reachable only through a non-finite `M`, i.e. a complex element whose
modulus overflows) is a nonrepresentable bound that **fails** rather than accepting.

**Relative reconstruction error (F35, T6.1-R1).** A comparison of `‖output‖₂` against `‖input‖₂` is a **norm-preservation** test, not a reconstruction test, and is named as such. A genuine relative reconstruction error is defined against an independently computed expected target:

```
R_rt = ‖computed − expected‖₂ / ‖expected‖₂        with expected = β · x
```

and is **β-invariant**: the numerator and denominator both scale with `|β|`, so the accepted round-trip model `‖e_rt‖₂ ≲ (c_f + c_i) · u · L · |β| · ‖x‖₂` divided by `‖expected‖₂ = |β| · ‖x‖₂` gives `R_rt ≲ (c_f + c_i) · u · L`, i.e. the test threshold is `C₄ · u · L` with `C₄ = 256` (the same power-of-two safety constant as `C₃`, justified the same way: two composed transforms plus the squaring-free but two-sided norm computation). The zero-reference case is handled explicitly: `‖expected‖₂ == 0` requires `‖computed‖₂ == 0` and yields error `0`, otherwise `+∞`.

**Predeclared constants, fixed before any production Fourier code exists (F08, F16):**

```
C₁ = 64      C₂ = 128      C₃ = 256
```

Justification, independent of production output:

- `C₁ = 64 = 2⁶`, `C₂ = 128 = 2⁷` and `C₃ = 256 = 2⁸` are powers of two, so the constants are exact binary64 values and cannot round inside the tolerance computation.
- `C₂ = 2 · C₁` because a round trip composes **two** transforms, so the model constant is `c_f + c_i` and the design makes no assumption that either is below `C₁/2`.
- `C₃ = 4 · C₁` because the Parseval comparison squares magnitudes (doubling the exponent range), sums `N` terms, and compares two independently computed transforms.
- Independent reference error is a **stated component** of the threshold, not an after-the-fact adjustment: an `O(N²)` reference accumulates `N` terms per output, so its own absolute error is `O(u · N · M)` before compensation; with compensated (Neumaier) summation and mandatory twiddle-angle reduction it measured `7.8e-15 ≈ 1.1 · u · N` for `N ≤ 64`, `M = 1`, against `E_abs = 64 · u · ⌈log₂65⌉ · 64 · 1 = 64 · u · 7 · 64 ≈ 3.2e-12` at `N = 64` — a margin of about `4.1e2×` over the reference error alone.
- Corroboration, not calibration: measured ratios against the corrected model `u · L(N) · N · M` (§9.4) are at most `0.13` for the radix-2 path and `17.2` for the Bluestein path, so `C₁ = 64` leaves a margin of at least `3.7×` at the worst measured Bluestein length and `4.9e2×` for radix-2; the corrected round-trip ratios of §9.4 (at most `6.8`) leave `C₂ = 128` a margin of at least `1.9e1×`; measured Parseval relative error is at most `3.1e-15` against `E_rel = 3.1e-13` at `N = 1024`, a margin of `1.0e2×`. These margins let a reviewer check the constants against the model; they are **not** read off any production-versus-reference margin.

Three tiers are kept distinct throughout: (i) **theoretical models** — the formulas above with unspecified `c_bt`, `c_bl`; (ii) **engineering test thresholds** — the same formulas with `C₁`, `C₂`, `C₃`; (iii) **measured backend behavior** — the probe data in §9.4, informational only, never used to define (i) or (ii).

**Relation to `NumericContext` tolerances (F29).** `context.RelativeTolerance` (default `1e-8`) and `context.AbsoluteTolerance` (default `1e-10`) are **consumer-facing** tolerances used for precondition checks (conjugate symmetry in `FourierRealReconstructor`). The design makes **no ordering claim** between them and the numerical model: the model threshold `E_abs = C₁ · u · L · |α| · N · M` grows with `N`, so at large lengths it exceeds the default absolute tolerance, and at tiny lengths it can fall below it. What the design does claim is that the engine's own transform comparisons are governed by the model thresholds of §5 and are never expressed in terms of `NumericContext` tolerances, so a caller cannot weaken the engine's own accuracy statement by loosening them.

**Round-trip error (F16, F26 re-derivation).** Composing a forward transform with factor `α_f` and an inverse transform with factor `α_i` applies two transforms plus at most two scalings. Define the composition factor `β = α_f · α_i · N`, so the mathematical target of `Inverse(Forward(x, α_f), α_i)` is `β · x`:

```
|x̂[n] − α_f · α_i · N · x[n]|  ≲  C₂ · u · L(N) · |β| · √N · M  +  scaling-rounding terms
```

The normwise derivation fixes the per-element form. The accepted single-transform normwise model gives `c_f · u · L · √N · ‖x‖₂` for the forward pass and `c_i · u · L · √N · ‖X̂‖₂ = c_i · u · L · N · ‖x‖₂` for the inverse pass applied to the computed spectrum, so the first-order composed model is
‖ê_rt‖₂  ≲  (c_f + c_i) · u · L · |β| · ‖x‖₂
```

with additional scaling-rounding contributions from each applied scaling. Since `max|e| ≤ ‖e‖₂` and `‖x‖₂ ≤ √N · M`, the conservative per-element form carries `√N`, which is the formula above. For the three round-trip-safe modes `β = 1`, so the scale is `O(u · L · √N · M)`; for `None`, `β = N` and the scale is `O(u · L · N^1.5 · M)`. The previously proposed tighter per-element threshold `C₂ · u · L · |α_f · α_i| · N · M`, i.e. `C₂ · u · L · |β| · M`, is tighter than this derivation by a factor `√N`; it is not a consequence of the normwise model, is not used anywhere in the test plan, and is retained here only to record that it was rejected (F26). The implemented engineering threshold is the conservative form with `c_f + c_i` absorbed into `C₂ = 128` (§5.3). `β` in the tests is formed from the reported binary64 `ScaleFactor` values of the two operations, never from the mathematical ideals `1/N` or `1/√N` (F26, F05). For `N = 1` the round trip is the identity with scale factor exactly `1`, so it is exact. **No other length is asserted exact (F27)**: every general round-trip comparison, including power-of-two lengths where `α = 1/N` is exactly representable, uses the predeclared tolerance policy above, because the two transforms still contribute error. Exact comparisons remain only for specifically justified analytical fixtures (permutations, integer coordinates, the `N = 1` identity, exactly representable scale factors). The scaling-rounding term `u · |α · X̂[k]|` of §5 also applies.

**Parseval comparison tolerance (F16).** `S(output) = α² · N · S(input)` is checked as a **relative** comparison with tolerance `E_rel(N) = C₃ · u · L(N)`. Both sides are independently computed (one from the input, one from the output), each with compensated (Neumaier) summation of `re² + im²`, and each summand carries the transform error of §5 squared in magnitude. No claim is made that compensated summation is error-free.

**Conjugate-symmetry comparison tolerance (F16).** The residual `|X[k] − conj(X[(N − k) mod N])|` is the difference of two independently computed values, so its bound is the **sum** of two per-element bounds: `2 · E_abs(N, x, α)`. DC and Nyquist imaginary parts are bounded by one `E_abs(N, x, α)`. Comparison arithmetic is overflow-safe (§4).

**Real-reconstruction residual tolerances (F16, F20).** Two distinct quantities are kept separate and never conflated: the **input** conjugate-symmetry acceptance test is a comparison in **original input coefficient units** against the caller-supplied `context` tolerances (no model tolerance is applied to it), while the **output** imaginary-residual acceptance is in **normalized inverse-output units** and is governed by the model tolerance `E_abs(N, x, α)` of §5. The input symmetry residual is **not** described as scaled by the inverse normalization factor; see `T6-FOURIER-CONTRACTS.md` §4 for the full contract.

**Independent reference-computation error (F02).** The reference DFTs in `T6-TEST-PLAN.md` are `O(N²)` and are **not** negligible against the production error at the lengths where they are used. A naive reference accumulates `≈ N` terms per output, so its own absolute error is `O(u · N · M)`; measured, an independent compensated reference reached `7.8e-15 ≈ 1.1 · u · N` for `N ≤ 64`, `M = 1`. Two further reference requirements follow from the same analysis: (a) the reference must **reduce the twiddle angle** `2π k n / N` modulo `2π` before calling `Cos`/`Sin`, otherwise the argument itself carries up to `2π · N · u` of representation error, which at `N = 1024` is `≈ 7e-13` and would dominate; (b) the reference must use compensated summation. Test comparisons are `production − reference`, so the acceptance threshold must cover **both** errors; the constants above are sized for that, and the reference error is a stated component, not an after-the-fact adjustment.

**No exactness claims (F02, F16, F24).** The design does **not** claim correctly rounded FFT results, does not claim a value for `c_bt` or `c_bl`, does not claim a MathNet-specific proven error bound, does not claim that a logarithmic stage-count model alone bounds the Bluestein chirp construction, does not claim any accuracy figure for individual twiddle or chirp evaluations, does not claim `Math.Sqrt`/`Math.Cos`/`Math.Sin` are correctly rounded on any platform, and does not claim cross-platform bitwise equality. The determinism promise is scoped to fixed runtime, pinned provider implementation, input, and options.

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

Literal fixtures (F03, F17, independently specified):

```
N = 8 , ΔT = 0.5   ⇒ FrequencyResolution = 1 / (8 · 0.5) = 0.25
  SignedIndex        = 0, 1, 2, 3, -4, -3, -2, -1
  Frequency          = 0, 0.25, 0.5, 0.75, -1, -0.75, -0.5, -0.25
  CyclesPerSample    = 0, 0.125, 0.25, 0.375, -0.5, -0.375, -0.25, -0.125

N = 4 , ΔT = 0.25  ⇒ FrequencyResolution = 1 / (4 · 0.25) = 1
  SignedIndex        = 0, 1, -2, -1
  Frequency          = 0, 1, -2, -1
  CyclesPerSample    = 0, 0.25, -0.5, -0.25

N = 6 , ΔT = 2     ⇒ FrequencyResolution = 1 / 12   (not exactly representable; asserted by tolerance)
  SignedIndex        = 0, 1, 2, -3, -2, -1
  Frequency          = 0, 1/12, 1/6, -1/4, -1/6, -1/12   (only 0 and -1/4 exact)
  CyclesPerSample    = 0, 1/6, 1/3, -1/2, -1/3, -1/6     (only 0 and -1/2 exact)
```

The `N = 4` axis carries **negative** Nyquist (`-2`, i.e. `s(2) = 2 − 4 = −2`); the earlier draft's `0, 1, 2, -3` was a positive-Nyquist mis-mapping and is removed (F17). The `N = 6` fixture is likewise corrected in the same pass: `k = 3 = N/2` gives `s(3) = 3 − 6 = −3`, so the signed indices are `0, 1, 2, -3, -2, -1` (F17).

The `N = 4` axis carries **negative** Nyquist (`-2`, i.e. `s(2) = 2 − 4 = −2`); the earlier draft's `0, 1, 2, -3` was a positive-Nyquist mis-mapping and is removed (F17).

**FFT shift changes positions, not coordinates (F04).** `Shift` is defined by `output[j] = input[(j + h) mod N]` with `h = ⌈N/2⌉`, so the coefficient at output position `j` is original bin index `k = (j + h) mod N` and keeps the signed coordinate `s(k)` of that bin index. `InverseShift` is the exact inverse permutation `input[k] = output[(k − h) mod N]`. For `N = 8` (`h = 4`) the shifted positions hold original bins `4, 5, 6, 7, 0, 1, 2, 3` with signed coordinates `−4, −3, −2, −1, 0, 1, 2, 3`, which is increasing in frequency. Index arithmetic is overflow-safe: `j + h ≤ 2N − 2` can exceed `INT_MAX` for `N` near `2^30`, so the shift uses `long` intermediates or the branch form `j ≥ N − h ? j − (N − h) : j + h` (see `T6-IMPLEMENTATION-PLAN.md` §4.3).

## 8. Overflow, underflow, and extreme-scale behavior

**Input contract.** All elements finite. Any NaN or ±∞ fails with `fourier.non_finite_input` before the backend is called. Empty input fails with `fourier.empty_input`.

**Overflow.** Finite inputs can still overflow inside the transform: a radix-2 partial sum can reach `Σ|x[n]|`, which exceeds `DBL_MAX ≈ 1.7977e308` for large inputs. The vendor performs no overflow trapping, so `±Inf` and `NaN` can appear in the output. T6 validates every output element and fails with `fourier.non_finite_output`. **The engine never returns a non-finite coefficient.**

**Magnitude computation.** Where a magnitude is needed (utilities, symmetry residual), T6 uses the scaled form already used by T1 — `larger · √(1 + (smaller/larger)²)` — so the intermediate `re² + im²` cannot overflow. This is a reuse of the accepted `SpectralEstimator.CalculateMagnitude` strategy, not a new idea.

**Magnitude reuse is retained for the residual norm (F28, T6.3.0).** The symmetry decision forms
`rho = ComplexNorm(dr, di)` with exactly this scaled form, so `dr^2 + di^2` is never materialized;
what changes is that the **decision** compares `rho` against `tau` in binary64 rather than
comparing binary exponents.

**Underflow (F05, resolving Q-13).** Scaling by `1/N` or `1/√N` can flush a tiny nonzero coefficient to zero. T6 **accepts** scaling underflow to zero and reports it: the engine counts output elements whose magnitude was nonzero before the scaling pass and zero after it, and emits the warning `fourier.normalization_underflow` carrying that count in the result diagnostics. This is a property of the requested normalization rather than of a data window, which is why T6 does not mirror T1's windowing rejection. **No claim is made that underflow inside the vendor's own intermediates is detected** — only the underflow introduced by the TensorSpace scaling pass is observable.

**Extreme-scale limitation, stated as a limitation (F05).** Because the backend is always invoked unnormalized, its intermediates can overflow **even when the final mathematically normalized result would have been representable**: for `Forward` or `Orthonormal`, `Σ|x[n]|` may exceed `DBL_MAX` while `Σ|x[n]| / N` would not. Such a transform fails with `fourier.non_finite_output` rather than returning a scaled result. The engine does not scale inputs to a safe exponent range, does not use compensated or multiprecision accumulation, and does not detect intermediate overflow before it happens. Callers needing headroom must keep `N · max|x[n]|` comfortably below `DBL_MAX`. **No magnitude-based conservative preflight rejection is authorized (F05)**: the `Math.ILogB` preflight proposed in the first draft (Q-14) is **rejected**, not deferred, because it would reject valid requests whose normalized results are representable.

**Denormals.** Subnormal intermediates are neither promoted nor rejected; results may be subnormal. No flush-to-zero behavior is claimed or relied upon.

## 9. Backend numerical behavior (verified, must be documented to callers)

1. **Twiddles are computed per butterfly**, via `Complex.Cos`/`Complex.Sin` of a rounded exponent argument — there is no precomputed twiddle table in the managed radix-2 path. The radix-2 exponent is `exponentSign · k · π / levelSize`, so every angle is bounded by `π` and no argument-reduction problem exists on that path. **No accuracy figure is claimed for an individual twiddle** (F24); their accumulation is inside the `c` constant of §5.
2. **Non-power-of-two lengths use Bluestein**, with internal length `m = CeilingToPowerOfTwo(2N − 1)`, three length-`m` radix-2 transforms, a chirp sequence built from `exp(i π k² / N)`, and a final `(1/m) · conj(sequence[i]) · a[i]` combine. Extra rounding and larger temporaries are inherent.
3. **`BluesteinSequenceLengthThreshold = 46341`** switches the chirp index expression to avoid `int` overflow in `k²`. Above that length the vendor's arithmetic form changes, which is a numerical discontinuity to note if such lengths are ever exercised.
4. **Provider isolation (F01, F24).** T6 never calls `FourierTransformControl.UseManaged()` and never reads `FourierTransformControl.Provider`. It holds a **privately constructed** `ManagedFourierTransformProvider` (`new ManagedFourierTransformProvider()`) and calls its `Forward`/`Backward` methods directly with `FourierTransformScaling.NoScaling`. The vendor also exposes a lazily created singleton accessor `ManagedFourierTransformProvider.Instance`; T6 does **not** use that accessor. A probe against the installed 5.0.0 package confirmed a privately constructed object is a **distinct** object from the singleton (`p1 == p2` false, `p1 == Instance` false), and that both report `ToString() == "Managed"`. Isolation is therefore **structural**, not identity-based: the class carries no mutable instance state (its transform methods delegate to static methods and `InitializeVerify()`/`FreeResources()` are empty by source), so a private instance and the singleton compute the same values, and neither reads the provider global. A native MKL Fourier provider selected by unrelated code in the same process therefore cannot change T6's numerics. The residual process-global dependency is `MathNet.Numerics.Threading.CommonParallel`, used by the radix-2 parallel path for `N ≥ 1024` and by Bluestein; it affects scheduling, not results, and **complete isolation from shared vendor parallel infrastructure is not claimed** (see `T6-IMPLEMENTATION-PLAN.md` §9).
5. **The vendor mutates its input array in place.** T6 always dispatches on a private copy.
6. **`Fourier.Forward` without an options argument applies `1/√N`** (`FourierOptions.Default` selects `SymmetricScaling`), not identity. T6 never calls `Fourier.Forward` or `Fourier.Backward`; it calls the private provider instance with `FourierTransformScaling.NoScaling` (F01, F11).
7. **No mixed-radix Cooley–Tukey path exists** in the managed provider; every non-power-of-two length goes through Bluestein.

### 9.4 Measured backend behavior (informational only)

From a throwaway probe against the installed MathNet.Numerics 5.0.0 package (`net10.0`), comparing the managed provider against an independent compensated, angle-reduced reference (complex-exponential fixture, `M ≈ 1`, `u = 1.1102e-16`). Ratios are measured error divided by the **corrected** model factor; they are measurements, not bounds, and are not used to define any tolerance.

| Path | Lengths probed | max per-element ratio vs `u·L·N·M` | max normwise ratio vs `u·L·√N·‖x‖₂` |
|---|---|---|---|
| radix-2 | 8, 16, 128, 1024, 4096 | 0.13 | 0.81 |
| Bluestein | 17, 100, 1023, 1025, 2047, 3001, 4095, 4097, 8191 | 17.2 | 3.3e2 |

Absolute forward errors ranged from `4.44e-16` (`N = 8`) to `4.55e-10` (`N = 8191`); round-trip absolute errors from `8.88e-16` (`N = 1024`) to `1.16e-12` (`N = 8191`); Parseval relative error at most `3.1e-15`. **Round-trip ratios are not restated (F26).** The earlier draft divided the round-trip measurements by `u·L·N·M`, the single-transform per-element denominator, which is inconsistent with the round-trip model of §5 whose conservative per-element factor is `u·L·|β|·√N·M`. Recomputing the two reported endpoint errors against the corrected denominator (round-trip-safe mode, `β = 1`, `M ≈ 1`) gives `8.88e-16 / (u·11·32) = 0.023` at `N = 1024` and `1.16e-12 / (u·17·90.5) = 6.8` at `N = 8191`, both inside `C₂ = 128`; the earlier `0.064` figure mixed denominators across lengths and is removed. The normwise ratios are larger than the per-element ratios because `‖e‖₂ ≈ √N · RMS(e)` while the per-element ratio uses `max|e|`; that is why 2-norm acceptance is **derived** from the per-element threshold (§5) rather than asserted with its own constant. The chirp angle term `π · N · u` is `5.71e-12` at `N = 8191`, about `1.3%` of the measured absolute error `4.55e-10` — consistent with the `N` factor of the per-element model, and still not a proof of a bound. No ordering law between the paths is implied (§5).

## 10. What is not claimed

- No correctly rounded or minimal-error FFT.
- No accuracy figure (such as "approximately one ulp") is claimed for individual twiddle or chirp evaluations; measured twiddle behavior is informational only (F24).
- No claim that a logarithmic stage-count model alone establishes a proven error bound for MathNet's Bluestein chirp construction (F16).
- No claim that Bluestein error is greater than, less than, or equal to radix-2 error.
- No claim that `Math.Sqrt`, `Math.Cos`, or `Math.Sin` are correctly rounded on any platform, and no claim that a composition of individually correctly rounded operations is itself correctly rounded.
- No bitwise equality across platforms, runtimes, or providers.
- No bounded cancellation latency inside a transform.
- No peak-live memory or cumulative-allocation guarantee — estimates are operation-owned engineering estimates, in the same sense as the accepted T1–T5 formulas.
- No hidden normalization, padding, windowing, smoothing, or detrending anywhere in the engine.

## 11. T6.2 numerical record (frequency utilities)

Implemented at `046f748fc2e22958239768aa24bfa62560e408fd`; evidence in `T6.2-VALIDATION.md`.

- **Index arithmetic is exact.** `s(k)`, `p(k)` and the two shift mappings use integer arithmetic only, so every index relationship (`p(p(k)) = k`, opposite signed indices for non-self-paired bins, `s(N-1) = -1`, even-length Nyquist at `-N/2`) is exact and asserted with literal values. No floating-point equality is used to decide DC, Nyquist or partnership.
- **`CyclesPerSample` is one division.** `(double)s(k) / (double)N` — a single correctly rounded division, so it is exact when `N` is a power of two and within half an ulp otherwise.
- **Frequency resolution is T1's, unchanged (I-12, F43).** `SpectralFrequencyResolution.Calculate(length, sampleInterval)` is called, not reimplemented and not modified; its exponent-scaled form keeps the mantissa reciprocal in the normal range. The axis constructor first requires the published `FrequencyResolution` to be **finite and positive** (F46) and then requires it to be **numerically equal** (`==`) to a fresh derivation, so a drifted value cannot be published. The comparison is numeric rather than bitwise: `+0.0` and `-0.0` are excluded by the positivity rule and no other representable value is numerically equal but bit-distinct, so the two readings coincide for every accepted resolution.
- **Physical coordinates are one ordinary binary64 multiply (F43).** `Frequency[k] = (double)SignedIndex[k] * FrequencyResolution`. Every supported signed index converts to `double` exactly (`|s(k)| <= 2^28 < 2^53`), so the coordinate contract is exactly that product and is asserted bitwise against it. A non-finite product is rejected with `fourier.non_finite_output` naming the first offending bin and no partial axis is published. No exponent-scaled product helper exists. The `N = 6, ΔT = 2` fixture is asserted within a predeclared `1e-16` relative tolerance because the **stored resolution** is itself rounded (`1/12` is not representable), not because of the multiply; exact equality is claimed for integer coordinates, dyadic fixtures, `+0.0` bit patterns, permutations and the product identity above. No correctly-rounded evaluation of the whole mathematical expression `s/(N·ΔT)` is claimed.
- **Non-finite coordinates are rejected; nonzero underflow is impossible (F43).** For nonzero integer `s` and finite positive representable resolution `df`, `abs(s * df) >= df > 0`, so a nonzero coordinate cannot flush to zero. A subnormal resolution is accepted and produces genuine nonzero coordinates. The previous exponent-scaled helper that could flush such products was removed, so there is no underflow limitation to document.
- **Measured representability boundary (binary64, `DBL_MAX = 1.7976931348623157E+308`):** `N = 8, ΔT = 2.8e-309` accepted with resolution `4.464285714285712E+307` and all eight coordinates finite (`F[4] = -1.7857142857142848E+308`); `N = 8, ΔT = 2.7e-309` has a finite positive resolution but the coordinate at bin `4` is not representable → `fourier.non_finite_output`; `N = 8, ΔT = 1e-309` has resolution `1.2499999999999976E+308` and the first non-finite coordinate is at bin `2` (asserted in the message); `N ∈ {1,2,8}` with `ΔT ∈ {5e-310, 1e-311, double.Epsilon}` gives resolution `+Inf` → `fourier.frequency_resolution_invalid`; `N = 1, ΔT = 1.7e308` gives the finite **subnormal** resolution `5.88235294117647E-309` and is accepted. **Subnormal resolution with `N > 1` (F43):** `N = 2, ΔT = 1.7e308` gives resolution `2.941176470588236E-309` and `F[1] = -2.941176470588236E-309`; `N = 3, ΔT = 1.7e308` gives resolution `1.96078431372549E-309` with `F[1] = +1.96078431372549E-309` and `F[2] = -1.96078431372549E-309`.
- **Checked estimate arithmetic stays representable across the supported range (F45, F49).** At the limit `N = 2^29`, the axis estimates are `7·N + 19 + 2U = 3,758,096,415` work units (with `U = 6`) and `20·N + 1024 = 10,737,419,264` bytes, and the permutation estimates are `6·N + 13 = 3,221,225,485` work units and `16·N + 512 = 8,589,935,104` bytes; all are computed in `long` with checked arithmetic and asserted at the boundary, so no overflow failure code is reachable inside the supported length range.
- **No vendor call is involved.** T6.2 performs no FFT, so no MathNet numerical behavior, no uninterruptible-call caveat and no `CommonParallel` dependency applies to these operations.
