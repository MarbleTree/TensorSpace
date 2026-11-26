# T5 Descriptive Analysis — Contracts and Gated Proposals

**Current status:** T5.0–T5.6 are independently accepted and closed; T0–T5 development is complete. The owner-confirmed principle remains that each mathematical feature is independently usable and compositions are optional. TensorSpace prescribes no methodology or pipeline and adds no finance-specific assumption or application layer. Closure does not alter accepted mathematical, numerical, API, unit, coordinate, execution, or resource contracts. Historical status statements below remain stage records and are superseded by this closure status.

**Historical status at T5.5 closure:** T5.0–T5.5 are accepted and closed. T5.4 implementation SHA `239a184b1bccaa60ae2ff209bef4bdefa6b8b5bb` passed external independent review and exact-SHA hosted run #55 on Windows and Ubuntu (534/534 tests per platform). T5.5 refinement SHA `79473d3b328c59ef9294208c73ae2dfc918a5b99`, based on accepted baseline `fb3c9ca24f638db48e70cf581aeaf6f29b31f245`, passed externally reviewed exact-SHA run #59 on Windows and Ubuntu (574/574 tests per platform; zero failures/skips or build warnings/errors). Independent review accepted F11, F26–F29, exact arithmetic/capacity bounds, and v1 work/memory formulas. At that point T5.6 was ready for separate authorization; the current authorization above supersedes that status. Preserve F4, F12–F15, F21–F24, F30 and F31 as T5.6 carry-forwards; F25 is resolved below.

## Decision status

- **Accepted existing contracts:** the shared conventions below (net10.0, three-package dependency graph, Core result/context/descriptor, immutable `SampledSeries`, finite-only T4 behavior, T1 PSD, T2 fit/residual, and explicit local coordinates) remain unchanged.
- **Review decisions incorporated:** the additive SignalProcessing boundary, named immutable results, selected metric sets, exact mean/central-moment arithmetic, exact backward stencils, direct rational divided differences, underflow behavior, coordinate contracts, and serial milestone order follow the independent refinement and T5.2 authorization.
- **T5.1 contract:** the statistics API, mathematics, availability states, errors, units, zero rules, resource estimate, and cancellation checkpoints below are implemented without changing the approved contract.
- **Alternatives considered:** `T5-ARCHITECTURE.md` and ADR-T5-001–006 record package/namespace, API, numerical, causality and availability alternatives; no new assembly or generic analysis framework is selected.
- **Milestone closure:** T5.5 refinement SHA `79473d3b328c59ef9294208c73ae2dfc918a5b99` and T5.6 implementation/evidence refinement were independently accepted. T5.0–T5.6 and the T0–T5 development phase are complete. F32–F35 evidence refinement, F36 empty-file removal, F37 corrected test attribution, hosted results, and benchmark limitations are recorded in `T5.6-VALIDATION-AND-HARDENING.md` and `migration-log.md`. The approved assembly boundary, result contracts, exact arithmetic, formulas, APIs, units, coordinates, execution behavior, and dependencies are unchanged.
- **Deferred:** median/quantiles/median absolute deviation and other robust statistics, irregular-time calculus, forward/central/higher-order differences, adaptive/prominence extrema, entropy/autocorrelation, and residual R-squared without source identity are not in the initial contracts.

## Shared conventions

- Target remains `net10.0`; implementations extend `TensorSpace.SignalProcessing` and depend only on current Core contracts and current package graph.
- Public input is immutable `SampledSeries`, `SpectrumResult`, or existing harmonic result types. Options are immutable and validated at construction. Results and collections are immutable and internally constructed after complete success.
- Runtime outcomes use `NumericResult<T>`, `NumericContext`, `NumericWarning`, and the stable `analysis.*` error codes below. Programmer errors (null references, invalid option enum/value) follow existing argument-exception patterns; options reject unknown metric bits at construction. No implicit default `NumericContext`.
- Each descriptor uses the stable lowercase ID in the table, `Version(1,0,0)`, the existing capability, sampling assumption and `1.0` options/output schemas. Final approval gates implementation; semantic changes require review.
- All derived numeric quantities carry units explicitly. `ValueUnit` and `SampleIntervalUnit` are retained as declared strings; TensorSpace does not convert or infer units.
- Reject NaN and either infinity, irrespective of permissive series/context policies. Do not drop, interpolate, impute, clamp or fabricate observations.
- `AnalysisMetric` is the immutable per-field contract. Its state is exactly `Available`, `MathematicallyUndefined`, or `NotRequested`. `Value` is guarded and readable only when available; `ReasonCode` is null only when available and is stable otherwise (`analysis.metric_not_requested` for unrequested fields). No NaN, infinity, or zero sentinel is used. A requested, mathematically defined metric that cannot be represented fails the whole operation with `analysis.numerical_failure`; an unrequested field is never evaluated merely to populate a result and cannot cause numerical failure.
- Correctly rounded nonzero underflow to signed zero is permitted. Final overflow beyond finite binary64 fails. Emit `analysis.nonzero_underflow` only when the selected algorithm proves the exact requested result was nonzero but rounded to zero; do not infer this warning from an intermediate zero or from already-rounded T1 spectrum bins.

The shared cross-family `AnalysisMetric` type belongs in `TensorSpace.SignalProcessing.Analysis`:

```csharp
public enum AnalysisMetricState
{
	NotRequested = 0,
	Available = 1,
	MathematicallyUndefined = 2
}

public readonly struct AnalysisMetric
{
	public AnalysisMetricState State { get; }
	public double Value { get; } // guarded; only Available
	public string? ReasonCode { get; } // null only when Available
	public bool TryGetValue(out double value);
}
```

The following stable descriptor IDs and capabilities are selected in the refined design; the capabilities were verified against existing `AlgorithmCapability` members. All use algorithm version `1.0.0`, options schema `1.0`, and output schema `1.0`:

| Operation | Proposed ID | Capability |
|---|---|---|
| Statistics | `tensorspace.signal.analysis.statistics.descriptive` | `Utility` |
| Backward first difference | `tensorspace.signal.analysis.differential.backward-first-difference` | `Transform` |
| Backward first divided difference | `tensorspace.signal.analysis.differential.backward-first-divided-difference` | `Transform` |
| Backward second difference | `tensorspace.signal.analysis.differential.backward-second-difference` | `Transform` |
| Backward second divided difference | `tensorspace.signal.analysis.differential.backward-second-divided-difference` | `Transform` |
| Global linear trend | `tensorspace.signal.analysis.trends.global-linear` | `Fit` |
| Trailing linear trend | `tensorspace.signal.analysis.trends.trailing-linear` | `Fit` |
| Local extrema | `tensorspace.signal.analysis.turning-points.local-extrema` | `Decompose` |
| Spectrum description | `tensorspace.signal.analysis.spectral.description` | `Decompose` |
| Residual description | `tensorspace.signal.analysis.residual.description` | `Utility` |

These are existing `AlgorithmCapability` members (`Transform`, `Decompose`, `Fit`, and `Utility`); no new capability is proposed.

## Statistics

API in `TensorSpace.SignalProcessing.Analysis.Statistics`:

```csharp
[Flags]
public enum DescriptiveStatisticSelection
{
	None = 0,
	Minimum = 1 << 0,
	Maximum = 1 << 1,
	Range = 1 << 2,
	Mean = 1 << 3,
	PopulationVariance = 1 << 4,
	SampleVariance = 1 << 5,
	PopulationStandardDeviation = 1 << 6,
	SampleStandardDeviation = 1 << 7,
	RootMeanSquare = 1 << 8,
	MeanAbsoluteDeviation = 1 << 9,
	NetChange = 1 << 10,
	All = (1 << 11) - 1
}

public sealed class DescriptiveStatisticsOptions
{
	public DescriptiveStatisticsOptions(
		DescriptiveStatisticSelection metrics = DescriptiveStatisticSelection.All);
	public DescriptiveStatisticSelection Metrics { get; }
	public static DescriptiveStatisticsOptions All { get; }
}

public sealed class DescriptiveStatisticsAnalyzer
{
	public NumericResult<DescriptiveStatisticsResult> Analyze(
		SampledSeries input, DescriptiveStatisticsOptions options,
		NumericContext context);
}

public sealed class DescriptiveStatisticsResult
{
	public int ObservationCount { get; }
	public TimeAxisKind InputAxisKind { get; }
	public string ValueUnit { get; }
	public DescriptiveStatisticsOptions Options { get; }
	public AlgorithmDescriptor AlgorithmDescriptor { get; }
	public int WorkEstimateVersion { get; }
	public long EstimatedWorkUnits { get; }
	public int MemoryEstimateVersion { get; }
	public long EstimatedAdditionalMemoryBytes { get; }
	public AnalysisMetric Minimum { get; }
	public AnalysisMetric Maximum { get; }
	public AnalysisMetric Range { get; }
	public AnalysisMetric Mean { get; }
	public AnalysisMetric PopulationVariance { get; }
	public AnalysisMetric SampleVariance { get; }
	public AnalysisMetric PopulationStandardDeviation { get; }
	public AnalysisMetric SampleStandardDeviation { get; }
	public AnalysisMetric RootMeanSquare { get; }
	public AnalysisMetric MeanAbsoluteDeviation { get; }
	public AnalysisMetric NetChange { get; }
}
```

`AnalysisMetric` is an immutable readonly struct with `State`, guarded `Value`, and `ReasonCode`; only its owning analysis operation creates available/undefined values. Its zero-initialized state is safely `NotRequested`. `DescriptiveStatisticsResult` has mandatory metadata (`ObservationCount`, input axis kind, value-unit label, selected options, descriptor, and versioned resource estimates) and named `AnalysisMetric` fields for every selectable statistic. Fields are always present: selected and defined metrics are available, selected but mathematically undefined metrics carry a stable reason, and unselected fields have `NotRequested`. Count is mandatory metadata, dimensionless, and not selectable. `All` is the default selection; `None` is allowed for metadata-only validation/count, and unknown flag bits are invalid. Selecting `Range` may internally reuse extrema, but does not make unselected `Minimum`/`Maximum` available.

The unit is `input.ValueUnit` for extrema, range, mean, standard deviations, MAD and net change; variance uses the squared value unit; RMS uses value unit. Statistics do not depend on spacing, so uniform and timestamped monotonic axes are eligible; net change is last observation minus first in existing observation order. Core `SampledSeries` requires at least one observation, so `N=0` cannot be constructed through this API. For `N=1`, population variance/std, RMS, MAD and net change are defined; sample variance/std are `MathematicallyUndefined` with reason `analysis.insufficient_observations`. A requested undefined field does not fail otherwise valid metrics. An unrequested field is not calculated, and an unrepresentable unrequested metric cannot fail the operation.

T5.1 numerical method is fixed for this design: decompose each finite binary64 input as an exact signed integer `u[i] = x[i] * 2^1074`. Reuse the T4 exact signed accumulator and correctly-rounded mean converter only after an internal extraction to `TensorSpace.SignalProcessing.Numerics`; no accumulator becomes public. The mean is the exact rational `(sum u[i] / N) * 2^-1074`, rounded to binary64 nearest, ties-to-even. T4's accumulator state transitions, capacity, zero-sign behavior, SMA cancellation checkpoints, bit fixtures, and version-1 resource formulas remain unchanged.

For variance, accumulate exact integer `S = sum u[i]` and `Q = sum u[i]^2`, then form the exact nonnegative central numerator `C = N*Q - S^2`; do not center on the rounded binary64 mean and do not subtract floating raw moments. Population variance is `(C/N^2)*2^-2148`; sample variance is `(C/(N*(N-1)))*2^-2148`. This yields population/sample variance `1`/`2` for `[9007199254740992, 9007199254740994]` although its correctly rounded mean is `9007199254740992`. Population/sample standard deviations are obtained from the same exact rational by exponent-scaled square-root conversion, not by first rounding variance to `double`. RMS uses `sqrt((Q/N))*2^-1074` with the same scaled norm conversion. MAD about the exact arithmetic mean uses a second exact pass for `A=sum(abs(N*u[i]-S))`, yielding `(A/N^2)*2^-1074`.

Range and net change use exact dyadic subtraction before conversion. Exact zero for mean after cancellation, range, variance, standard deviation, RMS, MAD and net change is canonical `+0`; a nonzero negative mean/difference that correctly rounds to zero retains `-0`; nonnegative norm/statistic underflow is `+0`. When a zero is the extremal value, minimum chooses `-0` if either tied zero is negative; maximum chooses `+0` if either tied zero is positive; if all tied zeros have one sign, preserve it. Final overflow of a requested metric fails atomically. Fixed-limb bounds, conversion/rounding proofs, and independent rational tests are T5.1 acceptance gates.

The approved statistics version-1 memory estimate is `1368 + 8*L(mask)`, replacing the earlier unfinalized `512 + 8*L(mask)` proposal; no version-2 estimate is required. The fixed allowance is 856 bytes larger: 664 bytes for observed cumulative non-limb managed allocation (including outer benchmark timing overhead), 544 bytes for the exact accumulator's two simultaneous 34-limb stack buffers, and 160 bytes reserved for the `NumericWarning`, temporary warning array, immutable warning storage and result wrapper. This source-based inventory and the warning allocation allowance are engineering estimates, not runtime-independent object-size guarantees. `L(mask)` adds only selected fixed-limb payloads: exact sum `S`, squared sum `Q`, central product `P`, central numerator `C`, MAD accumulator `A`, term scratch `T`, and one conversion workspace; shared workspaces are counted once. Result, `NumericResult`, array headers, stopwatch/accumulator objects and other ordinary managed overhead are reflected in the observed non-limb allocation allowance. This is an engineering resource estimate, not a guaranteed process-wide cap or proven universal upper bound. Cumulative allocation is not peak-live memory and does not establish that the earlier estimate was below peak live memory. Existing Core `NumericBudget` whole-MiB granularity and the fact that every valid T5.1 estimate is below one MiB mean public memory equality/over-budget boundaries cannot be expressed; test the exact estimator separately and only test public budget boundaries representable by Core. The bounded metric mask and `int` count keep all valid estimate operands far below `long.MaxValue`; saturating arithmetic remains defensive and maximum-count tests check non-overflowing behavior. Do not change Core or T4 resource contracts.

Median/quantiles/MAD about median, trimmed means, skewness, kurtosis, covariance and coefficient-of-variation are not in the initial API. They require separate interpolation, finite-sample and stability conventions.

## Differential analysis

API proposal in `TensorSpace.SignalProcessing.Analysis.Differential`:

```csharp
public sealed class BackwardDifferenceAnalyzer
{
	public NumericResult<FirstDifferenceResult> FirstDifference(
		SampledSeries input, NumericContext context);
	public NumericResult<FirstDividedDifferenceResult> FirstDividedDifference(
		SampledSeries input, NumericContext context);
	public NumericResult<SecondDifferenceResult> SecondDifference(
		SampledSeries input, NumericContext context);
	public NumericResult<SecondDividedDifferenceResult> SecondDividedDifference(
		SampledSeries input, NumericContext context);
}

```

Require finite samples, a uniform axis with positive finite interval `h`, `N >= 2` / `N >= 3`, respectively. Each result contains one requested difference series, algorithm identity, input/output counts, `h` and units, warm-up, input/output-local mapping, evaluation-coordinate offset and causal availability offset. Raw first and second differences have value unit. Divided first difference has value-unit/sample-interval-unit; divided second difference has value-unit/(sample-interval-unit)^2. Do not label any finite difference an exact derivative. Separate APIs prevent an unrepresentable raw difference from invalidating a derivative estimate that could be represented after division, or vice versa. For every raw stencil, form the short linear combination exactly in dyadic integer units before one final conversion. Divided APIs convert the exact numerator divided by the exact binary64 `h^r` directly to binary64; they never require the raw numerator or `h^r` to be representable. Round nearest, ties-to-even; final overflow fails; correctly rounded nonzero underflow is allowed with sign preserved.

First output local `j` maps to input endpoint `j+1`, is available at that endpoint, and evaluates the secant over `[j,j+1]` at `j+1/2`. Second output `j` maps to input endpoint `j+2`, is available there, and evaluates the centered three-point second-difference estimate at `j+1`. Output counts are `N-1` and `N-2`; no leading padding or unavailable boundary placeholders. Results report only the immediate input-to-output mapping; when the input was previously transformed, consumers add its retained original-coordinate offset. No framework silently carries that prior offset. Exact cancellation in raw or divided differences yields canonical `+0`; a nonzero negative underflow preserves `-0`, and positive underflow is `+0`. No forward, centered first-derivative, or higher-order method is proposed initially.

T5.2 uses a 34-limb exact signed accumulator for each raw stencil and converts the complete signed integer combination once. The second stencil adds the two outer samples and removes the middle sample twice; it never forms `2*x` in floating point or subtracts rounded first differences. Divided operations decode `h` exactly as a normalized at-most-53-bit significand times a power of two, then round the exact rational directly. A proven nonzero result rounded to zero produces one aggregated `analysis.nonzero_underflow` warning with the total count and first output index. A requested result rounding to infinity fails atomically with `analysis.numerical_failure`.

The approved version-1 work estimate is `W=N+(T_r+4)*K`, `K=N-r`, `T_1=2`, `T_2=4`. The approved additional-memory estimates are `4,096+16*K` bytes for raw differences and `4,096+16*K+24+2*L` bytes for divided differences, where `K` is output count and `L` is the generated output-unit label length in UTF-16 code units. The fixed allowance is a source-inventoried, reasonable operation-owned estimate, not a peak-live bound or process-wide cap; cumulative allocation measurements do not establish peak-live memory. Core's whole-MiB public budget granularity and equality behavior are unchanged.

## Trend analysis

API proposal in `TensorSpace.SignalProcessing.Analysis.Trends`:

```csharp
public sealed class TrendAnalyzer
{
	public NumericResult<LinearTrendResult> AnalyzeGlobal(
		SampledSeries input, NumericContext context);
	public NumericResult<RollingTrendResult> AnalyzeTrailing(
		SampledSeries input, TrailingTrendOptions options,
		NumericContext context);
}
```

The global result describes endpoint net change/slope and the full-record centered OLS intercept, slope per sample, slope per declared time interval (`beta/h`), residual RMS, and coefficient of determination. Reuse `HarmonicRegressor.Fit` with an empty frequency list and `includeLinearTrend: true`; source verification confirms `p=2`, `N>=2`, centered coordinates, and no constant-input rejection in this T2 path. Its unchanged resource formulas are `T2WorkV2(N,2)=26N+32` and `T2MemV2(N,2)=8*(12N+196)` bytes. Trend work v1 is `W_global=T2WorkV2(N,2)+3N+4=29N+36`, including the separate input-validation pass and exact source/residual metric passes. Derive R-squared from exact/scaled source/residual norms. T1 `SignalPreprocessor.DetrendLinear` is an independent cross-check; do not create a second regression solver. Center is `(N-1)/2`, intercept is fitted value at that center, and sample-coordinate slope is in value-unit/sample. Physical-coordinate slope is in value-unit per `SampleIntervalUnit`, without unit conversion. Require a finite uniform series and at least two observations.

The rolling result uses immutable window length `w >= 2`, trailing complete windows, output count `O=N-w+1`, output endpoint mapping `j -> j+w-1`, and a center coordinate `j+(w-1)/2` in input-local coordinates. Each output has intercept at its own centered window, slope/sample, slope/interval, residual RMS and R-squared metric. It is trailing, causal at the right endpoint, and prefix-consistent. Reuse `HarmonicRegressor.Fit` per window; no new solver/recurrence. Version-1 work is `N + O*(T2WorkV2(w,2)+4w+2) = N+O*(30w+34)`: input validation; mutable window copy and immutable `SampledSeries` validation; T2 v2 work; source/residual metric visits; and retained record plus immutable publication. Peak estimated memory includes `T2MemV2(w,2)`, `2w*sizeof(double)` for both window representations, `2O*sizeof(TrendWindowSummary)` for builder/immutable outputs, exact R-squared scratch and fixed metadata. Preflight the full saturated total once. The aggregate estimate is not itself the minimum accepted public memory budget because Core expresses nested T2 reservations only in whole MiB. For `A=aggregate estimate`, `F=T2 estimate`, `R=A-F`, and `B=1,048,576`, require `nestedMinimumMiB=ceil(F/B)` and `outerMinimumMiB=ceil((R+B*nestedMinimumMiB)/B)`. Preflight this outer minimum before finite-input scanning or allocation, report it in resource failures, and floor available nested bytes rather than rounding upward. Use one operation stopwatch and cancellation token; each fit receives that same token and a nested wall-clock allowance derived from the remaining outer budget, never a reset operation budget.

Implemented API in `TensorSpace.SignalProcessing.Analysis.Trends`:

```csharp
public sealed class TrendAnalyzer
{
	public NumericResult<LinearTrendResult> AnalyzeGlobal(
		SampledSeries input, NumericContext context);
	public NumericResult<RollingTrendResult> AnalyzeTrailing(
		SampledSeries input, TrailingTrendOptions options,
		NumericContext context);
}
```

The global result describes endpoint net change/slope and the full-record centered OLS intercept, slope per sample, slope per declared time interval (`beta/h`), residual RMS, and coefficient of determination. Reuse `HarmonicRegressor.Fit` with an empty frequency list and `includeLinearTrend: true`; source verification confirms `p=2`, `N>=2`, centered coordinates, and no constant-input rejection in this T2 path. Its unchanged resource formulas are `T2WorkV2(N,2)=26N+32` and `T2MemV2(N,2)=8*(12N+196)` bytes. Trend work v1 is `W_global=T2WorkV2(N,2)+3N+4=29N+36`, including the separate input-validation pass and exact source/residual metric passes. Derive R-squared from exact/scaled source/residual norms. T1 `SignalPreprocessor.DetrendLinear` is an independent cross-check; do not create a second regression solver. Center is `(N-1)/2`, intercept is fitted value at that center, and sample-coordinate slope is in value-unit/sample. Physical-coordinate slope is in value-unit per `SampleIntervalUnit`, without unit conversion. Require a finite uniform series and at least two observations.

The rolling result uses immutable window length `w >= 2`, trailing complete windows, output count `O=N-w+1`, output endpoint mapping `j -> j+w-1`, and a center coordinate `j+(w-1)/2` in input-local coordinates. Each output has intercept at its own centered window, slope/sample, slope/interval, residual RMS and R-squared metric. It is trailing, causal at the right endpoint, and prefix-consistent. Reuse `HarmonicRegressor.Fit` per window; no new solver/recurrence. Version-1 work is `N + O*(T2WorkV2(w,2)+4w+2) = N+O*(30w+34)`: input validation; mutable window copy and immutable `SampledSeries` validation; T2 v2 work; source/residual metric visits; and retained record plus immutable publication. Peak estimated memory includes `T2MemV2(w,2)`, `2w*sizeof(double)` for both window representations, `2O*sizeof(TrendWindowSummary)` for builder/immutable outputs, exact R-squared scratch and fixed metadata. Preflight the full saturated total once. The aggregate estimate is not itself the minimum accepted public memory budget because Core expresses nested T2 reservations only in whole MiB. For `A=aggregate estimate`, `F=T2 estimate`, `R=A-F`, and `B=1,048,576`, require `nestedMinimumMiB=ceil(F/B)` and `outerMinimumMiB=ceil((R+B*nestedMinimumMiB)/B)`. Preflight this outer minimum before finite-input scanning or allocation, report it in resource failures, and floor available nested bytes rather than rounding upward. Use one operation stopwatch and cancellation token; each fit receives that same token and a nested wall-clock allowance derived from the remaining outer budget, never a reset operation budget.

The trend analysis remains descriptive only: slopes are never direction classes, and R-squared is not a forecast metric.

## Turning points

Accepted T5.4 API in `TensorSpace.SignalProcessing.Analysis.TurningPoints`:

```csharp
public sealed class LocalExtremaDetector
{
	public NumericResult<TurningPointResult> Detect(
		SampledSeries input, NumericContext context);
}
```

Require a non-null context and input, a uniform axis with a positive finite sample interval and explicit unit, finite observations regardless of input policies, and at least three observations. Programmer null errors follow existing Core conventions; timestamped axes, nonfinite values, and short records use the stable analysis failures. Resource preflight precedes finite-value scanning and detection.

Partition the record into maximal runs of numerically equal finite observations. A run `[a,b]` is eligible only when `a>0` and `b<N-1`; it is a maximum exactly when `x[a-1] < x[a] && x[a] > x[b+1]`, and a minimum exactly when `x[a-1] > x[a] && x[a] < x[b+1]`. Use direct exact IEEE comparisons, not differences, products, tolerance, or bitwise equality. Thus `-0` and `+0` share a plateau while the original representative sample's binary64 value bits are retained.

Return chronologically ordered immutable extrema with kind, representative input-local index, original value (unit is `Diagnostics.InputValueUnit`), full plateau bounds, confirmation and availability indices. For `[a,b]`, the representative is `a+(b-a)/2` using integer division, and confirmation/earliest availability is `b+1`. Strict extrema have `a=b=i`, so confirmation/availability is `i+1`. Endpoint-touching runs, including flat records, are excluded. The representative is a historical sample location, not the availability coordinate; a complete batch result does not imply incremental publication. Prefix comparisons include only events whose confirmation is no later than the prefix endpoint.

When composing a result from a transformed series with explicit input-local offset `q`, the consumer adds `q` to the representative, both plateau bounds, confirmation and availability. For trailing SMA width `m`, `q=m-1`; its phase delay remains separate and is not subtracted from confirmation. This does not claim that a smoothed extremum is also an extremum of the raw input. Core receives no implicit origin tracking.

The immutable public `TurningPoint` is a compact readonly value type; `TurningPointResult.TurningPoints` is an `ImmutableArray<TurningPoint>` built only after complete detection. Diagnostics report input/event/max/min/strict/plateau counts, units/policies, sample interval, coordinate and confirmation conventions, and versioned preflight/realized work and memory estimates. No public mutable buffer or setter is exposed. Detector-produced events carry the validated turning-point semantics described here. Because this public readonly record struct can be default-initialized by callers, `default(TurningPoint)` is not a validated confirmed event and must not be interpreted as one.

Version-1 work is `W_actual=2*N+2*K` for validated/detection visits and event construction/publication; this is a logical inventory, not CPU instruction count. With maximum `K_max=N-2`, preflight uses `W_preflight=2*N+2*(N-2)=4*N-4` and authorization is checked only against that conservative value. Diagnostics distinguish `PreflightEstimatedWorkUnits` from `RealizedEstimatedWorkUnits`/`EstimatedWorkUnits`.

The approved version-1 memory estimate is `M_preflight=4096+2*(N-2)*Unsafe.SizeOf<TurningPoint>()` bytes. `Unsafe.SizeOf<TurningPoint>()` is 32 bytes on the measured Windows x64 .NET 10.0.15 runtime and includes managed-array element layout/padding. The reviewer approved the source-inventoried 4,096-byte fixed allowance for result/diagnostic objects, immutable wrappers, bounded phase labels/metadata, execution state and array/object headers. The dynamically grown builder never exceeds `N-2`; `Array.Resize` temporarily overlaps old/new buffers, and the final exact-sized array is transferred to immutable ownership without another event-array copy. At growth or final resizing, overlap is covered by the two-array term. Empty results allocate no event array; sparse results avoid worst-case reservation. Input storage is caller-owned and excluded. This is an operation-owned engineering estimate, not a measured peak-live bound, cumulative allocation ceiling, process memory cap, or universal allocation guarantee.

Use one operation stopwatch and execution context. Deterministic checkpoints cover entry/preflight, finite validation, the outer maximal-run scan, bounded intervals within long plateaus, each event construction, immutable publication, and a final checkpoint after the complete successful `NumericResult` exists. Cancellation/time/budget failure publishes no partial extrema. No per-observation phase strings, nested operation or temporary per-sample collection is used.

Initial scope has no prominence/magnitude threshold or minimum-separation filter. A future absolute magnitude threshold could be expressed in `ValueUnit` and require both adjacent side excursions (or plateau-to-outer-neighbor drops) to meet it; a relative threshold would need an explicit positive finite value-unit scale supplied by the caller, not an implicit whole-record range. Neither definition is included now. Classic prominence can require searching farther for bases and may be retrospective. A future minimum separation would be integer samples; to preserve causality it could suppress a later candidate against an already confirmed earlier event, never replace/re-rank the earlier event using future observations. All require a separate design. Strict/plateau extrema ordering and prefix consistency apply to the confirmed set only.

## Spectrum and harmonic/residual descriptions

API contract in `TensorSpace.SignalProcessing.Analysis.Spectral`:

```csharp
[Flags]
public enum SpectrumMetricSelection
{
	None = 0,
	TotalWindowEnergyNormalizedMeanSquare = 1 << 0,
	BandWindowEnergyNormalizedMeanSquare = 1 << 1,
	RelativeBandPower = 1 << 2,
	DominantFrequency = 1 << 3,
	DominantPeriod = 1 << 4,
	SpectralCentroid = 1 << 5,
	All = (1 << 6) - 1
}

public sealed class SpectrumDescriptionOptions
{
	public SpectrumDescriptionOptions(
		SpectrumMetricSelection metrics = SpectrumMetricSelection.All,
		IEnumerable<FrequencyBand>? bands = null);
	public SpectrumMetricSelection Metrics { get; }
	public ImmutableArray<FrequencyBand> Bands { get; }
}

public sealed class SpectrumDescriber
{
	public NumericResult<SpectrumDescription> Describe(
		SpectrumResult spectrum, string valueUnit,
		SpectrumDescriptionOptions options,
		NumericContext context);
}

public sealed class ResidualDescriptionOptions
{
	public ResidualDescriptionOptions(
		DescriptiveStatisticsOptions statistics,
		bool includeEnergy = false);
	public DescriptiveStatisticsOptions Statistics { get; }
	public bool IncludeEnergy { get; }
}

public sealed class ResidualDescriber
{
	public NumericResult<ResidualDescription> Describe(
		SampledSeries residuals, ResidualDescriptionOptions options,
		NumericContext context);
	public NumericResult<ResidualDescription> Describe(
		HarmonicFitResult fit, ResidualDescriptionOptions options,
		NumericContext context);
}
```

The previously documented strict domain `upper <= theoreticalNyquist` conflicts with the F11 requirement to allow the exact final returned T1 bin center when its binary64 value lies above exact Nyquist. The independent reviewer approved accepting an upper bound when the exact dyadic comparison `2*h*upper <= 1` succeeds, or when it equals the validated final returned center exactly. This is a one-coordinate representational exception, not an epsilon/ULP tolerance; all other out-of-domain bounds fail. The exact theoretical boundary uses the declared binary64 interval `h`; do not evaluate `2*h` or `N*df/2` through unsafe rounded products. T1 forms `df` by exponent normalization and each coordinate as the rounded product `k*df`; the final coordinate may round above or below exact theoretical Nyquist. The final returned bin is mathematically at Nyquist for even N and below it for odd N. Bin centers are lower-inclusive/upper-exclusive; if upper equals the final returned center, include that final bin. A band containing no bin centers has available `+0` band mean-square; its relative band power is available `+0` when the exact supplied-bin total is positive, even if its rounded total metric underflows to zero. Overlapping bands are allowed and need not sum to total. Public T1 fixtures now cover exactly representable Nyquist and its predecessor/successor, an odd-length final center and empty odd band, final-center equality inclusion, rounded final centers on both sides of Nyquist, and an extreme supported interval. The above/below helper fixtures and reachable public T1 outputs are distinguished in the numerical specification.

When `BandWindowEnergyNormalizedMeanSquare` or `RelativeBandPower` is selected, at least one band is required; when neither is selected the band collection must be empty. Consequently the signature's default `All` selection requires caller-supplied bands; `new SpectrumDescriptionOptions()` is not a valid complete-spectrum request and no implicit full-spectrum band is created. Relative bands and centroid are undefined (`analysis.zero_total_power`) only when the exact supplied-bin total is zero; dominant bin/frequency/period are undefined if all stored bins are zero; DC period is undefined (`analysis.zero_frequency`). Only requested metrics are evaluated: an unrequested unrepresentable total/band mean-square cannot fail a dominant-frequency-only request. The value-unit argument is required and nonblank because `SpectrumResult` has no `ValueUnit` field.

Reuse T1's unnormalized forward DFT and existing one-sided PSD normalization, not raw squared FFT magnitudes. `sum(PSD[k] * df)` over all bins is mathematically `sum((x[n]w[n])^2)/sum(w[n]^2)`, a window-energy-normalized mean square, not physical energy. For a rectangular window this is the record's mean square. T1 stores rounded PSD and resolution values, so T5 does not promise exact recovery of the original time-domain mean square from those rounded values. DC and even-N Nyquist are not doubled; all other one-sided bins are. The current implementation uses exact nonnegative fixed-width integer sums/products and rational rounding, not approximate exponent-scaled arithmetic. Final overflow of a requested metric fails atomically; correctly rounded positive underflow returns `+0` with `analysis.nonzero_underflow` only when the exact supplied-value calculation proves the selected result nonzero. A stored zero PSD bin is treated as zero; T5 cannot recover power already rounded away by T1. Windowing/leakage and short-record resolution remain limitations.

Harmonic component amplitudes/frequencies/phases and existing diagnostics are already exposed on `HarmonicFitResult`; T5 reuses those fields, without energy additivity assumptions. `ResidualDescriptionOptions` selects T5.1 statistics plus optional residual energy. The fit overload excludes RMS from nested T5.1 selection and publishes `ResidualRootMeanSquare` exactly when selected; caller selection metadata is retained and T2 diagnostics/warnings are preserved. Residual energy is the direct exact sum `sum(r[i]^2)`, calculated only when selected, and has value-unit squared; it is not RMS or `N*RMS^2`. Do not label residuals random noise. No fit `R²` is proposed until source identity/alignment is approved.

## Failure codes and diagnostics

Stable operation errors are fixed as `analysis.invalid_axis_kind`, `analysis.non_finite_input`, `analysis.insufficient_samples`, `analysis.invalid_spectrum`, `analysis.invalid_band`, `analysis.numerical_failure`, `analysis.cancellation_requested`, `analysis.resource_budget_exceeded`, and `analysis.time_budget_exceeded`. Unknown metric bits and malformed `FrequencyBand` constructor arguments are programmer errors and use the existing argument-exception pattern, not a `NumericResult` error code. Metric reasons include `analysis.metric_not_requested`, `analysis.insufficient_observations`, `analysis.constant_observations`, `analysis.zero_total_power`, and `analysis.zero_frequency`; the negative-R² warning is `analysis.r_squared_below_zero`, and proven underflow warning is `analysis.nonzero_underflow`. Never reuse unrelated `smoothing.*`, `spectral.*`, or `harmonic.*` codes for a T5-owned failure. Preserve stage errors/warnings when a reused API fails; do not catch broadly or convert exceptions into success.

Each result reports algorithm descriptor/version, input/output counts, units, sampling assumptions, retrospective/causal scope, applicable alignment/evaluation/availability conventions, options, warnings, and versioned estimated work/additional memory. Spectrum diagnostics retain sample/bin/band counts and supplied T1 interval/resolution; residual diagnostics retain axis kind and, for fit input, the original T2 diagnostics. Statistics record axis kind but need no interval; uniform-only operations record exact interval/unit. Results are published only after complete finite-output validation and final cancellation/time checks.

## T5.6 independent acceptance and final T5 closure

Independent review accepted the T5.6 implementation and F32–F35 evidence refinement. F36 removed only the tracked zero-byte allocation-probe file. F37 verified that the non-extremum plateau fixture already exists in `TurningPoints/LocalExtremaDetectorTests.cs::PrefixResultsContainExactlyThePreviouslyConfirmedCompleteEvents`; no duplicate test or production change was needed. Final Release/package/consumer and hosted evidence, including the distinction between inspected workflow #65 job logs and workflow #66's conclusion-only verification, is in the validation report. The accepted benchmark evidence limitations remain explicit; unavailable historical samples and the temporary F12 patch were not reconstructed.

## Historical T5.1–T5.5 acceptance record and deferred hardening

1. T5.1 uses exact binary64 integer units; proof bounds are `u<2^2098`, `|S|<2^2129`, `Q<2^4227`, `NQ,S^2,C<2^4258`, and `A<2^2161`. Thus 34 limbs hold signed sums/MAD and 67 hold moments/products/comparisons. Denominators are below `2^62`. Rational conversion comparison intermediates are bounded below 3234 bits; square-root candidate/midpoint products below 4260 bits, within the 4288-bit workspace. Checked limb operations reject any impossible carry/borrow/capacity violation.
2. Correct-rounding uses a binary search over ordered positive finite binary64 encodings and exact integer comparison to each candidate and its adjacent-value midpoint. Square roots compare exact candidate squares and exact midpoint squares to the rational numerator; neither variance nor mean-square is rounded first. Ties use the retained significand low bit (ties-to-even); the overflow midpoint fails; underflow to signed zero succeeds. F9 is covered by `[0, 2^-1074]`; F10 is resolved by a valid default `NotRequested` struct, private state constructors, stable reason, guarded `Value`, and false `TryGetValue`.
3. Statistics resource estimate v1 is finalized: work `W=N+E*N+A*N+D*N+2G`; memory `1368+8*L(mask)`. The original `512+8*L(mask)` proposal is superseded, not a released version. Independent review approved the 856-byte increase to the fixed allowance. Observed cumulative allocations were 1,944 bytes for MAD (original estimate 1,864; approved estimate 2,720) and 3,624 for All (3,472; 4,328). These measurements are not peak-live memory and do not prove that the original formula underestimated peak live memory; the approved formula is an engineering estimate, not a universal upper bound. The fixed allowance rationale and resource inventory are in this document's Statistics contracts section and `T5-NUMERICAL-SPEC.md`. N=1 undefined-only sample requests incur only validation work and the fixed allowance. The valid-input work estimate cannot overflow `long` because `N<=int.MaxValue` and there are at most four N-sized passes plus two endpoint visits; saturating helpers remain used. Core's whole-MiB memory budget granularity makes exact in-context memory equality/over-budget boundaries unreachable for these sub-MiB workspaces. Internal estimator tests verify exact byte counts; public tests exercise only representable memory-budget boundaries and work-budget rejection/equality. No T4 version-1 estimate changed.
4. T5.2 implementation uses exact 34-limb signed stencils, direct interval-rational conversion, normalized interval significands, signed correctly-rounded underflow, and bounded immutable diagnostics. The implementation is commit `8fe4880544f4173f80341fde1deee432a52a25e5`; the F3 arithmetic hardening is `3ef00e54762189adaadf6c2599c430eb4a35d7d0`. Hosted run [#48](https://github.com/MarbleTree/TensorSpace/actions/runs/45735383673) passed for the exact implementation SHA on Ubuntu job [139627243991](https://github.com/MarbleTree/TensorSpace/actions/runs/45735383673/job/139627243991) and Windows job [139627244164](https://github.com/MarbleTree/TensorSpace/actions/runs/45735383673/job/139627244164). Each platform passed restore, Release build/tests, all three packages, the scientific consumer, and isolated external NuGet consumer: Core 34, SignalProcessing 414, Serialization.Json 24 (472 total), zero failures/skips, zero compiler/build/consumer warnings/errors. Thirty tests were added over the 442-test T5.1 baseline (eight F3 helper tests and 22 differential cases). Run #49 for the validation-documentation commit concluded successfully; its individual job logs were not independently inspected. No T5.3 implementation has begun.
5. T5.5 accepted refinement SHA `79473d3b328c59ef9294208c73ae2dfc918a5b99` is based on accepted T5.4 baseline `fb3c9ca24f638db48e70cf581aeaf6f29b31f245`; original implementation SHA was `a8329327d26d61c55061f975d717733c39ddf1c9`. The external reviewer accepted the existing SignalProcessing assembly boundary, `Analysis.Spectral`/`Analysis.Residual` namespaces, immutable typed results, exact fixed-width reductions and capacity bounds, existing T5.3 rational converter reuse, F11 policy, F26–F29 refinements, T2 authoritative RMS reuse, direct residual energy, v1 work/memory formulas, benchmark methodology and exact-SHA hosted validation. Run #59 was inspected on both platforms: Core 34/34, SignalProcessing 516/516, Serialization.Json 24/24 (574/574 per platform), zero failures/skips/build warnings/errors, all three production packages, and both consumers. Workflow #60 for documentation SHA `e7ffb67461ea07482c3d435ef07133ed04199856` succeeded; the reviewer verified the workflow conclusion only, not its individual job logs. Final formulas and caveats are specified in `T5-NUMERICAL-SPEC.md`. Fit `R²` remains excluded pending source identity. At T5.5 closure, T5.6 awaited separate authorization; this is a historical stage record superseded by the current closure status above.
6. Exact result class/layout names and serializer implications were reviewed; no JSON schema change is proposed. F3 is resolved in commit `3ef00e54762189adaadf6c2599c430eb4a35d7d0`: fixed-width helper operand/destination sizes, aliasing, shifts, carry/borrow, zero-high-limb and failure-state contracts are documented, with eight focused tests.
7. F4: add further independently derived literal-bit rational and square-root rounding fixtures during T5.6, preserving BigInteger reference tests.
8. F12: the source currently forms the `UInt128` squared interval significand inside the second-divided-difference output loop. The numerical specification describes this current behavior; explicit loop-invariant hoisting is deferred to T5.6, with no compiler optimization assumed.
9. F13: the final execution checkpoint currently occurs before `ConvertResult` constructs the public typed result from the internal computation. That remaining construction is bounded. Evaluate moving the checkpoint after typed-result construction during T5.6 execution-contract hardening; no T5.2 production change is required.
10. F14: during T5.6, benchmark and verify against independent expected-bit tests the existing correctly rounded mean converter with divisor one for raw differences, exact power-of-two interval conversion, more efficient general rational conversion, and hoisting the invariant interval square. Preserve the current rounding/failure behavior; no approximate mode is authorized.
11. F15: distinguish development-stage numerical/implementation and resource reviews from the external independent acceptance review. The T5.2 acceptance scope and limitations are recorded above; its resource estimate remains an engineering estimate rather than a peak-live guarantee. These are review limitations, not new implementation gates.
12. T5.3 implementation SHA `76646c00fa4ff68ca2d16427d164cea6375b4712` is accepted, with validation documentation SHA `b59d1e91dbd05b4b262eebe5ba88a55442689a64`. The external independent reviewer inspected the exact run #52 job logs and accepted the implementation with no blocking numerical, architectural, resource-accounting, or execution-contract findings. Windows and Ubuntu each passed 517/517 tests (Core 34, SignalProcessing 459, Serialization.Json 24), with zero failures/skips or compiler warnings/errors, all three version 1.0.0 production packages, and both consumers. The approved work estimates are `W_global=29*N+36` and `W_trailing=N+O*(30*w+34)`. The memory estimates remain `M_global=T2MemV2(N,2)+4032+4096+unitLabelBytes` and `M_trailing=T2MemV2(w,2)+16*w+2*O*sizeof(TrendWindowSummary)+4032+4096+unitLabelBytes`; preserve runtime summary sizing and conservative whole-MiB nested reservation. These are operation-owned engineering estimates, not measured peak-live or cumulative-allocation limits. F16–F20 are closed.
13. **F21 — Allocation pressure (T5.6, nonblocking):** profile temporary execution-phase strings in per-observation loops and cumulative allocation pressure from repeated T2 fits using reproducible profiling and matched Release benchmarks. Preserve exact arithmetic, T2 regression semantics, cancellation/time checkpoints, and atomic publication. No alternative rolling regression solver without separate design approval.
14. **F22 — Concurrent numerical-result coverage (T5.6, nonblocking):** compare complete numerical outputs, metric states, coordinates, and relevant diagnostics from concurrent calls against sequential references under the same runtime. Do not assert unsupported cross-platform bitwise guarantees for T2 regression.
15. **F23 — Execution-checkpoint overhead (T5.6, nonblocking):** profile the substantial reported performance difference between monotone and constant signals using matched Release benchmarks. Frequent run-boundary and plateau-scan checks are a possible contributor, not an established cause. Preserve bounded cancellation latency, long-plateau checks, elapsed-time semantics, final publication checks, atomic failure, and exact event semantics.
16. **F24 — Additional independent causality fixtures (T5.6, nonblocking):** add explicit modifications strictly beyond a confirmed event, literal expected original-coordinate mappings after SMA2/SMA3/SMA5, and long interior-plateau prefix cases. Compare complete event records, including representative value bits.
17. **F25 — Default `TurningPoint` semantics (resolved in documentation):** detector-produced events are validated confirmed extrema; caller-default-initialized `TurningPoint` values are not validated events. No enum, layout, or production API changes.
18. **F30 — Spectral benchmark timing variability (T5.6, nonblocking):** investigate the relative-B8 versus all-metrics-B8 difference under matched Release conditions, varied case ordering and sufficient warmup. Record reproducible medians, allocations, environment and independent correctness evidence; do not speculate about causes or change exact arithmetic/cancellation semantics.
19. **F31 — Documentation and validation traceability (T5.6, nonblocking):** explain test removals and fixture reachability, preserve accurate test-retention claims, distinguish historical F11 staging from the accepted policy, and benchmark approximately one million returned spectral bins where practical. State input observation count N separately from one-sided returned-bin count K and record practical limits.

T5.4 implementation SHA `239a184b1bccaa60ae2ff209bef4bdefa6b8b5bb`, based on accepted baseline `933b5d7a3624b0792a2ccf4585161f5c725c2e74`, passed external independent review and exact-SHA hosted run [#55](https://github.com/MarbleTree/TensorSpace/actions/runs/45860694042). The reviewer inspected Windows job [140050623496](https://github.com/MarbleTree/TensorSpace/actions/runs/45860694042/job/140050623496) and Ubuntu job [140050623898](https://github.com/MarbleTree/TensorSpace/actions/runs/45860694042/job/140050623898); each passed 534/534 tests (Core 34, SignalProcessing 476, Serialization.Json 24), zero failures/skips/warnings/errors, all three production packages, and both consumers. Validation-documentation SHA `501816284b2d6a9d14ee3c515c6e73a63be3930e` passed run [#56](https://github.com/MarbleTree/TensorSpace/actions/runs/45861089374); its workflow conclusion was verified, but individual job logs were not independently inspected. T5.4 is accepted and closed. F23–F24 remain nonblocking T5.6 findings; F25 is resolved. Preserve F4, F11, F12–F15, and F21–F22 at their existing gates. **Historical T5.4 closure status:** T5.5 was then separately authorized from `fb3c9ca24f638db48e70cf581aeaf6f29b31f245`; that point-in-time statement is superseded by the independent T5.5 acceptance record above. T5.6 is ready for separate authorization, not authorized.
