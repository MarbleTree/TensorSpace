# T7 Curve Fitting Test Plan (T7.0 design — no implementation)

**Status:** design only. Fixtures and tolerances are predeclared before any production code exists. No tolerance is tuned to production output.
**Baseline:** `9a1c4a7e77ba25c7444c1596ab1041d3d685af7b`.

## 1. Reference strategy (the production backend is never the sole reference)

Three independent reference families, each justified separately:

1. **Analytic closed-form** — fixtures whose coefficients are known in closed form (exact lines, constants, hand-built polynomials, symmetric designs). Highest confidence; used for exact/bitwise and tight-bound cases.
2. **Independent high-precision computation** — arbitrary-precision (≥ 60 significant digits) normal-equations solution computed offline (e.g. Python `mpmath`/`fractions`), serialized as fixtures. Independent of the production backend and of Math.NET.
3. **Independent structural/algorithmic reference** — a deliberately simple `O(N·p²)`/`O(N²)` reference (e.g. explicit Gram matrix + a separate small solver) used only where `κ(A_s)² ≤ 2⁴⁰`, never near rank deficiency.

The production QR+SVD-of-`R` kernel is **not** used to generate expected values.

## 2. Fixture catalogue (≥ the required coverage)

| Group | Fixture | Expected |
|---|---|---|
| Exact linear | `y = 3 + 2x`, representable coefficients | bitwise intercept/slope |
| Constant response | `y = c` (all equal) | intercept `c`, slope `0`; `SST = 0` ⇒ `R²` mathematically undefined |
| Exact polynomial | `y = 1 + 2x − x²` etc. | coefficients vs analytic reference |
| Irregular spacing | non-uniform x | matches independent reference |
| Repeated coordinates | duplicate x values | fit defined; rank/condition reported |
| Noisy observations | analytic + noise | coefficients within predeclared bound; SSE/RMS/MAE via single authorities |
| Exactly determined | `N = p` | rank `= p`; solve path |
| Overdetermined | `N ≫ p` | least-squares path |
| Rank-deficient | duplicate/dependent columns | `curve.rank_deficient` (or `curve.insufficient_samples` when `N < p`) |
| Underdetermined | `N < p` | `curve.insufficient_samples` |
| Large coordinate offsets | `x ≈ 1e9`, narrow range | normalized representation stays conditioned; expanded would not |
| Narrow coordinate ranges | `x ∈ [a, a+ε]` | rank/condition reported; not silently accepted |
| Poorly conditioned designs | high `d`, clustered x | `curve.ill_conditioned` under `Reject`; warning under `AllowWithWarning` |
| Derivative correctness | analytic derivative of the reference polynomial | first/second derivatives within bound tracking `1/s`, `1/s²` |
| Extrapolation policy | evaluate inside vs outside observed x-range | in-range success; out-of-range default reject; opt-in warning `curve.extrapolation_evaluated` |
| Extreme finite values / overflow / underflow | large `x`,`y`; tiny nonzero results | `curve.numerical_failure` on non-representable; `curve.nonzero_underflow` warning |
| Cancellation / deadline / resource boundary | cancel mid-fit, deadline, budget | `curve.cancellation_requested` / `curve.time_budget_exceeded` / `curve.resource_budget_exceeded`; no partial publication |

## 3. Classification fixtures (rank/condition)

Each classification fixture records its **margin** (distance from the rank/condition threshold) in the fixture source before implementation, so classification is independent of reference error. Boundary fixtures sit strictly on the accepted side of the strict `>` comparisons.

## 4. Cross-platform and consumer validation (T7.4)

- Windows and Ubuntu CI both green; no cross-platform bitwise equality asserted.
- Isolated NuGet package-consumer validation: a separate consumer project depending only on the published TensorSpace package compiles and runs the public surface (no workspace-internal access).
- Scientific-consumer integration: a consumer that fits a measured series and reports diagnostics, with no forecasting/prediction implied.

## 5. Test-source discipline

Every test comment states which tier it exercises (theoretical model / engineering threshold / measured behavior). No test asserts production-vs-reference bitwise equality or cross-platform equality. Exact fixtures assert bitwise; approximate fixtures assert predeclared absolute bounds.
