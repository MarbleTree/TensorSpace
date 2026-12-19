# ADR-T2-006: Extended harmonic fit diagnostics and matched-source goodness of fit

- **Status:** T2.6.0 design proposal refined in T2.6.0-R1 and T2.6.0-R2, implemented and
  independently refined in T2.6.1, T2.6.1-R1, T2.6.1-R2, T2.6.2, T2.6.2-R1 and T2.6.2-R2,
  scientifically integrated and closed in T2.6.3, and **independently accepted by the architect
  at head `d8e3257a8a99138058b7a21653c8655884f2f078` (workflow #115)**. T2.0–T2.5 remain
  accepted and closed; nothing in this ADR reopens them. The post-acceptance administrative
  corrections recorded in `T2.6-CLOSURE.md` §13 change no accepted literal, test, public API,
  package version or milestone status. T6.3 remains blocked by F28 and was not begun.
- **Date:** 2026-12-14 (T2.6.0, T2.6.0-R1 and T2.6.0-R2)
- **Decision owner:** TensorSpace numerical review
- **T2.6.0 baseline:** `39138ce67cf58b5090d707cc7d3b89ad481a20ce` (accepted T6.2 closure).
- **T2.6.0-R1 baseline:** `8ea8dd176e3fc0a28e2dffa549824a59383e675e` (the T2.6.0 design record).
- **T2.6.0-R2 baseline:** `a6f882e11db833d8c261f7f1ffd001ddc057e6bb` (the T2.6.0-R1 design record).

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
6. **Undefined and failure policy follows the accepted T5.3 contract.** `C == 0` makes R² `MathematicallyUndefined` with `analysis.constant_observations`; a negative exact numerator is retained without clamping and warns `analysis.r_squared_below_zero`; a converted value above one is `analysis.numerical_failure`, and it is unreachable because the numerator is `C − n·B` with `B ≥ 0` and `C > 0` — it is **not** a statement about nonnegative `SSE`/`SST` (F55/F58 correction: `SSE > SST` is reachable under the stored-residual contract, and negative R² is permitted). Nonzero-to-zero rounding warns `analysis.nonzero_underflow`. No goodness-of-fit value implies predictive reliability.
7. **Mean absolute error is `(1/N)·Σ|r[i]|` about zero**, explicitly distinct from the accepted `MeanAbsoluteDeviation`, which is about the arithmetic mean of the supplied series. The two coincide only if the residual mean is exactly zero, which is not guaranteed for rounded residuals. MAE is proposed as a selection flag on the existing residual statistics surface so residual moments keep one owner.
8. **Singular values are retained, not recomputed.** They are the singular values of the column-normalized design `A_s` (equivalently of the square triangular thin-QR factor `R`), not of the raw design `A`; `A = A_s·diag(sⱼ)` so `κ(A) ≠ κ(A_s)` in general. Retaining an immutable `p`-length array costs `8p` bytes payload plus one array header and one carrier object (**`8p + 96` bytes total**, F60 correction), adds zero FLOPs, and requires no change to the factorization. The array is published **unordered**, because the Math.NET 5.0.0 documented ordering was not observed at the target runtime and T2 already scans for extrema.
9. **Singular values are not added to `HarmonicFitProvenance` or `HarmonicModelSnapshot`.** Provenance is defined as a portable projection of every current `HarmonicFitDiagnostics` value and `HarmonicModelSnapshot.ValidateProvenance` depends on it; a variable-length array would change that rule and the T3 JSON schema. A separate, in-memory-only diagnostics carrier is proposed instead so the accepted T3 projection and serialization remain unchanged.
10. **Nothing is added to the solver.** No regularization, pseudoinverse, column dropping, `AᵀA`, normal equations, full SVD with vectors, `N × N` left-singular-vector workspace or homegrown QR/SVD. Rank deficiency remains always a failure under either `IllConditioningPolicy`.

## T2.6.0-R1 refinements

These refine (not replace) the decision list above; each still requires independent acceptance.

11. **Sequencing is reversed:** T2.6.1 is extended **solver** diagnostics, T2.6.2 is extended **goodness of fit and source verification**, T2.6.3 is scientific validation, package integration and closure.
12. **Solver diagnostics are an additive immutable in-memory carrier** `HarmonicSolverDiagnostics` (maximum singular value, minimum singular value, optional complete array, explicit `DesignConvention = ColumnNormalized`, and the sample/parameter counts that bind the array to its design), reached through the nullable `HarmonicFitResult.SolverDiagnostics` and enabled by the defaulted `HarmonicFitOptions.SingularValueRetention { None, Extrema, FullArray }`. Default `None` keeps existing default `Fit` behaviour and the accepted version-2 resource estimates. Existing `HarmonicFitDiagnostics` and `HarmonicFitProvenance` contracts are unchanged, and no existing diagnostic is re-projected into the carrier.
13. **The retained array is a verbatim provider-order copy** with no sorting and no positional/column association implied; the contract preserves the provider's own order and values **for that operation** only (F62: no ascending/descending ordering, no cross-platform bitwise equality, no cross-provider-version bitwise equality and no cross-version multiset equality is guaranteed). No second SVD is introduced and the already-computed values are reused.
14. **Resource estimates are versioned (F60 corrected):** `work_v3(Fit, FullArray) = work_v2 + p + 5` and `memory_v3(Fit, FullArray) = memory_v2 + 8p + 96`; `work_v3(Fit, Extrema) = work_v2 + 4` and `memory_v3(Fit, Extrema) = memory_v2 + 64`; `+0` for the default `None`, so the accepted version-2 estimates remain applicable. The `FitAttempt` wrapper and the failure-stage diagnostics record are charged separately. The R1 formula `memory_v2 + (p + 5)·8` was arithmetically wrong (`8p + 40`).
15. **Diagnostics on rejected fits — accepted (Q1):** the accepted `NumericResult<T>` failure carries no diagnostics payload, so a dedicated `HarmonicFitAttempt` entry point returning a new `HarmonicFitAttempt` type that is **not** a `HarmonicFitResult` is approved; extending `NumericResult<T>` remains deferred, and re-fitting under `AllowWithWarning` or recomputing singular values remain rejected. Rank-deficient and ill-conditioned fits remain failures, and a successful `HarmonicFitResult` is never manufactured for a failed fit.
16. **Source verification has three tiers (Q2/Q5 accepted),** and the predicate alone is never called identity: (0) metadata match plus the bitwise residual-consistency predicate, verdict `ConsistentNotVerified`; (1) opt-in retained reference to the consumed immutable `SampledSeries` compared with `===`, verdict `VerifiedByReferenceIdentity` — accepted as the smallest reliable contract, costing at least `8N` retained bytes, default-off, kept outside portable snapshots; and (2) a deterministic content fingerprint, **deferred** with canonicalization left as a future design requirement. Verification is mandatory whenever a source-dependent metric is requested, and a verified mismatch is a hard failure `analysis.source_series_mismatch`.
17. **MAE becomes `MeanAbsoluteValue = 1 << 11` = 2048 (Q3 accepted)** on `DescriptiveStatisticSelection` with `All = (1 << 11) - 1` = 2047 left unchanged; the complete valid mask `All | MeanAbsoluteValue` = 4095 is defined separately through `DescriptiveStatisticsOptions.SupportedMetrics`, and `DescriptiveStatisticsResult` gains one additive `AnalysisMetric MeanAbsoluteValue` property. It is computed as `Σ|r[i]|/N` about zero by reusing the exact accumulator and the correctly rounded mean converter, **not** by multiplying each residual by `N` to reuse the centered-deviation path.
18. **Residual standard error is deferred** from initial public scope, and the claim that published `SSE` always suffices is corrected: `SSE` can overflow while `sqrt(SSE/(N−p))` is representable.
19. **Unrequested metrics are not evaluated,** so an overflowing unrequested `SSE`/`SST` cannot fail a representable requested `R²`; selected-output overflow is `analysis.numerical_failure` with no partial successful publication.

## T2.6.0-R2 refinements

These refine (not replace) the lists above; each still requires independent acceptance.

20. **Q1 — dedicated `HarmonicFitAttempt` API:** `NumericResult<T>` and the existing `Fit` API are preserved, one shared internal fitting implementation serves both entry points (no second fit, no second SVD), and machine-readable failure-stage diagnostics are provided through `HarmonicFitFailureDiagnostics`. `ConditionNumberAvailable` distinguishes unavailable diagnostics from numerical failure; `+Infinity` is never published as an ordinary available metric, because rank deficiency is decided before the condition division.
21. **Q2 — retained reference identity is approved and fingerprinting is deferred:** no copy of the observation array, retained object lifetime accounted separately from additional allocation, and source references stay outside portable snapshots.
22. **Q3 — `MeanAbsoluteValue = 2048` selection flag:** `All = 2047` remains the documented legacy selection and default, the complete valid mask is `4095`, and the corresponding `AnalysisMetric MeanAbsoluteValue` property is added to the existing descriptive-statistics result. MAE of residuals **is** MAE and is not duplicated in `FitQualityResult`.
23. **Q4 — `SingularValueRetention.None` is the default:** `None` publishes no extended diagnostics, `Extrema` publishes the extrema only, `FullArray` adds the immutable provider-order array. Legacy resource estimates and behaviour are preserved on the default path.
24. **Q5 — weaker-verification warning:** `VerifiedByReferenceIdentity` means actual retained immutable source identity; `ConsistentNotVerified` means the residual predicate passed; `VerifiedByConsistencyPredicate` is removed; a failed requested verification is a hard `analysis.source_series_mismatch`; publishing source-dependent metrics under the explicitly selected predicate tier emits the new warning `analysis.source_identity_unverified`.
25. **Independent reference rule (F59):** a binary64 Gram-matrix calculation squares the condition number and is not an authoritative reference for small singular values near rank deficiency. Authoritative references are analytic closed forms and arbitrary-precision computations; production Math.NET SVD is never the sole reference.
26. **Compatibility rule (F62):** the existing three-parameter `HarmonicFitOptions` constructor signature is preserved; the retention control is an additive defaulted member. T3 provenance and existing JSON schemas are preserved.

## T2.6.0 closure decisions

These close (not replace) the lists above; each awaits final independent acceptance.

27. **Q6 — fingerprinting stays deferred:** no implementation commitment, no fingerprint API, no new dependency and no serialization change until a concrete persisted or cross-process source-verification requirement exists.
28. **Q7 — `SingularValueRetention.None` is the universal default:** consumers explicitly select `Extrema` or `FullArray`; no consumer-specific default exists anywhere in TensorSpace.
29. **Q8 — code names approved:** `analysis.source_series_mismatch` (error) and `analysis.source_identity_unverified` (warning), reusing `analysis.r_squared_below_zero`, `analysis.constant_observations`, `analysis.nonzero_underflow` and `analysis.numerical_failure` unchanged.
30. **Outcome-independent preflight (F63):** the `Attempt` reservation is computed before numerical processing and covers every permitted execution path; one retained immutable array is shared with whichever carrier applies and no second copy is allocated for failure diagnostics; budget equality is accepted.
31. **Finalized `Attempt` contract (F66):** the entry point is the existing `HarmonicRegressor` with `Attempt(SampledSeries, HarmonicFitOptions, NumericContext)` beside the unchanged `Fit`; `HarmonicFitFailureStage` classifies every rejection including the post-solver stages; `Fit` and `Attempt` are equivalent only when both have sufficient resources and neither is interrupted.

## T2.6.3 realization record

T2.6.3 changes no decision in this ADR. It demonstrates that the decisions above are
realized together through public APIs: the column-normalized design of a two-tone fixture
with `N` a multiple of both period lengths is orthonormal, so the retained singular values
cluster around the analytic value `1`; no correctly-rounded binary64 relationship to that
analytic value is claimed (the design entries are not exactly representable, and in the fixture
three of the five published values are bitwise `1` while two are one ulp away), and the set is
compared through the predeclared absolute band (decision 8 and the F59 independent-reference rule); the rejected-attempt diagnostics, the three verification tiers
and the additive `MeanAbsoluteValue` flag are exercised through the isolated NuGet package
consumer (decisions 15-17 and Q1-Q5); and the in-memory diagnostics carrier and the
retained source reference remain outside the portable snapshot and JSON schema (decision
9 and Q6). The capability separation of `FitQualityAnalyzer` (verification plus `SST`
and `R^2`), `ResidualDescriber` (authoritative energy and RMS) and `DescriptiveStatisticsAnalyzer`
(general-purpose `MeanAbsoluteValue`) is preserved, and no fingerprint was introduced.

The T2.6.3-R1 correction record keeps every decision intact: the independent reference
generator now states the exact mathematical goodness-of-fit reference (`SSE = 0`, `R^2 = 1`
for a fixture that the addition theorems put exactly in the fitted span) and reports
arbitrary-precision evaluation artefacts separately as evaluation error, and the optional
transformation composition now chains each stage onto the previous stage's own output
instance rather than re-consuming the original input. Both corrections change no
contract, tolerance, resource charge or published value.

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
- Resolved at closure: whether a fingerprint tier should ever be introduced and which canonicalization is agreed (Q6 — deferred, no commitment); whether `Retention == Extrema` should become the default for scientific consumers (Q7 — `None` remains the universal default); naming of the new error/warning codes (Q8 — approved as `analysis.source_series_mismatch` and `analysis.source_identity_unverified`). The R1 open items about the diagnostics-bearing entry point, the retention default and the warning companion are resolved by Q1, Q4 and Q5. Nothing remains open in the T2.6 design direction; F28 remains open and blocking for T6.3.
- The Aetherion requirement inventory is **confirmed for FD5 §10**: the independent reviewer retrieved the complete section at Aetherion ref `a9054fb83e7779fdd8049af10600fb136bc973c2`, so the original attribution in the brief is correct and the T2.6.0 narrowing reported in the draft is reversed. The **developer** could not access the complete repository (private repository, REST 404, MCP `header mismatch`), and no claim is made that it did. See `T2.6.0-REVIEW-REFINEMENT.md` §2 and `T2.6-ARCHITECTURE.md` §5.3.
