# T7 Curve Fitting Numerical Specification (T7.0 design — no implementation)

**Status:** design only, refined by T7.0-R1, **T7.0-R2** and **T7.0-R3** (`T7.0-R3-REVIEW-REFINEMENT.md`). No production code exists; no tolerance below is tuned against any production output. Every constant is **predeclared** and justified from theory and independent references.
**Baseline:** `9a1c4a7e77ba25c7444c1596ab1041d3d685af7b`. **T7.0-R2 reviewed baseline:** `426696e9f0357062f2b719a843fbb150b848f668` (CI #138, run 50609371434, Windows job 156161987702, Ubuntu job 156161987772 — 990/990 on both platforms).

## 1. Definitions

Given observations `(x[i], y[i])`, `i = 0..N-1`, a degree-`d` polynomial fit has `p = d + 1` parameters. The abscissa is normalized `x̂[i] = (x[i] − x₀)/s`, where `x₀` is the **sign-aware midpoint** of `[xmin, xmax]` and `s = max(|xmin − x₀|, |xmax − x₀|)` is the **maximum distance from the center to either endpoint** (D-5/F119; the former unconditional `xmin + (xmax − xmin)/2` center and half-range scale are withdrawn in §4). The design is `A[i, j] = φⱼ(x̂[i])`, `j = 0..d`, with `φⱼ` the normalized monomial basis (D-1). The column-normalized design is `A_s = A·diag(‖Aⱼ‖₂⁻¹)`.

## 2. Solver selection — QR vs SVD vs normal equations (Q-2)

| Method | Solve | Rank/condition source | Assessment |
|---|---|---|---|
| **Thin QR + SVD-of-`R`** | `A_s = QR` (thin), `c = Qᵀy` back-substituted through `R`; rank/condition from `Svd(R, computeVectors:false)`. | Singular values of `A_s` (equivalently of the square triangular `R`, since `Q` has orthonormal columns). | **Selected.** Reuses the accepted Math.NET dependency and the accepted conditioning semantics; no new dependency; rank deficiency stays a failure. |
| **Full SVD** | `A_s = UΣVᵀ`, `c = V·diag(σ⁻¹)·Uᵀy`. | Direct singular values of `A_s`. | **Deferred.** Would enable a minimum-norm solution for rank-deficient systems, but changes the accepted "rank deficiency is always a failure" policy and adds a distinct numerical path. |
| **Normal equations** | Solve `(AᵀA)c = Aᵀy`. | `κ(AᵀA) = κ(A)²`. | **Rejected.** Squaring the condition number loses roughly half the significant digits; not selected for implementation convenience. Recorded with this evidence. |

The Gram-matrix route (`sqrt(eig(A_sᵀA_s))`) is **never authoritative** for small singular values near rank deficiency (mirrors T2.6 F59): it squares `κ`, so near rank deficiency the small singular values have no correct significant digit. It is permitted only as a cross-check where `κ(A_s)² ≤ 2⁴⁰`.

## 3. Rank and conditioning (reused verbatim from the accepted kernel)

- `MachineEpsilon = 2.2204460492503131e-16` (≈ 2⁻⁵²).
- `RankTolerance = max(N, p) · MachineEpsilon · σ_max`; rank count is strict `σⱼ > RankTolerance`.
- `ConditionNumber = σ_max / σ_min`; `IllConditioningThreshold = 1/√MachineEpsilon = 2²⁶ = 67 108 864`; rejection is strict `κ > threshold` (equality accepted).
- `σ_min == 0` produces a non-finite condition; a **non-finite singular value is rejected `curve.numerical_failure` before rank classification** (F119), and rank deficiency is decided before the condition division, so `+Infinity` is never published as an available metric.

## 4. Representation and conditioning (D-1, F111)

**Normalized representation is preferred over expanded original-coordinate coefficients.** For large coordinate offsets (e.g. `x ≈ 1e9`) and narrow ranges, expanded monomial coefficients in original coordinates are catastrophically ill-conditioned: the design columns `x⁰, x¹, …, xᵈ` become nearly linearly dependent and coefficient recovery loses digits. Normalizing `x̂` before building the basis improves the practical spread of design columns. **The earlier claim that normalization "bounds `κ(A_s)`" is withdrawn** — normalization does not guarantee bounded conditioning; conditioning is reported empirically through `ConditionNumber` and (T7.2) singular-value retention, never asserted as a bound.

- **Basis (D-1):** normalized monomial `φⱼ(x̂) = x̂ʲ` only. Chebyshev is deferred and not published.

**Overflow-aware normalization (F111/F119):**

* **Sign-aware center:** `x₀ = (xmin < 0 && xmax > 0) ? (xmin + xmax)/2 : xmin + (xmax − xmin)/2`. For opposite signs the sum cannot overflow (its magnitude is at most `max(|xmin|, |xmax|)`); for equal signs the difference is bounded by the range. The unconditional `xmin + (xmax − xmin)/2` form and the half-range scale are **withdrawn**: both overflow for opposite maximum finite values.
* **Scale:** `s = max(|xmin − x₀|, |xmax − x₀|)` — the maximum distance from the center to either endpoint, **not** a half-range. `s` is validated **finite and strictly positive** before use.
* **Post-normalization validation:** each `x̂[i] = (x[i] − x₀)/s` is checked finite with `|x̂[i]| ≤ 1`. A non-finite center, a non-finite or non-positive scale, or a non-finite normalized coordinate ⇒ `curve.numerical_failure` (no clamp, no silent fallback).
* **Degenerate range** (`xmax == xmin`, so `s == 0`): for `d ≥ 1` the design is rank deficient ⇒ **`curve.rank_deficient`** (F119 — identical coordinates at degree ≥ 1 are a rank failure, not `curve.insufficient_samples`). For `d == 0` (T7.2) the convention `x₀ = xmin, s = 1` applies, so `x̂ ≡ 0`.

Predeclared normalization fixtures (independently derived, not production output):

| Fixture | `xmin`, `xmax` | `x₀` | `s` | Outcome |
|---|---|---|---|---|
| NORM-OPPOSITE-MAX | `−DBL_MAX`, `+DBL_MAX` | `0` (opposite-sign sum is exactly `0`) | `DBL_MAX` | fit proceeds; `x̂ ∈ [−1, 1]` |
| NORM-SUBNORMAL-SPAN | `0`, `5e−324` (minimum positive subnormal) | `0` (half of `5e−324` rounds to `0`) | `5e−324` (positive, subnormal, finite) | fit proceeds; derivative scaling overflows ⇒ `curve.numerical_failure` on the derivative only |
| NORM-ADJACENT | `1.0`, `nextUp(1.0) = 1.0000000000000002` | `1.0` (half-ULP ties round to even) | `2.2204460492503131e−16` (one ULP) | fit proceeds; `x̂ ∈ {0, 1}` |
| NORM-LARGE-OFFSET | `1e9`, `1e9 + 2` | `1e9 + 1` | `1` | fit proceeds; `x̂ ∈ {−1, 0, 1}` |
| NORM-DEGENERATE | `1.0`, `1.0` | `1.0` | `0` | `curve.rank_deficient` for `d ≥ 1` |

**Response scaling:** the dependent column is scaled by `ymax = max|y[i]|` before the solve (mirrors accepted observation scaling); coefficients are rescaled back to **normalized-basis coefficients** through a **curve-local** overflow-aware rescaling helper (§4c). **All-zero response** (`ymax == 0`): the scaling factor is defined as `1` (no division by zero); the fit yields all-zero coefficients with rank/condition from the design alone.

**Column normalization:** each design column is divided by its Euclidean norm (accepted scaled-`sumSquares` recurrence). A **zero-norm column** (e.g. the `x̂¹` column when all `x̂ = 0`) cannot be divided and is treated as a rank-deficient design ⇒ `curve.rank_deficient` for `d ≥ 1`.

**§4c Curve-local overflow-aware rescaling helper (F126).** The harmonic `TryScaleProductQuotient` is `private static` inside `HarmonicRegressor` and is **not** reachable from, and must not be duplicated as public API of, the curve layer. The curve layer defines its own `CurveFitting`-local helper `TryRescaleProductQuotient(scale, coefficient, divisor, out result)` implementing the same numerical approach: reject non-finite operands, a negative `scale` or a non-positive `divisor`; short-circuit `scale == 0 || coefficient == 0` to exactly `0` (this is the F120 zero-derivative path); decompose with `Math.ILogB` into mantissa/exponent, form `mantissa = scaleM · coeffM / divM` and `exponent = eScale + eCoeff − eDiv`, renormalize the mantissa into `[1, 2)`, and recombine with `Math.ScaleB`; accept only a finite non-zero result. No accepted harmonic behavior is modified, and the harmonic helper is not called.

**Coefficient recovery:** the solve runs in the (coordinate-normalized, column-normalized, response-scaled) space; coefficients are rescaled back to **normalized-basis coefficients** (undo column normalization and response scaling) through the curve-local helper above and stored with `(x₀, s)`. Expanded original-coordinate coefficients are never published.

**Rank/condition failure precedence (fixed, F119):** (1) any **non-finite singular value** ⇒ `curve.numerical_failure`, rejected **before** rank classification; (2) rank deficiency (`σⱼ ≤ max(N,p)·ε·σ_max` for some `j < p`) ⇒ `curve.rank_deficient`, decided **before** the condition division so `+Infinity` is never published; (3) ill-conditioning (`κ = σ_max/σ_min > 1/√ε`, strict) ⇒ `curve.ill_conditioned` under `Reject`, warning under `AllowWithWarning`.

## 5. Evaluation and derivative error model (T7.3)

- Evaluation uses **Horner's rule** on the normalized basis with a scaled compensated accumulator (mirrors `ScaledCompensatedSum`); each accumulation step is representability-checked.
- First derivative in original units: `f′(x) = f̂′(x̂)/s`; second: `f″(x) = f̂″(x̂)/s²`, where `f̂′`, `f̂″` are the normalized-basis derivatives. **Overflow-aware product/quotient scaling is a mandatory T7.3 design obligation (F120):** the implementation must not precompute `1/s` (or `1/s²`) and multiply, because the inverse scale can be non-representable while the quotient itself is representable. **An unrepresentable inverse scale does not imply an unrepresentable derivative.** The quotients are formed by the curve-local helper of §4c (scale `1`, coefficient `f̂′`, divisor `s`), and `s²` is likewise formed overflow-aware, as `(f̂″/s)/s` rather than `f̂″/(s·s)`. The helper's zero short-circuit is what makes a structurally zero derivative exactly `0` for every finite `s` (F120/F125).
- **Zero-derivative cases are handled explicitly:** when the derivative polynomial evaluates to exactly `0` (a constant model, or `f̂′(x̂) == 0` at a stationary point), the published derivative is exactly `0` for every finite `s`, including subnormal `s` whose reciprocal overflows. No scaling is attempted on a zero numerator.
- Overflow/underflow: a non-representable intermediate or result ⇒ `curve.numerical_failure`; a nonzero rounding to zero ⇒ `curve.nonzero_underflow` warning. No magnitude-based preflight rejection is authorized (mirrors `ADR-T6-001` Q-14).

## 5b. Authoritative T7.1 residual RMS (F118 — coordinate-independent path)

`ResidualRootMeanSquare = √(Σ r[i]² / N)` over `ResidualValues`, computed with the accepted exact primitives applied **directly to the residual array**:

* exact SSE: `FixedBinary64Math.TryAddSquare(Span<ulong> sumSquares, double value)` accumulating `r[i]²` into a `MomentLimbCount = 67` limb buffer — the same accumulation used internally by the accepted `ResidualDescriber` and `DescriptiveStatisticsAnalyzer`;
* exact conversion: `FixedBinary64Math.TryRoundSquareRootRatioToDouble(ReadOnlySpan<ulong> numerator, ulong denominator, Span<ulong> workspace, out double result)`, called with `numerator = SSE`, `denominator = N` — a single correctly rounded `√(SSE/N)`;
* no `SampledSeries` wrapper, **no synthetic `TimeAxis`**, and **no `HarmonicFitResult`** is constructed (F118). The path is coordinate-independent by construction: it consumes only residual values, so arbitrary input coordinates, order and units cannot affect it.

`Σ r[i] = 0` is **not** asserted — coordinates are irregular and residuals are not centered by construction. MAE is available from the same buffer family (`FixedBinary64Math.TryAddAbsoluteValue` + `TryRoundRationalToDouble`) and SST/R² from `TryAddProduct`/`TrySubtract`/`TryRoundSignedRationalToDouble`, but neither is published as a `CurveFitResult` field in T7.1: extended goodness-of-fit and source-verification integration are T7.4 obligations with explicit coordinate, unit, ordering and identity semantics (F118).

## 6. What is not claimed

No correctly rounded fit, no universally proven error bound for arbitrary designs, no cross-platform bitwise equality, no ordering law between QR-of-normalized and any alternative, no transcendental correct-rounding claim.

## 7. Test tolerances and their justification (predeclared, T7.4)

| Comparison | Tolerance | Justification |
|---|---|---|
| Coefficients vs an analytic closed-form reference (exact linear/constant fixtures) | fixture-derived absolute bound, **not bitwise** | QR + SVD-of-`R` does **not** recover mathematically representable coefficients bitwise (F114); the residual is the factorization/back-substitution error, bounded per fixture |
| Fitted/residual values vs reference (in-domain evaluation) | fixture-derived absolute bound | evaluation is Horner on normalized coefficients; not asserted bitwise |
| Coefficients vs an independent high-precision (≥ 60-digit) reference | fixture-derived absolute bound `τ(N, d)` | reference contributes no meaningful error at 60 digits; the bound is the implementation's design-construction, normalization and factorization error |
| Coefficients vs an **analytic** closed-form reference | absolute `‖ĉ − c‖ ≤ 2⁻⁴⁵ · σ_max`-scaled bound where components are individually bounded | mirrors the accepted T2.6 singular-value rule; relative tolerance not used for small values |
| Rank-threshold classification fixtures | no tolerance; the **fixture** carries the margin (recorded per fixture before implementation) | classification must be independent of reference error |
| Derivatives vs analytic derivative of the reference polynomial | fixture-derived bound tracking `1/s`, `1/s²` | derivative scaling is part of the error model |
| Gram-matrix route | cross-check only, permitted only where `κ(A_s)² ≤ 2⁴⁰` | never authoritative near rank deficiency |

Three tiers are kept distinct in every test source comment: theoretical model (unspecified backend constant), engineering threshold (predeclared constants), measured backend behavior (informational only). No test asserts bitwise equality between production and a reference, nor across platforms.
