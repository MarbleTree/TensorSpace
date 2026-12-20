# T7 Curve Fitting Test Plan (T7.0 design — no implementation)

**Status:** design only, refined by T7.0-R1 (`T7.0-REVIEW-REFINEMENT.md`). Fixtures and tolerances are predeclared before any production code exists. No tolerance is tuned to production output.
**Baseline:** `9a1c4a7e77ba25c7444c1596ab1041d3d685af7b`.

## 1. Reference strategy (the production backend is never the sole reference)

Three independent reference families, each justified separately:

1. **Analytic closed-form** — fixtures whose coefficients are known in closed form (exact lines, constants, hand-built polynomials, symmetric designs). Highest confidence; used for tight-bound cases (never bitwise — F114).
2. **Independent high-precision computation** — arbitrary-precision (≥ 60 significant digits) normal-equations solution computed offline (e.g. Python `mpmath`/`fractions`), serialized as fixtures. Independent of the production backend and of Math.NET.
3. **Independent structural/algorithmic reference** — a deliberately simple `O(N·p²)`/`O(N²)` reference (e.g. explicit Gram matrix + a separate small solver) used only where `κ(A_s)² ≤ 2⁴⁰`, never near rank deficiency.

The production QR+SVD-of-`R` kernel is **not** used to generate expected values.

## 2. Concrete reproducible fixtures (F114 — replaces the abstract catalogue)

Each fixture lists explicit input arrays, the expected **normalized-basis** coefficients (computed offline by an independent ≥ 60-digit reference, **not** by the production kernel), residuals, rank, a condition estimate, the expected failure code, and a **fixture-derived absolute tolerance** recorded before implementation. **No coefficient fixture asserts bitwise equality** — QR + SVD-of-`R` does not recover mathematically representable coefficients bitwise (F114). Normalization convention: `x₀ = xmin + (xmax−xmin)/2`, `s = (xmax−xmin)/2`.

| ID | Stage | Inputs (x, y) | Expected normalized ĉ | Residuals | Rank / κ | Expected outcome |
|---|---|---|---|---|---|---|
| L1 | T7.1 | x=[0,1,2,3,4], y=[3,5,7,9,11] (y=3+2x) | x₀=2,s=2 ⇒ ĉ=[7,4] | ≈0 (within τ) | 2 / modest | success |
| C1 | T7.1 | x=[1,2,3,4], y=[5,5,5,5] | x₀=2.5,s=1.5 ⇒ ĉ=[5,0] | ≈0 | 2 / modest | success; SST=0 ⇒ R² `MathematicallyUndefined` |
| P1 | T7.2 | x=[0,1,2,3,4], y=[1,2,1,-2,-7] (y=1+2x−x²) | x₀=2,s=2 ⇒ ĉ=[1,-4,-4] | ≈0 | 3 / modest | success |
| OFF1 | T7.2 | x=[1e9,1e9+1,1e9+2], y=[3,5,7] | x₀=1e9+1,s=1 ⇒ ĉ=[2000000005,2] | ≈0 | 2 / modest | success (normalized stays bounded; expanded original would degrade) |
| RDEF1 | T7.1 | x=[1,1,1,1], y=[2,3,4,5] | — | — | 1 < p=2 | `curve.rank_deficient` (degenerate range, d≥1) |
| UDEF1 | T7.2 | x=[0,1], y=[1,2], d=2 (p=3) | — | — | N=2 < p=3 | `curve.insufficient_samples` |
| COND1 | T7.2 | clustered x, high d (κ > 2²⁶) | — | — | κ > 2²⁶ | `curve.ill_conditioned` (Reject); warning (AllowWithWarning) |
| DER1 | T7.3 | P1 model, evaluate f′,f″ at x=2 | f′(2)=−2, f″(2)=−2 (analytic) | — | — | within τ tracking 1/s,1/s² |
| EXT1 | T7.3 | L1 model, evaluate at x=10 | — | — | — | `curve.extrapolation_not_allowed` (false); value + `curve.extrapolation_evaluated` (true) |
| OVF1 | T7.3 | y near ±DBL_MAX / s subnormal derivative | — | — | — | `curve.numerical_failure` (non-representable); `curve.nonzero_underflow` warning |
| CXL1 | T7.1 | cancel mid-fit / tiny budget | — | — | — | `curve.cancellation_requested` / `curve.resource_budget_exceeded`; no partial publication |

Tolerances: coefficient/residual fixtures use a fixture-derived absolute bound `τ(N,d)` (reference contributes no meaningful error at 60 digits; `τ` is the implementation's construction + normalization + factorization error). Rank/condition classification fixtures carry their **margin** from the strict `>` threshold in the fixture source. Derivative fixtures track the `1/s`, `1/s²` scaling in `τ`.

## 3. Classification fixtures (rank/condition)

Each classification fixture records its **margin** (distance from the rank/condition threshold) in the fixture source before implementation, so classification is independent of reference error. Boundary fixtures sit strictly on the accepted side of the strict `>` comparisons.

## 4. Cross-platform and consumer validation (T7.4)

- Windows and Ubuntu CI both green; no cross-platform bitwise equality asserted.
- Isolated NuGet package-consumer validation: a separate consumer project depending only on the published TensorSpace package compiles and runs the public surface (no workspace-internal access).
- Scientific-consumer integration: a consumer that fits a measured series and reports diagnostics, with no forecasting/prediction implied.

## 5. Test-source discipline

Every test comment states which tier it exercises (theoretical model / engineering threshold / measured behavior). No test asserts production-vs-reference bitwise equality or cross-platform equality. **All coefficient/residual fixtures assert predeclared absolute bounds, never bitwise** (F114: QR does not recover representable coefficients bitwise).
