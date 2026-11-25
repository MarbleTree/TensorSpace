# TensorSpace T4 Release Summary — Review Candidate

**Status:** T4.4 independent numerical, architectural, and release review passed; implementation run #35 passed on Windows/Linux. Final correction commit `17dc22a2a97c8c64bc5a726d143693c757f4fe85` passed local Release and consumer validation; hosted results for that exact commit are not available here. This is not a release announcement. No public registry publish or release tag is authorized.

## Supported smoothing

- Identity preserves finite input samples and bit patterns, including signed zero and subnormals; its residual is positive zero.
- Trailing simple moving average (SMA) supports any positive configured integer window, including SMA-1, SMA-2, SMA-3, and SMA-5. SMA-1 preserves input bits. For windows greater than one, exact zero means produce positive zero and negative nonzero means rounded to zero preserve negative zero.
- No other smoothing algorithm is included.

## Public contracts and numerical behavior

Inputs must be finite and uniformly sampled. SMA uses complete trailing windows only: output count `N-w+1`, right-endpoint alignment, unchanged sample interval and value unit, warm-up `w-1`, and explicit `originalIndex=localIndex+(w-1)` mapping. The endpoint residual is `input[j+w-1]-smoothed[j]`. Results are immutable and all-or-nothing; future observations cannot change previously valid output bits.

SMA uses a fixed 34-limb exact binary64 accumulator and correctly rounded ties-to-even mean conversion; its independent BigInteger oracle and randomized tests remain. Binary64 correctness is tested but not exhaustively enumerated. Fixture-specific analytical tolerances are documented in `T4-NUMERICAL-SPEC.md`; they are not universal accuracy guarantees. FFT and harmonic analysis consume transformed local coordinates. Model snapshots do not store smoothing metadata; consumers retain algorithm/options and the coordinate offset separately. Extrapolation remains explicit and descriptive, not forecasting.

## Resource controls and limitations

Independent review approved retaining version-1 work/memory estimates and equality/failure behavior. Work units are logical algorithm operations, not equivalent scalar operations or instruction counts; fixed-limb work and rounding are documented in the numerical specification. Budgets are estimates, not hard process-wide resource limits. The benchmark reports cumulative per-call allocation, which is not peak additional live memory. On the recorded host, SMA v1's estimate exceeded cumulative allocation by 696 bytes and Identity v1's estimate was below cumulative allocation by 656 bytes; this does not establish a peak-live-memory under-estimate. Identity v2 is deferred, not approved or implemented.

Smoothing shortens the record and changes FFT resolution; coherent filter-response comparisons must use equal-length endpoint-aligned records. Residuals can retain meaningful harmonic signal and are not classified as noise. No automatic phase-delay compensation, frequency refinement, model selection, missing-data imputation, forecasting, or financial interpretation is provided.

## Packages and dependency direction

- `TensorSpace.Core`: immutable data/results/execution contracts; no package dependency.
- `TensorSpace.SignalProcessing`: depends on Core and MathNet.Numerics 5.0.0.
- `TensorSpace.Serialization.Json`: optional adapter depending on SignalProcessing (and transitively Core).

The T4 candidate adds no production package dependency, assembly, public API break, or T3 model-schema field. External package validation uses package references and an isolated cache, not project/source references.

## Validation and release gate

T4.3 was accepted before T4.4 based on runs #31 and #34. T4.4 implementation `773ff39887e247f94915abdf11aeaa1e844a48ed`, validation `ef205ae5b4c9505065c8f8aaf66a4090a04b36ed`, and evidence identification `4b38d92c1415f929c1d4cd8a141ce404ff0eaaa2` passed independent review. Hosted run #35 passed: [Windows job 139379036286](https://github.com/MarbleTree/TensorSpace/actions/runs/45663416279/job/139379036286), [Linux job 139379035687](https://github.com/MarbleTree/TensorSpace/actions/runs/45663416279/job/139379035687); runs #36 and #37 also concluded successfully. Final correction commit is `17dc22a2a97c8c64bc5a726d143693c757f4fe85`; local validation passed, while exact-commit hosted CI is unverified. Exact benchmark and consumer evidence is in `T4-NUMERICAL-SPEC.md`. Earlier access-limit notes are historical observations, not current status. No public registry publish or release tag is authorized.
