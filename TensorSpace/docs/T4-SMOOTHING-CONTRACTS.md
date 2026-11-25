# T4 Smoothing Contracts

**Status:** T4.0 proposal; no smoothing implementation is included.

## Public surface proposal

Namespace: `TensorSpace.SignalProcessing.Smoothing`, in the current `TensorSpace.SignalProcessing` assembly.

```csharp
public interface ISignalSmoother
{
	AlgorithmDescriptor AlgorithmDescriptor { get; }
	NumericResult<SmoothingResult> Smooth(SampledSeries input, NumericContext context);
}

public sealed class IdentitySmoother : ISignalSmoother { /* proposed members */ }
public sealed class SimpleMovingAverageSmoother : ISignalSmoother { /* proposed members */ }
public sealed record SimpleMovingAverageOptions { /* validated immutable option */ }
public sealed class SmoothingResult { /* immutable result */ }
public sealed class SmoothingDiagnostics { /* immutable diagnostics */ }
public static class SmoothingErrorCodes { /* stable codes */ }
```

The declarations are conceptual only. Prefer immutable algorithm-specific options; the SMA constructor accepts a validated `SimpleMovingAverageOptions`. No common options bag, generic algorithm framework, or Core API is proposed. Constructor misuse (null arguments, invalid option values) follows current .NET argument-exception patterns. Input-dependent/execution failures return `NumericResult<SmoothingResult>.Failure`.

`SmoothingResult` exposes immutable `SampledSeries SmoothedSeries`, immutable `SampledSeries ResidualSeries`, and immutable `SmoothingDiagnostics Diagnostics`. Construction stays internal. Diagnostics include the algorithm descriptor, window size, input/output counts, valid first/last input indices, output-to-input index offset, endpoint coordinate convention, and versioned work/memory estimates. All data needed to interpret coordinates is explicit; no consumer infers alignment from series length alone.

## Input validation

- `input` and `NumericContext` are required (null is programmer error).
- Require `input.Axis.Kind == Uniform`, accessed through `TryGetUniformSampleInterval`; timestamped input fails `smoothing.invalid_axis_kind`.
- Require every sample finite. NaN fails `smoothing.non_finite_input`; either infinity fails `smoothing.non_finite_input`. This is independent of `SampledSeries` construction policy and `NumericContext` missing/infinity settings. No omission, interpolation, imputation, or partial-window behavior is permitted.
- Require positive window size at options construction. A window greater than input count fails `smoothing.window_exceeds_input`.
- Identity also requires a uniform axis for consistency with the T4 sampling contract; it preserves every finite value and local coordinate exactly.
- Validate input count and options before allocating output storage. Distinguish invalid configuration from operation failure; do not silently substitute defaults.

## SMA value and alignment contract

Let input be `x[0..N-1]`, window `w`, and output `y`. For each local output index `j=0..N-w`:

`y[j] = (1/w) * sum(r=0..w-1, x[j+r])`.

The window is trailing/causal relative to its endpoint: output `j` is labeled at original input endpoint `i=j+w-1`. Therefore:

- Output count is exactly `N-w+1`.
- First valid endpoint/input index is `w-1`; last is `N-1`.
- Output-to-input mapping is `i=j+(w-1)`, represented explicitly by offset `w-1` in diagnostics/result metadata.
- The output is stored at local index `j`; there is no hidden leading pad, shifted timestamp, or centered-coordinate relabeling.
- Output `TimeAxis` is `TimeAxis.CreateUniform(N-w+1, input interval, input interval unit)`. Preserve sample interval, interval unit, and `ValueUnit`; propagate the input `MissingValuePolicy` and `InfiniteValuePolicy` as existing preprocessing results do, even though this operation accepts only finite values. Since Core has no uniform-axis origin, the constructed axis alone does not encode `w-1`; consumers must retain/apply the result mapping when referring to original coordinates.
- No padding or partial-window averages. `w=N` returns one value. `w>N` fails. `w=1` is mathematically identity-equivalent but retains the SMA algorithm descriptor/options in diagnostics.
- SMA-2, SMA-3, SMA-5 are configurations of this algorithm, not distinct IDs/types.

Downstream transforms use local output indices (0 through output count minus one). FFT receives the shortened output count and unchanged interval; its frequency resolution is consequently based on that count. Harmonic fitting uses its own local sample-index center. Mapping an FFT/harmonic output coordinate back to original input coordinates requires the explicit `j+(w-1)` mapping; no existing Core or downstream contract is changed.

## Residual contract

The residual is endpoint-aligned:

`e[j] = x[j+w-1] - y[j]`, for `j=0..N-w`.

`ResidualSeries` has the same count, interval/unit, value unit, and output-to-input mapping as `SmoothedSeries`. This is a transform residual at the endpoint, not the difference from a window-center observation and not a full-length padded residual. Identity returns `SmoothedSeries` value-identical to input and a zero-valued residual with offset zero. If any subtraction is nonfinite, the entire operation fails `smoothing.numerical_failure`; no partial output is exposed.

## Immutability and ownership

Input is never mutated. `SampledSeries` already owns immutable copied values; Identity may share the input instance because it is immutable. New SMA and residual series are immutable and fully owned by the result. Temporary mutable buffers are private to the operation and never escape. Build/publish both series and diagnostics only after all calculations and final cancellation/time checks succeed. Failure returns no partially populated result.

## Stable metadata and errors (proposed)

| Field | Proposed value |
|---|---|
| Identity algorithm ID | `tensorspace.signal.identity` |
| Trailing SMA algorithm ID | `tensorspace.signal.smoothing.simple-moving-average.trailing` |
| Implementation version | `1.0` initial released implementation; behavior changes require compatibility review/versioning |
| Options schema | `1.0` |
| Output schema | `1.0` |
| Capability | `AlgorithmCapability.Transform` |
| Sampling assumption | `finite-uniform-sampled-series` |

Proposed stable error strings in `SmoothingErrorCodes`: `smoothing.invalid_axis_kind`, `smoothing.non_finite_input`, `smoothing.window_exceeds_input`, `smoothing.cancellation_requested`, `smoothing.resource_budget_exceeded`, `smoothing.time_budget_exceeded`, and `smoothing.numerical_failure`. Positive window validation is an options-construction exception, not an execution error. This error set and identifiers require review before implementation; errors must not reuse unrelated subsystem prefixes.

Warnings should be absent for ordinary successful output. If a valid but exceptional numerical condition is later represented as a warning, it needs a specified stable code and must not disguise failure or nonfinite output.

## Budget and cancellation contract

Use `NumericContext.CancellationToken`, `NumericBudget.MaxIterations`, `MaxMemoryMegabytes`, and `MaxWallClockTime`. Before output allocation, estimate work and additional operation-owned memory using versioned conservative formulas from the implementation plan. Reject when the estimate exceeds a limit; equality is permitted. Check cancellation and elapsed time at input-validation/sample-loop checkpoints, between phases, before output construction, and immediately before success publication. These checks cannot interrupt a single managed allocation/runtime operation. Estimates are not process-wide CPU or memory enforcement.

All result values must be finite. Residual overflow is a numerical failure even when both input and smoothed values are individually finite. Arithmetic underflow follows the accepted numerical method's specified IEEE-754 rounding policy; it must not be silently clamped.
