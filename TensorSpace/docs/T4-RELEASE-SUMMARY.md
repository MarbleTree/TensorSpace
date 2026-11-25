# TensorSpace T4 Release Summary — Review Candidate

**Status:** T4.4 local hardening validation passed; exact-commit Windows/Linux hosted validation and independent numerical, architectural, and release review remain required. This document is not a release announcement. No public registry publish or release tag is authorized.

## Supported smoothing

- Identity preserves finite input samples and bit patterns, including signed zero and subnormals; its residual is positive zero.
- Trailing simple moving average (SMA) supports any positive configured integer window, including SMA-1, SMA-2, SMA-3, and SMA-5. SMA-1 preserves input bits. For windows greater than one, exact zero means produce positive zero and negative nonzero means rounded to zero preserve negative zero.
- No other smoothing algorithm is included.

## Public contracts and numerical behavior

Inputs must be finite and uniformly sampled. SMA uses complete trailing windows only: output count `N-w+1`, right-endpoint alignment, unchanged sample interval and value unit, warm-up `w-1`, and explicit `originalIndex=localIndex+(w-1)` mapping. The endpoint residual is `input[j+w-1]-smoothed[j]`. Results are immutable and all-or-nothing; future observations cannot change previously valid output bits.

SMA uses a fixed 34-limb exact binary64 accumulator and correctly rounded ties-to-even mean conversion; its independent BigInteger oracle and randomized tests remain. Binary64 correctness is tested but not exhaustively enumerated. Fixture-specific analytical tolerances are documented in `T4-NUMERICAL-SPEC.md`; they are not universal accuracy guarantees. FFT and harmonic analysis consume transformed local coordinates. Model snapshots do not store smoothing metadata; consumers retain algorithm/options and the coordinate offset separately. Extrapolation remains explicit and descriptive, not forecasting.

## Resource controls and limitations

Version-1 work/memory estimates and equality/failure behavior are unchanged. Work units are logical algorithm operations, not equal-cost scalar operations or instruction counts; fixed-limb work, exact division, carry/borrow propagation, output copies, and estimate limits are described in the T4 numerical specification. Budgets are estimates, not hard process-wide CPU or memory limits. The benchmark reports total per-call allocation separately. On the recorded host, SMA v1 estimated memory exceeded measured allocation by 696 bytes; Identity v1 was 656 bytes below total measured allocation. A possible Identity estimate v2 is proposed for independent approval only; current behavior is not changed pending that approval.

Smoothing shortens the record and changes FFT resolution; coherent filter-response comparisons must use equal-length endpoint-aligned records. Residuals can retain meaningful harmonic signal and are not classified as noise. No automatic phase-delay compensation, frequency refinement, model selection, missing-data imputation, forecasting, or financial interpretation is provided.

## Packages and dependency direction

- `TensorSpace.Core`: immutable data/results/execution contracts; no package dependency.
- `TensorSpace.SignalProcessing`: depends on Core and MathNet.Numerics 5.0.0.
- `TensorSpace.Serialization.Json`: optional adapter depending on SignalProcessing (and transitively Core).

The T4 candidate adds no production package dependency, assembly, public API break, or T3 model-schema field. External package validation uses package references and an isolated cache, not project/source references.

## Validation and release gate

Local evidence, benchmark results, exact-bit fixtures, and external package-consumer results are recorded in `T4-NUMERICAL-SPEC.md` and will be completed in `migration-log.md` with exact commit/CI metadata. The original T4.3 hosted run remains unknown; final T4.4 Windows/Linux validation against the exact implementation commit supersedes the deferred gate without retroactively claiming T4.3 success. Request independent final review only after exact-commit hosted CI passes; all local release checks have passed. No public registry publish or release tag is authorized.
