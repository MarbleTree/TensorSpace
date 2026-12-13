# ADR-T2-006: Extended harmonic fit diagnostics and matched-source goodness of fit

- **Status:** T2.6.0 design proposal, **not yet accepted**. T2.0–T2.5 remain accepted and closed; nothing in this ADR reopens them. T2.6.1 and T2.6.2 are not authorized.
- **Date:** 2026-12-14
- **Decision owner:** TensorSpace numerical review
- **Baseline:** `39138ce67cf58b5090d707cc7d3b89ad481a20ce` (accepted T6.2 closure).

## Context

T2.3 publishes residual RMS and the residual series; T2.2 publishes tolerance-based numerical rank, rank tolerance and the normalized-design condition number; T5.5 publishes exact residual energy and descriptive statistics over the fit's residuals. Scientific consumers and model-comparison studies additionally want a goodness-of-fit ratio (R²-style), total sum of squares, mean absolute error, and a statement about whether a candidate series is the series a stored fit actually consumed.

T5 deliberately excluded fit R²: `ADR-T5-005` line 46 says *"Keep fit R-squared excluded until source identity/alignment is approved"*, line 15 says *"no fit result source hash exists"*, and `T5-TEST-PLAN.md` line 112 and `T5-ARCHITECTURE.md` line 53 repeat the exclusion. `SampledSeries` carries no identity, hash or provenance field, and `T2-ARCHITECTURE.md` line 19 already records that the API cannot detect a mislabelled already-windowed series. T5.3 nevertheless computes an exact R² for the linear-trend case because the trend operation owns the original series and calls the accepted T2 fitter.

The design matrix is column-normalized before factorization, thin QR is taken of the normalized design, and Math.NET's singular-value-only SVD is applied to the square triangular factor `R`. The resulting singular values are therefore those of the normalized design, and they are currently discarded after the extrema are scanned.

## Decision

1. **No new field on `HarmonicFitResult` or `HarmonicFitDiagnostics` for goodness of fit.** The accepted T2.3/T2.5 contracts, their error/warning codes and their existing test assertions remain unchanged. The T2 residual RMS remains authoritative for its established contract and is never recomputed, redefined or shadowed.
2. **Goodness of fit is a separate Analysis-layer operation that owns the source series and consumes the fit.** It performs no factorization, no solve and no re-scaling. It reads `fit.ReconstructedSeries`, `fit.ResidualSeries`, `fit.ResidualRootMeanSquare`, `fit.ResidualDegreesOfFreedom` and `fit.Diagnostics`.
3. **Source relationship is a verification predicate, not stored identity.** Because T2 computed `r[i] = fl(y[i] − ŷ[i])`, a candidate series `y′` is *consistent* with the fit exactly when `fl(y′[i] − ŷ[i]) == r[i]` bitwise for every index. This is one O(N) pass over data the fit already retains, requires no second training array and stores no hash. It is a strong necessary condition and is **not** unique, so the contract must say "consistent", never "identical". Equal length plus sampling metadata is necessary but insufficient and must not be treated as sufficient.
4. **The original series is never reconstructed.** `ŷ[i] + r[i]` is not the original observation in binary64 and must not be used to form total sum of squares or any other source moment.
5. **Exact arithmetic is reused, not reinvented.** SSE uses the accepted 67-limb square accumulator; SST uses the accepted central-moment path `C = n·Q − S²` with `SST = (C/n)·2⁻²¹⁴⁸`; R² is the single exact rational `(C − n·B)/C` converted once by the reviewed signed-rational converter. SSE, SST, the ratio and `1 − ratio` are never rounded separately. The accepted limb bounds (`n ≤ int.MaxValue`: operands ≤ 2 098 bits, `S` ≤ 2 129, `Q`/`B` ≤ 4 227, `nQ`/`nB`/`S²`/`C`/`C − nB` ≤ 4 258 bits, 67 limbs = 4 288 bits) are independent of the parameter count `p` and carry over unchanged from the trend case.
6. **Undefined and failure policy follows the accepted T5.3 contract.** `C == 0` makes R² `MathematicallyUndefined` with `analysis.constant_observations`; a negative exact numerator is retained without clamping and warns `analysis.r_squared_below_zero`; a value above one is impossible for nonnegative SSE/SST and is `analysis.numerical_failure`; nonzero-to-zero rounding warns `analysis.nonzero_underflow`. No goodness-of-fit value implies predictive reliability.
7. **Mean absolute error is `(1/N)·Σ|r[i]|` about zero**, explicitly distinct from the accepted `MeanAbsoluteDeviation`, which is about the arithmetic mean of the supplied series. The two coincide only if the residual mean is exactly zero, which is not guaranteed for rounded residuals. MAE is proposed as a selection flag on the existing residual statistics surface so residual moments keep one owner.
8. **Singular values are retained, not recomputed.** They are the singular values of the column-normalized design `A_s` (equivalently of the square triangular thin-QR factor `R`), not of the raw design `A`; `A = A_s·diag(sⱼ)` so `κ(A) ≠ κ(A_s)` in general. Retaining an immutable `p`-length array costs `8p` bytes plus one header, adds zero FLOPs, and requires no change to the factorization. The array is published **unordered**, because the Math.NET 5.0.0 documented ordering was not observed at the target runtime and T2 already scans for extrema.
9. **Singular values are not added to `HarmonicFitProvenance` or `HarmonicModelSnapshot`.** Provenance is defined as a portable projection of every current `HarmonicFitDiagnostics` value and `HarmonicModelSnapshot.ValidateProvenance` depends on it; a variable-length array would change that rule and the T3 JSON schema. A separate, in-memory-only diagnostics carrier is proposed instead so the accepted T3 projection and serialization remain unchanged.
10. **Nothing is added to the solver.** No regularization, pseudoinverse, column dropping, `AᵀA`, normal equations, full SVD with vectors, `N × N` left-singular-vector workspace or homegrown QR/SVD. Rank deficiency remains always a failure under either `IllConditioningPolicy`.

## Alternatives

- **Add R²/SSE/MAE fields to `HarmonicFitResult`:** reject. T2.3/T2.5 are closed and asserted by existing tests; the values require data the fit deliberately does not retain; and it would change the T3 provenance projection rule and JSON schema.
- **Reconstruct the original series as `ŷ + r`:** reject. Not bitwise the original, and it silently changes the measured quantity.
- **Store a content hash or opaque source token on the fit:** defer. `T3-MODEL-CONTRACTS.md` requires privacy, determinism and schema implications to be defined first; a token also adds no verification power beyond the predicate.
- **Retain the training array inside the fit result:** reject. Doubles retained memory and contradicts the accepted snapshot-layering decision.
- **Treat matching count/interval/unit metadata as source identity:** reject. It is necessary but not sufficient; a same-length series on the same axis can be a different series.
- **Recompute singular values on demand from the published scalars:** reject. They cannot be recovered from `σ_max`, `σ_min` and `κ`, and recomputation would duplicate the factorization.
- **Publish an unscaled-design condition number:** defer. It is a different quantity with its own justification and must not be conflated with the accepted normalized-design estimate.
- **Adjusted R² as a published metric:** defer. It is derivable from `R²`, `N` and `p` by the consumer and multiplies goodness-of-fit labels without new information.
- **Residual standard error as its own API:** defer. It is composable today from exact `ResidualDescription.Energy` and `ResidualDegreesOfFreedom`.
- **Consumer-side R² only:** reject as the final answer. It duplicates arithmetic TensorSpace can perform exactly and correctly, and it leaves the source-relationship question undefined.

## Consequences and unresolved questions

- The documented T5 fit-R² exclusion is resolved by defining a source-relationship contract rather than by storing source data; `ADR-T5-005` line 46 remains historically true for T5 and is not rewritten.
- Existing T2, T3 and T5 behaviour, contracts, error/warning codes, resource estimates, serialization and tests are unchanged by this ADR.
- A new operation implies a new `AlgorithmDescriptor`, new options/result types, new work and memory estimates with their own version numbers, and new test facts. None is designed to a final form here.
- Unresolved and requiring review: whether `SourceConsistency` failure is a hard operation failure (recommended, with a candidate code `analysis.source_series_mismatch`) or a `MathematicallyUndefined` metric; whether MAE belongs on the residual statistics surface or on the new result; whether the singular-value carrier is serializable; whether a caller-supplied source reference is ever needed in addition to the predicate.
- The Aetherion requirement inventory supporting this ADR is **partial**: the hosted repository is private, the MCP file/commit tools fail with a header error, and only code-search index fragments at ref `a9054fb83e7779fdd8049af10600fb136bc973c2` were obtainable. See `T2.6-ARCHITECTURE.md` §5 for the retrieved evidence and its limits.
