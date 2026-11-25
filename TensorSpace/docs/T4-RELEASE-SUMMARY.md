# TensorSpace T4 Release Summary — Accepted Milestone

**Status:** T0–T4 are accepted and complete. T4.4 passed final independent numerical, architectural, and release review; no blocking findings remain. Final correction commit `17dc22a2a97c8c64bc5a726d143693c757f4fe85` passed independently verified Windows/Linux run #38, and documentation commit `8116a6004dc60425ae69b4043ba71c0fb40afabc` passed run #39. T4 is accepted for downstream integration and research use by Aetherion. This is not a package-release announcement; no public registry publish or release tag is authorized.

## Supported smoothing

- Identity preserves finite input samples and bit patterns, including signed zero and subnormals; its residual is positive zero.
- Trailing simple moving average (SMA) supports any positive configured integer window, including SMA-1, SMA-2, SMA-3, and SMA-5. SMA-1 preserves input bits. For windows greater than one, exact zero means produce positive zero and negative nonzero means rounded to zero preserve negative zero.
- No other smoothing algorithm is included.

## Public contracts and numerical behavior

Inputs must be finite and uniformly sampled. SMA uses complete trailing windows only: output count `N-w+1`, right-endpoint alignment, unchanged sample interval and value unit, warm-up `w-1`, and explicit `originalIndex=localIndex+(w-1)` mapping. The endpoint residual is `input[j+w-1]-smoothed[j]`. Results are immutable and all-or-nothing; future observations cannot change previously valid output bits.

SMA uses a fixed 34-limb exact binary64 accumulator and correctly rounded ties-to-even mean conversion; its independent BigInteger oracle and randomized tests remain. Binary64 correctness is tested but not exhaustively enumerated. Fixture-specific analytical tolerances are documented in `T4-NUMERICAL-SPEC.md`; they are not universal accuracy guarantees. FFT and harmonic analysis consume transformed local coordinates. Model snapshots do not store smoothing metadata; consumers retain algorithm/options and the coordinate offset separately. Extrapolation remains explicit and descriptive, not forecasting.

## Resource controls and limitations

Independent review approved retaining all version-1 work/memory estimates and equality/failure behavior. Work units are logical algorithm operations, not equivalent scalar operations or instruction counts; fixed-limb work and rounding are documented in the numerical specification. Budgets are estimates, not hard process-wide resource limits. The benchmark reports cumulative per-call allocation, which is not peak additional live memory. On the recorded host, SMA v1's estimate exceeded cumulative allocation by 696 bytes and Identity v1's estimate was below cumulative allocation by 656 bytes; this does not establish a peak-live-memory under-estimate. Identity v2 (`16*N+2048`) is deferred, not approved or implemented. A matched comparison to the historical T4.2 sinusoid benchmark remains optional future performance work, not a blocking gate.

Smoothing shortens the record and changes FFT resolution; coherent filter-response comparisons must use equal-length endpoint-aligned records. Residuals can retain meaningful harmonic signal and are not classified as noise. No automatic phase-delay compensation, frequency refinement, model selection, missing-data imputation, forecasting, or financial interpretation is provided.

## Packages and dependency direction

- `TensorSpace.Core`: immutable data/results/execution contracts; no package dependency.
- `TensorSpace.SignalProcessing`: depends on Core and MathNet.Numerics 5.0.0.
- `TensorSpace.Serialization.Json`: optional adapter depending on SignalProcessing (and transitively Core).

The T4 candidate adds no production package dependency, assembly, public API break, or T3 model-schema field. External package validation uses package references and an isolated cache, not project/source references.

## Validation and release gate

T4.3 was accepted before T4.4 based on runs #31 and #34. T4.4 implementation `773ff39887e247f94915abdf11aeaa1e844a48ed`, validation `ef205ae5b4c9505065c8f8aaf66a4090a04b36ed`, and evidence identification `4b38d92c1415f929c1d4cd8a141ce404ff0eaaa2` passed independent review. Final correction commit `17dc22a2a97c8c64bc5a726d143693c757f4fe85` passed [run #38](https://github.com/MarbleTree/TensorSpace/actions/runs/45666190771): [Windows job 139388856092](https://github.com/MarbleTree/TensorSpace/actions/runs/45666190771/job/139388856092) and [Linux job 139388856705](https://github.com/MarbleTree/TensorSpace/actions/runs/45666190771/job/139388856705). Documentation commit `8116a6004dc60425ae69b4043ba71c0fb40afabc` passed [run #39](https://github.com/MarbleTree/TensorSpace/actions/runs/45666524918): [Windows job 139390037344](https://github.com/MarbleTree/TensorSpace/actions/runs/45666524918/job/139390037344) and [Linux job 139390037925](https://github.com/MarbleTree/TensorSpace/actions/runs/45666524918/job/139390037925). All four jobs passed restore/Release build, Core 34/34, SignalProcessing 347/347, Serialization.Json 24/24 (405/405, zero failed/skipped), all three package builds, scientific smoothing consumer, and isolated external NuGet consumer including dependency ID/version checks. Compiler warnings/errors were zero; the updated checkout v7/setup-dotnet v6 actions passed and prior Node.js deprecation warnings were absent. All findings F1–F5 are resolved or formally deferred; no blocking findings remain. Historical access-limit notes describe earlier sessions only. All version-1 resource estimates remain; Identity v2 is deferred, and matched T4.2 benchmark comparison is optional. T0–T4 are accepted and complete. No public registry publish or release tag is authorized.
