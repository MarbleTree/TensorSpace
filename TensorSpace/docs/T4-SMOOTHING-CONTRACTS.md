# T4 Smoothing Contracts

**Status:** T4.0–T4.2 contracts passed independent review. T4.3 was accepted before T4.4 after runs #31 and #34 passed on Windows/Linux. T4.4 numerical, architectural, and release validation passed independent review; hosted run #35 passed on both platforms. Follow-up commit `17dc22a2a97c8c64bc5a726d143693c757f4fe85` passed local Release and consumer validation; final hosted Windows/Linux evidence for that commit is not available in this session. Public contracts remain unchanged.

## Public surface

Namespace: `TensorSpace.SignalProcessing.Smoothing`, in the current `TensorSpace.SignalProcessing` assembly.

```csharp
public interface ISignalSmoother
{
	AlgorithmDescriptor AlgorithmDescriptor { get; }
	NumericResult<SmoothingResult> Smooth(SampledSeries input, NumericContext context);
}

public sealed class IdentitySmoother : ISignalSmoother { /* implemented */ }
public sealed class SimpleMovingAverageSmoother : ISignalSmoother { /* configured by immutable options */ }
public sealed record SimpleMovingAverageOptions
{
	public SimpleMovingAverageOptions(int windowSize);
	public int WindowSize { get; }
}
public sealed class SmoothingResult { /* immutable result */ }
public sealed class SmoothingDiagnostics { /* immutable diagnostics */ }
public static class SmoothingErrorCodes { /* stable codes */ }
```

T4.1 implements `ISignalSmoother`, `IdentitySmoother`, `SmoothingResult`, `SmoothingDiagnostics`, and `SmoothingErrorCodes`; T4.2 implements the immutable SMA options and algorithm. `ISignalSmoother` allows callers to use TensorSpace-provided concrete algorithms; no registry/plugin contract exists. Current diagnostics are intentionally specialized for identity and complete trailing windows. No common options bag, generic algorithm framework, or Core API is introduced. Constructor misuse (null arguments, invalid option values) follows current .NET argument-exception patterns. Input-dependent/execution failures return `NumericResult<SmoothingResult>.Failure`.

`SmoothingResult` exposes immutable `SampledSeries SmoothedSeries`, immutable `SampledSeries ResidualSeries`, and immutable `SmoothingDiagnostics Diagnostics`. Construction stays internal. Diagnostics include the algorithm descriptor, window size, input/output counts, valid first/last input indices, output-to-input index offset, endpoint coordinate convention, and versioned work/memory estimates. All data needed to interpret coordinates is explicit; no consumer infers alignment from series length alone.

## Input validation

- `input` and `NumericContext` are required (null is programmer error).
- Require `input.Axis.Kind == Uniform`, accessed through `TryGetUniformSampleInterval`; timestamped input fails `smoothing.invalid_axis_kind`.
- Require every sample finite. NaN fails `smoothing.non_finite_input`; either infinity fails `smoothing.non_finite_input`. This is independent of `SampledSeries` construction policy and `NumericContext` missing/infinity settings. No omission, interpolation, imputation, or partial-window behavior is permitted.
- Require positive window size at options construction. A window greater than input count fails `smoothing.window_exceeds_input`.
- SMA window size 1 copies every input value bit-for-bit, including negative zero and subnormals, while retaining the SMA descriptor and trailing-endpoint alignment identifier.
- Identity also requires a uniform axis for consistency with the T4 sampling contract; it preserves every finite value and local coordinate exactly.
- Validate input count and options before allocating output storage. Distinguish invalid configuration from operation failure; do not silently substitute defaults.

## SMA value and alignment contract

Let input be `x[0..N-1]`, window `w`, and output `y`. For each local output index `j=0..N-w`:

`y[j] = (1/w) * sum(r=0..w-1, x[j+r])`.

The window is trailing/causal relative to its endpoint: output `j` is labeled at original input endpoint `i=j+w-1`. Therefore:

- Output count is exactly `N-w+1`.
- First valid endpoint/input index is `w-1`; last is `N-1`.
- Theoretical group delay metadata is `(w-1)/2` samples; identity remains zero.
- Output-to-input mapping is `i=j+(w-1)`, represented explicitly by offset `w-1` in diagnostics/result metadata.
- The output is stored at local index `j`; there is no hidden leading pad, shifted timestamp, or centered-coordinate relabeling.
- Output `TimeAxis` is `TimeAxis.CreateUniform(N-w+1, input interval, input interval unit)`. Preserve sample interval, interval unit, and `ValueUnit`; propagate the input `MissingValuePolicy` and `InfiniteValuePolicy` as existing preprocessing results do, even though this operation accepts only finite values. Since Core has no uniform-axis origin, the constructed axis alone does not encode `w-1`; consumers must retain/apply the result mapping when referring to original coordinates.
- No padding or partial-window averages. `w=N` returns one value. `w>N` fails. `w=1` is mathematically identity-equivalent but retains the SMA algorithm descriptor/options in diagnostics.
- SMA-2, SMA-3, SMA-5 are configurations of this algorithm, not distinct IDs/types.

Downstream transforms use local output indices (0 through output count minus one). FFT receives the shortened output count and unchanged interval; its frequency resolution is consequently based on that count. Harmonic fitting uses its own local sample-index center. Mapping an FFT/harmonic output coordinate back to original input coordinates requires the explicit `j+(w-1)` mapping; no existing Core or downstream contract is changed.

For `N=100`, `w=5`, the output count is 96, valid original endpoints are 4 through 99, offset is 4, local harmonic center is 47.5, and the corresponding original coordinate is 51.5. Original input index 100 maps to local model coordinate 96, outside the 96-sample model's default training range `[0,95]`; evaluating there requires the existing explicit extrapolation opt-in and remains mathematical evaluation only. The consumer, not the T3 snapshot, retains the smoother algorithm/options and offset. A persisted harmonic snapshot records the transformed count/center in local coordinates and does not claim original-input coordinates.

## Residual contract

The residual is endpoint-aligned:

`e[j] = x[j+w-1] - y[j]`, for `j=0..N-w`.

`ResidualSeries` has the same count, interval/unit, value unit, and output-to-input mapping as `SmoothedSeries`. This is a transform residual at the endpoint, not the difference from a window-center observation and not a full-length padded residual. Identity returns `SmoothedSeries` value-identical to input and a zero-valued residual with offset zero. If any subtraction is nonfinite, the entire operation fails `smoothing.numerical_failure`; no partial output is exposed.

## Immutability and ownership

Input is never mutated. `SampledSeries` already owns immutable copied values; Identity may share the input instance because it is immutable. New SMA and residual series are immutable and fully owned by the result. Temporary mutable buffers are private to the operation and never escape. Build/publish both series and diagnostics only after all calculations and final cancellation/time checks succeed. Failure returns no partially populated result.

## Stable metadata and errors (accepted)

| Field | Accepted value |
|---|---|
| Identity algorithm ID | `tensorspace.signal.identity` |
| Trailing SMA algorithm ID | `tensorspace.signal.smoothing.simple-moving-average.trailing` |
| Identity implementation version | `1.0.0`; behavior changes require compatibility review/versioning |
| SMA implementation version | `1.0.0` |
| Options schema | `1.0` |
| Output schema | `1.0` |
| Capability | `AlgorithmCapability.Transform` |
| Sampling assumption | `finite-uniform-sampled-series` |

The stable error strings in `SmoothingErrorCodes` are: `smoothing.invalid_axis_kind`, `smoothing.non_finite_input`, `smoothing.window_exceeds_input`, `smoothing.cancellation_requested`, `smoothing.resource_budget_exceeded`, `smoothing.time_budget_exceeded`, and `smoothing.numerical_failure`. Positive window validation is an options-construction exception, not an execution error. SMA uses all listed failures. Errors do not reuse unrelated subsystem prefixes.

Warnings should be absent for ordinary successful output. If a valid but exceptional numerical condition is later represented as a warning, it needs a specified stable code and must not disguise failure or nonfinite output.

## Budget and cancellation contract

Use `NumericContext.CancellationToken`, `NumericBudget.MaxIterations`, `MaxMemoryMegabytes`, and `MaxWallClockTime`. Before output allocation, estimate work and additional operation-owned memory using versioned conservative formulas from the implementation plan. Reject when the estimate exceeds a limit; equality is permitted. Check cancellation and elapsed time at input-validation/sample-loop checkpoints, between phases, before output construction, and immediately before success publication. These checks cannot interrupt a single managed allocation/runtime operation. Estimates are not process-wide CPU or memory enforcement.

All result values must be finite. Residual overflow is a numerical failure even when both input and smoothed values are individually finite. Arithmetic underflow follows the accepted numerical method's specified IEEE-754 rounding policy; it must not be silently clamped.

Successful prefix invariance means the previously valid smoothed and residual values are bitwise identical when future observations are appended or changed. It does not weaken all-or-nothing publication: input validation, arithmetic/numerical failures, cancellation, or versioned estimated resource-budget rejection may prevent a mathematically causal prefix from being returned. These existing failure semantics are unchanged.

## Implemented T4.1 identity contract

Identity uses algorithm ID `tensorspace.signal.identity`, implementation version `1.0.0`, options/output schema `1.0`, and capability `Transform`. It reuses the immutable input as `SmoothedSeries`, emits a newly owned aligned residual containing positive zero at every sample, and preserves input value bits including negative zero and subnormals. It requires a uniform axis and rejects every nonfinite input regardless of stored/context policies.

Identity diagnostics report input/output count N, window size 1, first/last valid indices 0/N-1, warm-up 0, offset 0, endpoint convention `input-sample`, causal true, theoretical group delay 0 samples, and the input interval/units. Work estimate version 1 is `4*N` sample visits: finite-input validation, residual zero fill, immutable-array copy, and `SampledSeries` finite-value validation. Memory estimate version 1 is `16*N + 256` bytes: the temporary residual array, immutable residual storage, and fixed result/diagnostic overhead; immutable input/output identity storage is shared. These are conservative operation-owned estimates, excluding input and runtime/GC overhead. Wide checked arithmetic saturates estimates at `long.MaxValue`; budget equality succeeds.

## Implemented T4.2 trailing SMA contract

`SimpleMovingAverageOptions.WindowSize` is immutable and must be positive. The stable descriptor is `tensorspace.signal.smoothing.simple-moving-average.trailing`, version `1.0.0`, options/output schema `1.0`. The stable alignment convention is `trailing-window-endpoint`; identity retains `input-sample`. Outputs use `i=j+w-1`, complete windows only, exact count `N-w+1`, causal true, and group delay `(w-1)/2`. Output and residual series preserve interval, units, and both series policies. For `w=1`, SMA copies values bit-for-bit. For `w>1`, exact zero sum returns positive zero; a negative nonzero mean that rounds to zero returns negative zero. Residual is the endpoint observation minus the rounded mean under binary64 subtraction; nonfinite residual fails atomically.

SMA work estimate version 1 is `8*N` for `w=1`. For `w>1`, let `O=N-w+1` and `U=w+2*(O-1)`; work units are `N+U+8*O`, accounting for validation, exact accumulator sample updates, mean conversions, residual/output writes, and immutable-series copies/validation. Each fixed-limb update/conversion visit can inspect up to four 34-limb passes (136 limb visits); `MaxIterations` counts deterministic operation visits, not individual limb operations or instructions. Additional-memory estimate version 1 is `32*O+2048` bytes, including two temporary double arrays, their immutable copies, 34-limb accumulator and bounded stack scratch, and fixed result/axis overhead. Estimates use saturating wide arithmetic, exclude input/runtime/GC overhead, and are not process-wide caps. Both work and memory budgets accept exact equality and reject before output allocation.

The stated SMA work units are versioned logical algorithm-operation units, not equal-cost scalar arithmetic operations or an instruction count. A fixed-limb update/conversion may perform carry/borrow propagation, up to 34 limb visits per pass and up to four passes (136 visits), and division/rounding scans the fixed-width quotient/remainder state. The additional-memory estimate includes temporary mutable smooth/residual arrays and the immutable copies owned by the two output series, plus fixed accumulator/conversion scratch and result/axis overhead; it excludes input storage, runtime/GC overhead, and unrelated concurrent allocations. It is an estimate checked before output allocation, not a hard runtime/process resource limit. T4.3 and T4.4 retained formula/version 1; independent T4.4 review verified the current loops and approved retaining it. Any future adjustment requires measured justification, compatibility review, and explicit estimate versioning rather than silently changing the accepted formula.

## T4.4 resource estimate review

The benchmark measures cumulative per-call managed allocation, not peak additional live memory or total process memory. SMA v1's `32*O+2048` estimate exceeded cumulative measured allocation by 696 bytes across the recorded large-record fixtures. Identity v1's `16*N+256` estimate was 656 bytes below cumulative measured allocation on the recorded Windows runtime. Cumulative allocation sums all allocations over the call and does not determine the maximum simultaneously live additional memory, so the 656-byte difference does not establish an under-estimate of peak live memory. Independent review approves retaining both version-1 formulas and all budget behavior. Identity estimate v2 (`16*N+2048`) is deferred, not approved or implemented. Estimates remain configured-operation estimates, not process-wide hard limits.
