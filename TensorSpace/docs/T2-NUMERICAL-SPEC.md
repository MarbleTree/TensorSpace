# T2 Harmonic Fitting — Numerical Specification

**Status:** T2.0 design approved; T2.1–T2.5 are implemented and the T2 cross-platform release gate passed. T3.0 design is separate; no T3 API is implemented.

## 1. Input and frequency domain

Input is one nonempty `SampledSeries` with a uniform, finite, positive sample interval `DeltaT` and declared sample-interval unit. Every observation must be finite. `NaN` (missing) and either infinity are distinct validation failures; the fitter never imputes, skips, or reweights observations.

Fit frequencies are finite values `f_j` in **cycles per sample**, with `0 < f_j < 1/2`. This is the canonical discrete-time domain independent of the axis unit. Convert a physical frequency `F` in cycles per declared axis unit to cycles/sample as `f = F * DeltaT`; convert back as `F = f / DeltaT` when representable. Neither conversion nor unit inference is implicit in `HarmonicFitOptions`. The fit result carries `DeltaT` and its unit so conversions are auditable. Exact duplicate frequencies are invalid; caller order is preserved. Near-duplicate values are not rounded or silently merged.

DC is represented by the intercept, not a harmonic. The Nyquist endpoint is excluded because its sine/cosine pair is linearly dependent on the sampled grid and cannot identify an unrestricted phase. Near-DC, near-Nyquist, and close-frequency systems may be ill-conditioned and are governed by the explicit conditioning policy.

## 2. Model, time origin, and phase

For samples `i=0,...,N-1`, define the centered sample coordinate

`u_i = i - (N-1)/2`.

The fixed-frequency model is

`y_hat[i] = c + (includeTrend ? beta*u_i : 0) + sum_j (a_j*cos(2*pi*f_j*u_i) + b_j*sin(2*pi*f_j*u_i))`.

- `c` is the fitted value at the center of the record (`u=0`), which is the midpoint between the two middle observations for even `N`.
- `beta`, when present, is in input-value units per sample. No physical-time slope is inferred; a caller may divide by `DeltaT` with an explicit unit conversion.
- Harmonic phase is referenced to this centered origin, not to an absolute timestamp (uniform `TimeAxis` has no absolute origin).
- The equivalent component form is `A_j*cos(2*pi*f_j*u + phi_j)` with `A_j = hypot(a_j,b_j)` and `phi_j = atan2(-b_j,a_j)`, using the standard principal `atan2` range. The minus sign follows from `cos(theta+phi) = cos(theta)cos(phi) - sin(theta)sin(phi)`.
- At the first sample, the equivalent phase is `phi_first = wrap(phi_j - 2*pi*f_j*(N-1)/2)`; the implementation need not expose this alternate phase unless a later API requires it.
- Use scaled `hypot` for amplitude. Use the coefficient form for reconstruction to avoid unnecessary phase conversion error.
- Phase is unavailable (`null`) if `A_j <= AbsoluteTolerance + RelativeTolerance*max_i(abs(y_i))`; report `harmonic.phase_undefined`. Amplitude and coefficients remain available. This threshold explicitly identifies phase as numerically uninformative at the input scale.

The complete model is linear in `c`, `beta`, `a_j`, and `b_j`; frequencies are fixed inputs. There is no nonlinear refinement, frequency search, model-order selection, or forecast.

## 3. Least squares, scaling, and rank policy

Let `p = 1 + (includeTrend ? 1 : 0) + 2*K`. Build `A` with one intercept column, optional centered-index trend column, and one cosine/sine pair per requested frequency. Require `N >= p`; otherwise return `harmonic.insufficient_samples` before matrix allocation. The unscaled right-hand side is the original observation vector `b[i]=y[i]`.

For each design column `j`, compute a scaled Euclidean norm `s_j`; reject a zero/nonfinite `s_j` as rank deficient. Factor the column-normalized matrix `A_s[:,j] = A[:,j]/s_j`. Also scale the right-hand side by `yScale = max_i(abs(y_i))`; for nonzero `yScale`, solve `A_s*gamma ~= b_s` where `b_s[i]=y[i]/yScale`, then recover `theta_j = yScale*(gamma_j/s_j)` with exponent-scaled product/quotient arithmetic. For an all-zero input, coefficients are zero. This avoids avoidable QR overflow from a very large right-hand side; an unrepresentable fitted coefficient still fails explicitly. Use a vetted thin Householder QR least-squares solve (Math.NET Numerics 5.0.0 is already referenced by SignalProcessing). Do not form or invert `A^T A`.

Compute a thin QR factorization `A_s = Q R`, then compute singular values of the square `R` using the library SVD for rank and 2-norm condition diagnostics. Since `Q` has orthonormal columns, `A_s` and `R` have the same singular values; this computes the same rank and 2-norm condition values without an `N x N` left-singular-vector workspace. With IEEE-754 double machine epsilon `epsilon = 2^-52`, define

`rankTolerance = max(N,p) * epsilon * sigmaMax`.

Numerical rank is the number of singular values strictly greater than this threshold. If rank `< p`, fail with `harmonic.rank_deficient`; do not drop columns, return a minimum-norm solution, regularize, or publish partial coefficients. A full-rank system with `conditionNumber = sigmaMax/sigmaMin > 1/sqrt(epsilon)` is ill-conditioned. The default policy returns `harmonic.ill_conditioned`; an explicit `AllowWithWarning` policy may return the finite full-rank solution with `harmonic.ill_conditioned` warning and full condition diagnostics. Rank failure is never overridable.

The SVD numerical rank is explicitly tolerance-dependent; it changes with the defined epsilon/dimension threshold and the matrix scaling used before SVD. T2.2 implements these thresholds and policy; T2.5 applies SVD to the thin-QR `R` factor, which is singular-value equivalent to `A_s`. T2.1 had no SVD classification; it may reject an exactly zero QR pivot but does not publish rank/condition estimates. Tests distinguish well-conditioned full-rank, full-rank ill-conditioned, and rank-deficient systems under the stated threshold.

The threshold is a design default, not a claim that every accepted fit is scientifically identifiable. Report rank, parameter count, rank tolerance, normalized-design condition number, and policy in diagnostics. `NumericContext.RelativeTolerance` and `AbsoluteTolerance` do not replace the machine-epsilon rank threshold; they govern numerical phase availability and documented test comparisons.

T2.2 uses column-normalized design and maximum-absolute-observation scaling; a zero maximum produces an all-zero scaled RHS. Coefficients are restored with exponent-scaled product/quotient arithmetic and unrepresentable or nonzero-underflow results fail with `harmonic.numerical_failure`. T2.5 uses Math.NET's singular-value-only SVD on the `p x p` triangular `R` returned by thin QR; all singular values are scanned for extrema rather than assuming their returned order. This avoids an unnecessary tall-matrix SVD workspace while preserving the singular values of the normalized design. The synchronous QR/SVD calls remain uninterruptible; cancellation and elapsed-time checks bracket them.

For intercept-only fits (`p=1`), T2.3 recomputes the scalar mean using Neumaier-compensated summation of the already-scaled observations and rescales it. This is the same least-squares intercept, avoids avoidable QR roundoff at extreme magnitudes, and agrees with the ordinary arithmetic mean on well-conditioned fixtures. QR/SVD rank and conditioning validation still runs; this is not a separate general solver path.

## 4. Reconstruction and residuals

Reconstruction is evaluated only at training samples on the original uniform axis using the model above. Preserve the input value unit and axis. Return immutable reconstructed and residual `SampledSeries`; residual convention is `r[i] = y[i] - y_hat[i]`. Return residual RMS `sqrt(sum(r[i]^2)/N)` using a scaled sum-of-squares algorithm. Report residual degrees of freedom `N-p`; a full-rank solution with zero degrees of freedom may succeed but must carry a `harmonic.no_residual_degrees_of_freedom` warning. T2.1/T2.2 returned fit parameters/components and rank/condition diagnostics only; T2.3 adds the measured reconstruction, residual, RMS, and degrees-of-freedom values without placeholders.

Every fitted coefficient, component amplitude, reconstruction, residual, and residual RMS must be finite. Nonrepresentable intermediate/final values fail with `harmonic.numerical_failure`; no clamp, fallback fit, or success-shaped nonfinite output is allowed. Evaluate each prediction as a scaled/compensated sum so large terms that cancel do not overflow an avoidable unscaled partial sum. The intercept-only case additionally recomputes its scalar mean with compensated accumulation of the scaled observations, avoiding QR roundoff that can turn an exact zero mean at extreme magnitudes into an overflowing residual. Use compensated accumulation where sums are needed and scaled norms for column norms, component amplitude, and residual RMS. Compute the phase-identifiability threshold without overflowing; if it exceeds the finite range, all phases are unavailable rather than publishing an infinite diagnostic threshold.

## 5. Budgets, cancellation, and determinism

Let `N` be rows and `p` columns. Resource-estimate formula version 2 covers design construction, QR, SVD diagnostics, reconstruction, residual evaluation, scaled accumulation, and the intercept-only mean pass. It replaces version 1 because T2.3 added a per-sample model-evaluation pass, output copies, scaled-term scratch, and the intercept-only compensated-mean refinement.

`work_v2 = 2*N*p + 2*N*p^2 + 4*p^3 + 14*N` scalar-work units.

Use checked/saturating integer arithmetic; an unrepresentable estimate exceeds any valid `MaxIterations`. Reject when `work_v2 > NumericContext.Budget.MaxIterations`; equality is accepted. These are estimated work units, not QR iteration counts or exact machine instructions. Resource-failure messages identify estimate version 2.

Preflight additional memory before allocating. Version 2 is `(3*N*p + 8*p^2 + 6*N + 18*p + 128) * sizeof(double)` bytes. The `6*N` term accounts for observation/scaled-observation work arrays, reconstruction/residual arrays, and immutable output copies; the `18*p` term includes the scaled-term scratch in addition to coefficient/norm workspaces. The remaining terms cover design/thin-QR estimates, square-`R` SVD work, and fixed overhead. `Svd(computeVectors:false)` is requested on the `p x p` `R` factor, so its matrix workspace is independent of `N`; the estimate remains conservative and does not cap all provider-internal allocations. Convert `MaxMemoryMegabytes` to MiB using 64-bit arithmetic; reject when estimated bytes exceed it. This is not a process-wide memory cap and excludes the caller-owned input, CLR/runtime overhead, and allocations inside the numerical provider not represented in the estimate. The formula version and exact-boundary fixtures are maintained with the implementation.

Check cancellation/time during sample validation, matrix construction, output evaluation, residual computation, component/result construction, and before/after QR and SVD. A synchronous library factorization cannot be interrupted mid-call; elapsed-time overrun is returned at the first post-call checkpoint. Carry the original `NumericContext` seed/tolerances/token; the solver is deterministic and has no random initialization. Promise repeatability for identical software/library/provider versions and inputs/options, not cross-version bitwise equality.

T1 handoff is caller-owned: discover candidates with T1, filter candidates outside the fitter's open interval `(0, 0.5)`, and copy only `SpectralPeak.FrequencyCyclesPerSample` values into `HarmonicFitOptions`. Do not pass physical-frequency fields or FFT/window objects to the fitter. T1 may use a windowed series for candidate discovery; T2 must receive the original unwindowed observations for regression. This is tested as an integration workflow and does not create a SignalProcessing dependency from Harmonic to Spectral or Windows.

## 6. Public failure/warning semantics

Options reject invalid frequency arrays and enum values with standard argument exceptions. Runtime data, rank, conditioning, numerical, cancellation, resource, and time failures return `NumericResult<HarmonicFitResult>.Failure` using stable `harmonic.*` codes and actionable messages. If failure also has a meaningful condition/rank diagnostic, attach it as a `NumericWarning`; do not expose raw vendor exception messages. Success warnings include allowed ill-conditioning, unavailable phase, and zero residual degrees of freedom. No warning is silently discarded.

## 7. Numerical limitations

- Resolution/identifiability depends on sample count, noise, window of observation, frequency spacing, and design conditioning; fixed input frequencies do not become accurate merely because least squares returns coefficients.
- Frequencies are fixed, not refined. A wrong candidate frequency can bias all coefficients and residuals.
- An off-bin tone generally produces a nearby FFT-bin candidate; candidate handoff does not refine that bin. Fitting the candidate frequency and fitting an independently known off-bin frequency are distinct operations and can yield different coefficients and residuals.
- Aliasing is intrinsic to sampled data. T2 cannot infer source frequencies above Nyquist or validate analog anti-alias filtering.
- Centering reduces intercept/trend correlation but cannot restore information lost to input quantization or strongly collinear harmonic columns.
- Phase at negligible amplitude is not meaningful; phase is nullable and accompanied by a warning.
- Scaled reconstruction accumulation avoids overflow from large terms and compensates summation error, but contributions too small to survive alignment to the largest term may be rounded away; no arbitrary-precision reconstruction is promised.
- Fit/reconstruction concerns the original training samples only. It is not a forecast and makes no future-parameter persistence claim.
