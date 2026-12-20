# T7 Curve Fitting Numerical Specification (T7.0 design — no implementation)

**Status:** design only. No production code exists; no tolerance below is tuned against any production output. Every constant is **predeclared** and justified from theory and independent references.
**Baseline:** `9a1c4a7e77ba25c7444c1596ab1041d3d685af7b`.

## 1. Definitions

Given observations `(x[i], y[i])`, `i = 0..N-1`, a degree-`d` polynomial fit has `p = d + 1` parameters. The abscissa is normalized `x̂[i] = (x[i] − x₀)/s` (Q-4: `x₀` midpoint, `s` half-range proposed). The design is `A[i, j] = φⱼ(x̂[i])`, `j = 0..d`. The column-normalized design is `A_s = A·diag(‖Aⱼ‖₂⁻¹)`.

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
- `σ_min == 0` ⇒ non-finite condition ⇒ `curve.numerical_failure`; rank deficiency is decided **before** the condition division, so `+Infinity` is never published as an available metric.

## 4. Representation and conditioning (Q-1)

**Normalized representation is preferred over expanded original-coordinate coefficients.** For large coordinate offsets (e.g. `x ≈ 1e9`) and narrow ranges, expanded monomial coefficients in original coordinates are catastrophically ill-conditioned: the design columns `x⁰, x¹, …, xᵈ` become nearly linearly dependent, `κ(A)` grows, and coefficient recovery loses digits. Normalizing `x̂` into a bounded range before building the basis keeps the design columns comparable and bounds `κ(A_s)`.

- **Option A — normalized monomial** `φⱼ(x̂) = x̂ʲ`: coefficients interpretable in the normalized coordinate; still grows in `κ` with `d`.
- **Option B — Chebyshev** `φⱼ(x̂) = Tⱼ(x̂)`: best-conditioned, stable evaluation/differentiation by recurrence; coefficients are not textbook polynomial coefficients.

**Limitations stated:** the normalized representation does not claim a universally proven error bound for arbitrary high-degree designs; conditioning is reported empirically through `ConditionNumber` and (T7.2) singular-value retention, not asserted as a bound.

## 5. Evaluation and derivative error model (T7.3)

- Evaluation uses **Horner's rule** on the normalized basis with a scaled compensated accumulator (mirrors `ScaledCompensatedSum`); each accumulation step is representability-checked.
- First derivative in original units: `f′(x) = (1/s)·f̂′(x̂)`; second: `f″(x) = (1/s²)·f̂″(x̂)`, where `f̂′`, `f̂″` are the normalized-basis derivatives. The `1/s`, `1/s²` factors are the derivative scaling and are part of the contract.
- Overflow/underflow: a non-representable intermediate or result ⇒ `curve.numerical_failure`; a nonzero rounding to zero ⇒ `curve.nonzero_underflow` warning. No magnitude-based preflight rejection is authorized (mirrors `ADR-T6-001` Q-14).

## 6. What is not claimed

No correctly rounded fit, no universally proven error bound for arbitrary designs, no cross-platform bitwise equality, no ordering law between QR-of-normalized and any alternative, no transcendental correct-rounding claim.

## 7. Test tolerances and their justification (predeclared, T7.4)

| Comparison | Tolerance | Justification |
|---|---|---|
| Exact linear/constant fixtures with representable coefficients | **bitwise** | the contract establishes exact floating-point behavior for those inputs |
| Coefficients vs an independent high-precision (≥ 60-digit) reference | fixture-derived absolute bound `τ(N, d)` | reference contributes no meaningful error at 60 digits; the bound is the implementation's design-construction, normalization and factorization error |
| Coefficients vs an **analytic** closed-form reference | absolute `‖ĉ − c‖ ≤ 2⁻⁴⁵ · σ_max`-scaled bound where components are individually bounded | mirrors the accepted T2.6 singular-value rule; relative tolerance not used for small values |
| Rank-threshold classification fixtures | no tolerance; the **fixture** carries the margin (recorded per fixture before implementation) | classification must be independent of reference error |
| Derivatives vs analytic derivative of the reference polynomial | fixture-derived bound tracking `1/s`, `1/s²` | derivative scaling is part of the error model |
| Gram-matrix route | cross-check only, permitted only where `κ(A_s)² ≤ 2⁴⁰` | never authoritative near rank deficiency |

Three tiers are kept distinct in every test source comment: theoretical model (unspecified backend constant), engineering threshold (predeclared constants), measured backend behavior (informational only). No test asserts bitwise equality between production and a reference, nor across platforms.
