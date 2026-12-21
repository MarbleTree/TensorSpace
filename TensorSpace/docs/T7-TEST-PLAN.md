# T7 Curve Fitting Test Plan (T7.0 design — no implementation)

**Status:** design only, refined by T7.0-R1, **T7.0-R2** and **T7.0-R3** (`T7.0-R3-REVIEW-REFINEMENT.md`). Fixtures and tolerances are predeclared before any production code exists. No tolerance is tuned to production output.
**Baseline:** `9a1c4a7e77ba25c7444c1596ab1041d3d685af7b`.

## 1. Reference strategy (the production backend is never the sole reference)

Three independent reference families, each justified separately:

1. **Analytic closed-form** — fixtures whose coefficients are known in closed form (exact lines, constants, hand-built polynomials, symmetric designs). Highest confidence; used for tight-bound cases (never bitwise — F114).
2. **Independent high-precision computation** — arbitrary-precision (≥ 60 significant digits) normal-equations solution computed offline (e.g. Python `mpmath`/`fractions`), serialized as fixtures. Independent of the production backend and of Math.NET.
3. **Independent structural/algorithmic reference** — a deliberately simple `O(N·p²)`/`O(N²)` reference (e.g. explicit Gram matrix + a separate small solver) used only where `κ(A_s)² ≤ 2⁴⁰`, never near rank deficiency.

The production QR+SVD-of-`R` kernel is **not** used to generate expected values.

## 2. Concrete reproducible fixtures (F114/F121 — replaces the abstract catalogue)

Each fixture lists explicit input arrays, the normalization record, the expected **normalized-basis** coefficients, residuals, singular values of the column-normalized design, a rank/condition classification with its **margin**, the expected failure code, and a **predeclared absolute tolerance** recorded before implementation. **No coefficient or residual fixture asserts bitwise equality** — QR + SVD-of-`R` does not recover mathematically representable coefficients bitwise (F114).

Normalization convention (F119): `x₀` is the sign-aware midpoint and `s = max(|xmin − x₀|, |xmax − x₀|)`.

### 2.1 Tolerance scheme (predeclared, theory-anchored — never tuned to production output)

**Engineering tolerances are not mathematical guarantees.** The bounds below are **fixture-level engineering tolerances**: they are predeclared absolute bounds chosen from a theory-anchored error model (`κ(A_s)·ε` relative to coefficient magnitude) and are what the tests assert. They are **not** a proof that the production kernel is accurate to those bounds for arbitrary inputs — no universally proven error bound is claimed for arbitrary designs (`T7-NUMERICAL-SPEC.md` §6). The only mathematical statements in this section are the exactness of the limb accumulation (integer arithmetic, exact by construction) and the correctly rounded final conversion; everything else is an engineering threshold exercised by these fixtures.

| Symbol | Value | Justification |
|---|---|---|
| `τ_coef` | `2⁻⁴⁵ · max(1, maxⱼ\|ĉⱼ\|)` | the solve's rounding error is `≲ κ(A_s)·ε` relative to coefficient magnitude; every T7.1 fixture here has `κ ≤ 2`, and `2⁻⁴⁵ = 2⁷·ε` gives an eight-fold margin over that bound |
| `τ_resid` | `2⁻⁴⁵ · max(1, maxᵢ\|y[i]\|)` | residuals are Horner evaluations of the recovered coefficients |
| `τ_rmse` | `2⁻⁴⁵ · max(1, RMSE_ref)` | the limb path is exact; the only error is the final correctly rounded conversion |
| `τ_kappa` | `2⁻²⁶ · max(1, κ_ref)` | the binary64 rounding of the column norms perturbs `κ` by `O(ε)` relative; `2⁻²⁶` is a `2²⁶`-fold margin over `ε`. Independently observed at `≈ 1.05e−8` for the orthogonal designs below, which this bound covers |
| Rank | **no tolerance** | the fixture records the ratio `σ_min / RankTolerance` as its margin, so classification is independent of reference error |
| `τ_deriv(k)` | `2⁻⁴⁵ · max(1, maxⱼ\|ĉⱼ\|) · d!/(d−k)! / s^k` | the falling factorial of the differentiated monomials, divided by the overflow-aware `s^k` (F120) |

### 2.2 T7.1 fixtures (degree 1 only, F123)

| ID | Inputs `(x, y)` | `x₀`, `s`, `x̂` | Expected `ĉ` | Residuals | `σ(A_s)`, `κ`, rank | Outcome / tolerance |
|---|---|---|---|---|---|---|
| **L1** | `x=[0,1,2,3,4]`, `y=[3,5,7,9,11]` (`y = 3+2x`) | `2`, `2`, `[−1,−0.5,0,0.5,1]` | `[7, 4]` (exact) | `[0,0,0,0,0]` | `[1, 1]` (columns orthogonal, `Σx̂ = 0`), `κ = 1`, rank 2 | success; `τ_coef = 7·2⁻⁴⁵ = 1.989e−13`, `τ_resid = 11·2⁻⁴⁵ = 3.13e−13`, `τ_kappa = 1.49e−8` |
| **C1** | `x=[1,2,3,4]`, `y=[5,5,5,5]` | `2.5`, `1.5`, `[−1,−⅓,⅓,1]` | `[5, 0]` (exact) | `[0,0,0,0]` | `[1, 1]`, `κ = 1`, rank 2 | success; `τ_coef = 5·2⁻⁴⁵ = 1.421e−13`. Constant response: SST `= 0` ⇒ R² `MathematicallyUndefined` (T7.4 only) |
| **OFF1** | `x=[1e9, 1e9+1, 1e9+2]`, `y=[3,5,7]` | `1000000001`, `1`, `[−1,0,1]` | **`[5, 2]`** (exact) | `[0,0,0]` | `[1, 1]`, `κ = 1`, rank 2 | success; `τ_coef = 5·2⁻⁴⁵ = 1.421e−13`. The line is `y = 5 + 2(x − x₀)`; the **expanded** original-coordinate intercept would be `−1999999997`, which is the representation the design must **not** publish |
| **IRR1** | `x=[0,3,7,10]`, `y=[1,4,8,11]` (`y = 1+x`, irregular spacing) | `5`, `5`, `[−1,−0.4,0.4,1]` | `[6, 5]` (exact) | `[0,0,0,0]` | `[1, 1]`, `κ = 1`, rank 2 | success; `τ_coef = 6·2⁻⁴⁵ = 1.705e−13` |
| **UNO1** | `x=[4,0,2,1,3]`, `y=[11,3,7,5,9]` (L1 reordered) | `2`, `2`, `[1,−1,0,−0.5,0.5]` | `[7, 4]` — **identical to L1** | `[0,0,0,0,0]` in input order | `[1, 1]`, `κ = 1`, rank 2 | success; asserts order-independence of coefficients, `σ` and `κ` |
| **REP1** | `x=[0,1,1,2,3,4]`, `y=[3,5,5,7,9,11]` (repeated coordinate) | `2`, `2`, `[−1,−0.5,−0.5,0,0.5,1]` | `[7, 4]` (exact) | `[0,0,0,0,0,0]` | `[1.059760110109515649, 0.936433932010511496]` (singular values of the **binary64** column-normalized design), `κ = 1.131697681900766292`, rank 2 | success; `τ_coef = 7·2⁻⁴⁵ = 1.989e−13`, `τ_kappa = 1.68e−8`; rank margin `σ_min / RankTolerance = 0.936433932010511496 / (6 · 2.2204460492503131e−16 · 1.059760110109515649) = 6.632512815917383e14` |
| **NOISY1** | `x=[0,1,2,3,4]`, `y=[3,5,7,9,12]` (nonzero residuals) | `2`, `2`, `[−1,−0.5,0,0.5,1]` | `[36/5, 22/5] = [7.2, 4.4]` (exact rationals) | `[1/5, 0, −1/5, −2/5, 2/5]` | `[1, 1]`, `κ = 1`, rank 2 | success; `SSE = 2/5` exactly, `RMSE = √(2/25) = 0.282842712474619`; `τ_coef = 7.2·2⁻⁴⁵ = 2.046e−13`, `τ_resid = 12·2⁻⁴⁵ = 3.411e−13`, `τ_rmse = 2.842e−14` |
| **SSE1** | `x=[−1,0,1]`, `y=[1.7e308, 0, 1.7e308]` (extreme finite, nonzero residuals) | `0`, `1`, `[−1,0,1]` | `[1.1333333333333334e308, 0]` | `[u, −2u, u]`, `u = 5.666666666666666e307` | `[1, 1]`, `κ = 1`, rank 2 | success; `SSE = 6u² ≈ 1.9267e616` **exceeds binary64** — a naive double SSE overflows to `+∞`, so the exact limb accumulation is mandatory; `RMSE = u√2 = 8.013876853447538e307`, `τ_rmse = 8.0139e307·2⁻⁴⁵ = 2.277e294` |
| **RDEF1** | `x=[1,1,1,1]`, `y=[2,3,4,5]` | `1`, `0` (degenerate) | — | — | design rank `1 < p = 2` | `curve.rank_deficient` (F119: identical coordinates at degree ≥ 1, **not** `curve.insufficient_samples`) |
| **NRM-OPPOSITE-MAX** | `x=[−DBL_MAX, DBL_MAX]` | `0` (opposite-sign sum is exactly `0`), `DBL_MAX` | — | — | — | normalization admitted: `x̂ = [−1, 1]`; the withdrawn midpoint form overflows here |
| **NRM-SUBNORMAL-SPAN** | `x=[0, 5e−324]` | `0` (half of `5e−324` rounds to `0`), `5e−324` | — | — | — | normalization admitted (`s` positive, subnormal, finite); fit proceeds |
| **NRM-ADJACENT** | `x=[1.0, nextUp(1.0)]` | `1.0` (half-ULP ties to even), `2.2204460492503131e−16` | — | — | — | normalization admitted; `x̂ = [0, 1]` |
| **NRM-DEGENERATE** | `x=[1.0, 1.0]` | `1.0`, `0` | — | — | — | `curve.rank_deficient` (degree 1) |
| **CXL1** | any admissible T7.1 input, cancelled mid-fit / budget below estimate | — | — | — | — | `curve.cancellation_requested` / `curve.resource_budget_exceeded` / `curve.time_budget_exceeded`; **no** `FailureDiagnostics` payload, no partial publication |

### 2.3 T7.2 fixtures (degree 0 and degree ≥ 2)

| ID | Inputs | Expected | Outcome |
|---|---|---|---|
| **P1** | `x=[0,1,2,3,4]`, `y=[1,2,1,−2,−7]` (`y = 1+2x−x²`), `d=2` | `x₀=2, s=2, x̂=[−1,−0.5,0,0.5,1]`; `ĉ=[1,−4,−4]` (exact); residuals `[0,0,0,0,0]` | success; `σ(A_s) = [1.3292723531, 1.0, 0.4827370000]`, `κ = 2.7536160543`, rank 3; `τ_coef = 4·2⁻⁴⁵ = 1.137e−13` |
| **D0** | `x=[0,1,2]`, `y=[4,4,4]`, `d=0` | `ĉ=[4]`, residuals `[0,0,0]` | success; degree 0 admitted from T7.2 |
| **D0-DEGEN** | `x=[1,1,1]`, `y=[2,3,4]`, `d=0` | convention `x₀=1, s=1`, `x̂≡0`; `ĉ=[3]` (mean of `y`) | success — degree-0 fits permit identical coordinates (approved decision) |
| **UDEF1** | `x=[0,1]`, `y=[1,2]`, `d=2` (`p=3`) | — | `curve.insufficient_samples` (`N = 2 < p = 3`) |
| **COND1** | `x=[0, 1, 1+2⁻³⁰]`, `y=[1,2,3]`, `d=2` | `x₀ = 0.5000000004656613`, `s = 0.5000000004656613`, `x̂ = [−1, 0.9999999981373549, 1]`; `ĉ = [−268435453.5, 1, 268435455.5]` (exact rationals); residuals `[0, 1.862645149230957e−09, 0]` | `curve.ill_conditioned` under `Reject`, success + `curve.ill_conditioned` warning under `AllowWithWarning`. `σ(A_s) = [1.4789132057, 0.9015629373, 1.0753986790e−9]`, `κ = 1.3752e9 > 2²⁶ = 6.7108864e7` (margin `1.31e9`); rank **3** — `RankTolerance = 3·2.2204460492503131e−16·1.4789132057 = 9.857e−16` and `σ_min = 1.0754e−9` exceeds it by `1.09e6`, so this is a condition failure, not a rank failure |

### 2.4 T7.3 fixtures (evaluation, derivatives, extrapolation)

| ID | Fixture | Expected | Outcome |
|---|---|---|---|
| **DER1** | P1 model, `x = 2` (`x̂ = 0`), orders 1 and 2 | `f̂′(0) = −4`, `f̂″(0) = −8`; `f′(2) = −4/2 = −2`, `f″(2) = −8/4 = −2` (matches the analytic `f′ = 2−2x`, `f″ = −2`) | success; `τ_deriv(1) = 4·2·2⁻⁴⁵/2 = 1.137e−13`, `τ_deriv(2) = 4·2·2⁻⁴⁵/4 = 5.684e−14` |
| **SC1** (F120/F125 witness) | **Constructed `CurveModelParameters`** (not a fit result): `CenterX = double.Epsilon`, `ScaleX = double.Epsilon`, `NormalizedCoefficients = [2, 2 · double.Epsilon]` (`= [2, 1e−323]`), evaluated at `x = CenterX` (`x̂ = 0`) | `f̂′(0) = ĉ₁ = 1e−323`; `1/s = 1/double.Epsilon = +∞` (non-representable) yet `f′ = ĉ₁/s = 1e−323 / 5e−324 = 2` | success; derivative asserted **exactly `2`**. A precomputed-inverse implementation returns `+∞`, so this fixture pins the overflow-aware quotient obligation. The parameters are **constructed explicitly** — the fixture does not claim QR would produce them |
| **ZD1** (F120/F125 zero derivative) | **Constructed `CurveModelParameters`** with an explicitly zero first coefficient of the derivative: `CenterX = 0`, `ScaleX = double.Epsilon`, `NormalizedCoefficients = [5, 0]`, any `x` | `f̂′(x̂) = ĉ₁ = 0`; `f′(x) = 0` for **every** finite `s`, including subnormal `s` whose reciprocal overflows | success; derivative asserted **exactly `0`** (structural zero, no scaling attempted). The zero coefficient is **written by the test**, not assumed from a QR result (F125) |
| **RMS1** (F125 exact RMS) | `ResidualValues = [1/5, 0, −1/5, −2/5, 2/5]` (the actual binary64 residuals of NOISY1), `N = 5` | exact `SSE = Σ r[i]²` over the **actual** binary64 residual values; independent reference `RMSE = 0.28284271247461904` (computed to ≥ 60 digits from those same binary64 values, not from the ideal rationals) | `TryRoundSquareRootRatioToDouble(SSE, 5)` asserted within `τ_rmse = 2⁻⁴⁵ · 0.28284271247461904 = 7.95e−15`; the limb accumulation is exact, so the only admissible error is the final correctly rounded conversion |
| **EXT1** | L1 model, evaluate at `x = 10` (outside `[0,4]`) | — | `curve.extrapolation_not_allowed` (default); with `AllowExtrapolation = true`, value `23` plus `curve.extrapolation_evaluated` warning and `ExtrapolatedCoordinateCount = 1` |
| **OVF1** | model with tiny `s` and a non-zero derivative large enough to exceed binary64 | — | `curve.numerical_failure` on the derivative only; the fit and in-domain evaluation remain successful; a non-zero rounding to zero emits `curve.nonzero_underflow` |

## 3. Classification fixtures (rank/condition)

Each classification fixture records its **margin** (distance from the rank/condition threshold) in the fixture source before implementation, so classification is independent of reference error. Boundary fixtures sit strictly on the accepted side of the strict `>` comparisons.

## 4. Cross-platform and consumer validation (T7.4)

- Windows and Ubuntu CI both green; no cross-platform bitwise equality asserted.
- Isolated NuGet package-consumer validation: a separate consumer project depending only on the published TensorSpace package compiles and runs the public surface (no workspace-internal access).
- Scientific-consumer integration: a consumer that fits a measured series and reports diagnostics, with no forecasting/prediction implied.

## 5. Test-source discipline

Every test comment states which tier it exercises (theoretical model / engineering threshold / measured behavior). No test asserts production-vs-reference bitwise equality or cross-platform equality. **All coefficient/residual fixtures assert predeclared absolute bounds, never bitwise** (F114: QR does not recover representable coefficients bitwise). Exact-statistic fixtures (RMS, SSE) are compared against an independent reference computed **from the actual binary64 residual values the fixture supplies**, never from ideal rational residuals, so the exact limb path can be validated against a reference that shares its input representation (F125).
