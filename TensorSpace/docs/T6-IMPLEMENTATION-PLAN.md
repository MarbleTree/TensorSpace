# T6 Fourier Implementation Plan (design only)

**Status:** T6.0 design. **Nothing in this plan is implemented.** The plan exists so that T6.1 implementation can be reviewed against a fixed, pre-committed shape. No stage below authorizes the next.

**Baseline:** `499e2dff34637386bdea82663d0871fe08fe6392`.

---

## 1. Stage boundaries

| Stage | Scope | Must not change |
|---|---|---|
| **T6.1** | `FourierNormalization`, complex `Forward`/`Inverse`, `FourierTransformResult`, backend path metadata, budgets, checkpoints, error/warning codes | Any existing public API, any `spectral.*` code, any T5 description |
| **T6.2** | `FourierBinCoordinate`, `FourierFrequencyUtility`, `FourierFrequencyAxis`, `Shift`/`InverseShift` | T6.1 numerical behavior |
| **T6.3** | `ForwardReal`, `FourierRealReconstructor` + symmetry validation | T6.1/T6.2 behavior |
| **T6.4** | Validation record, benchmark methodology, hardening, closure | Any contract |

Each stage ends with independent review plus exact-SHA hosted Windows/Ubuntu validation, following the established gate pattern. No package publication, no release tag, no Aetherion change.

## 2. Proposed file layout

Production, inside the existing assembly (no new project, no new dependency):

```
src/TensorSpace.SignalProcessing/Fourier/
	FourierNormalization.cs
	FourierTransform.cs
	FourierTransformResult.cs
	FourierBackendPath.cs
	FourierRealReconstructor.cs
	FourierRealReconstructionResult.cs
	FourierFrequencyUtility.cs
	FourierBinCoordinate.cs
	FourierFrequencyAxis.cs
	FourierShift.cs
	FourierShiftResult.cs
	FourierErrorCodes.cs
	FourierWarningCodes.cs
```

Tests (new folder alongside the existing `Analysis`, `Spectral`, `Harmonic` folders):

```
tests/TensorSpace.SignalProcessing.Tests/Fourier/
	FourierReferenceTests.cs
	FourierNormalizationTests.cs
	FourierRoundTripTests.cs
	FourierParsevalTests.cs
	FourierSymmetryTests.cs
	FourierFrequencyBinTests.cs
	FourierShiftTests.cs
	FourierRealReconstructionTests.cs
	FourierFailureTests.cs
	FourierExecutionTests.cs
	FourierConcurrencyTests.cs
	FourierBoundaryTests.cs
```

`FourierBoundaryTests.cs` asserts the architecture boundary: the Fourier namespace introduces no finance type, no pipeline framework, no dependency, and does not reach into `…Spectral` internals.

## 3. Ordered implementation steps (T6.1)

1. **Preflight argument validation.** Null checks (`ArgumentNullException.ThrowIfNull`), `ValidateEnum` on `normalization`, `Length >= 1` (empty → `fourier.empty_input`), finite-element scan of the input (→ `fourier.non_finite_input`).
2. **Backend path determination.** `IsPowerOfTwo(N)` → `Radix2`, `InternalTransformLength = N`. Otherwise → `Bluestein`, `InternalTransformLength = CeilingToPowerOfTwo(2N − 1)` computed in `long` and range-checked, with `fourier.non_power_of_two_backend` warning attached to the eventual success.
3. **Work preflight.** Compute `W` (§4), compare with `context.Budget.MaxIterations`, fail `fourier.resource_budget_exceeded`.
4. **Memory preflight.** Compute `M` (§5), compare with `context.Budget.MaxMemoryMegabytes`, fail `fourier.resource_budget_exceeded`.
5. **Provider pinning.** Idempotent, thread-safe selection of the managed provider (D-1). Failure to pin → `fourier.backend_unavailable`.
6. **Private input copy.** Allocate `Complex[N]`, copy element-wise with a checkpoint per element (mirrors the accepted `SpectralEstimator` input loop). This satisfies the no-input-mutation invariant because the vendor mutates in place.
7. **Dispatch checkpoint** labelled `"fourier backend dispatch"`.
8. **Single backend call.** `Fourier.Forward(work, FourierOptions.NoScaling)` or `Fourier.Inverse(work, FourierOptions.NoScaling)`. **No checkpoint inside.**
9. **Post-backend checkpoint** labelled `"fourier backend completion"`.
10. **Output validation pass.** Finite check per element (→ `fourier.non_finite_output`), checkpointed per element.
11. **Normalization pass.** Multiply every element by `ScaleFactor`, checkpointed per element. Kept separate from validation so the applied factor is testable in isolation.
12. **Result construction.** `ImmutableArray<Complex>.Builder` → `MoveToImmutable()`, then `FourierTransformResult`.
13. **Final checkpoint** immediately before publication (the accepted F13 publication-differential pattern).
14. **Return** `NumericResult<FourierTransformResult>.Success(result, warnings)`.

Steps 10–11 may be fused only if a benchmark demonstrates benefit; the fused form must preserve the per-element checkpoint sequence and the reported `ScaleFactor`.

## 4. Work estimates (v1)

Engineering estimates from a source inventory of the managed provider, in the same sense as the accepted T1–T5 formulas. They are **preflight estimates**, not measured operation counts, not peak-live memory, and not cumulative allocation ceilings.

Notation: `N` = transform length, `p = ⌈log₂N⌉`, `m = CeilingToPowerOfTwo(2N − 1)` for the Bluestein path.

**Radix-2 path (`N = 2^p`):**

```
W_radix2(N) = N · (log₂N + 3)
```

This is the accepted T1 formula, retained deliberately so that a T6 forward transform and a T1 spectral estimate preflight identically for the same `N`.

**Bluestein path:**

```
W_bluestein(N) = 3 · m · (log₂m + 3) + 8 · m + 12 · N + 4
				 └── three length-m radix-2 transforms ──┘  └fills, pointwise multiply, chirp build, final combine┘
```

Source inventory for the trailing terms: chirp/sequence construction over `N` elements with two transcendental evaluations; `a[m]` and `b[m]` fills; one pointwise complex multiply over `m`; final combine over `N` with a conjugate multiply and a rescale. Constants are engineering counts, not measured instruction counts.

**Real-input forward:** `W = W_path(N) + 4N` for the real→complex expansion.

**Real reconstruction:** `W = W_path(N) + 8N` for symmetry validation plus real extraction.

**Frequency axis:** `W = 4N + 8` (three arrays plus the resolution computation).

**Shift / inverse shift:** `W = 2N` (one read and one write per element, no arithmetic).

**Bin-coordinate utilities:** `W = 1` (constant work, no allocation).

## 5. Memory estimates (v1)

Operation-owned engineering estimates in bytes. Element sizes are to be derived at runtime with the established `Unsafe.SizeOf<T>()` pattern (as accepted for `SpectrumBandDescription`), with the measured x64 values recorded in the specification: `System.Numerics.Complex` = 16 bytes (two `double`s, no boxing in a `Complex[]`), `double` = 8, `int` = 4.

Notation: `N` = transform length, `m = CeilingToPowerOfTwo(2N − 1)`.

| Operation | Estimate | Inventory |
|---|---|---|
| Complex forward/inverse, radix-2 | `32·N + 512` | private `Complex[N]` copy (16·N) + published `ImmutableArray<Complex>` (16·N) + result/wrapper allowance (512) |
| Complex forward/inverse, Bluestein | `48·N + 32·m + 512` | the above plus vendor `sequence[N]` (16·N) plus `a[m]` and `b[m]` (32·m) |
| Real-input forward, radix-2 | `32·N + 512` | `Complex[N]` built directly from the caller's `double[]` + published array |
| Real-input forward, Bluestein | `48·N + 32·m + 512` | as above plus vendor temporaries |
| Real reconstruction, radix-2 | `24·N + 512` | `Complex[N]` copy (16·N) + published `ImmutableArray<double>` (8·N) |
| Real reconstruction, Bluestein | `40·N + 32·m + 512` | as above plus vendor temporaries |
| Frequency axis | `20·N + 1024` | `double[N]` frequency + `double[N]` cycles/sample + `int[N]` signed index + allowance |
| Shift / inverse shift | `16·N + 512` | builder allocated at final size, `MoveToImmutable` transfers without copying |
| Bin-coordinate utilities | `512` | no per-element allocation |

**Explicit distinction (required by the accepted resource vocabulary):** these are preflight, operation-owned estimates. They are **not** measured peak-live memory, **not** cumulative allocation, and **not** process limits. The vendor's `CommonParallel` context allocates its own per-thread structures which are **not** inventoried here; that omission must be stated in the implementation record, not silently absorbed.

**Compatibility note carried forward:** the accepted T1 estimate `16·N + 64·binCount + 512` does not include Bluestein temporaries. T6 documents this gap; it does not silently change T1.

## 6. Cancellation and deadline contract

The operation reuses the accepted `CheckExecution(context, stopwatch, label)` shape: cancellation via `context.CancellationToken.IsCancelled` → `fourier.cancellation_requested`; elapsed time beyond `context.Budget.MaxWallClockTime` → `fourier.time_budget_exceeded`.

Checkpoint sequence for a transform:

```
input validation
  → per-element input copy            (checked each element)
  → backend dispatch
  → [ UNINTERRUPTIBLE BACKEND CALL ]  (no checkpoint exists here)
  → backend completion
  → per-element output validation     (checked each element)
  → per-element normalization         (checked each element)
  → result construction
  → result finalization               (immediately before publication)
```

**Stated limitation, not a workaround:** the vendor Fourier path contains no cancellation, deadline, or progress hook. For `N ≥ 1024` and for every non-power-of-two `N` it also runs on the vendor's global parallel context. Therefore cancellation latency is bounded only by the whole transform. **No bounded cancellation latency inside a transform may be claimed, measured, or implied.** The preflight work estimate is the only mechanism available to a caller who wants to avoid a long transform, and it is an estimate.

## 7. Atomic publication

Results are fully constructed before publication. The final checkpoint sits after result construction and before `NumericResult.Success`, matching the accepted F13 differential. A cancelled or deadline-exceeded operation publishes no partial result and no partially normalized array.

## 8. Thread safety

- Operations hold no mutable static state of their own.
- The vendor provider global and parallel context are shared; the pinning step must be idempotent and race-free (a single guarded initialization, mirroring the accepted pattern of a static lock used once).
- Concurrent calls with immutable inputs must produce identical values and identical failure classification. A concurrency test runs the same transform on several threads and compares bitwise.
- `FourierTransformControl.FreeResources()` is a vendor global that T6 does not call; any resource release is left to the process owner, and that is documented.

## 9. Determinism and provider pinning

- T6.1 selects the managed provider deterministically and records the backend path and internal length in the result.
- The pinning decision is D-1/Q-1 in `T6-ARCHITECTURE.md`. If review rejects pinning, T6.1 must instead record the provider identity as observed and state that results are provider-dependent — the fallback is a documented limitation, not a silent choice.
- Upstream note: the `mathnet/mathnet-numerics` repository stores sources in the Dart language, transpiled to the C# shipped in the 5.0.0 package. Statements in §4 of the architecture document about provider and algorithm structure were read from those Dart sources; the implementation record must re-confirm the corresponding facts against the shipped package's decompiled behavior or its documented release notes before relying on them.

## 10. Reuse requirements (no reimplementation)

| Must reuse | Where | Why |
|---|---|---|
| `SpectralFrequencyResolution.Calculate(length, interval)` | `FourierFrequencyAxis.FrequencyResolution` | Guarantees invariant I-12 (T6 axis equals T1 resolution) |
| `SpectralEstimator` magnitude strategy (scaled hypotenuse) | symmetry residual, any magnitude | Prevents `re² + im²` overflow |
| `NumericResult<T>`, `NumericWarning` | every operation | Accepted failure/warning vocabulary |
| `NumericContext`, `NumericBudget` | every operation | Accepted execution contract |
| `AlgorithmDescriptor`, `AlgorithmCapability` | every operation | Accepted metadata contract |
| `ImmutableArray` builder + `MoveToImmutable` | every published collection | Accepted atomic-publication pattern |

## 11. Prohibited in T6

New production dependency, new assembly, new package version change, release tag, package publication, Aetherion modification, a pipeline or registry framework, `SampledSeries`-bound Fourier transforms, amplitude/PSD derivation inside the Fourier engine, peak detection inside the Fourier engine, hidden padding or windowing, mixed-radix or hand-written FFT implementation, and any finance-specific type or interpretation.

## 12. Acceptance criteria for T6.1–T6.4

1. Full solution Release build with zero warnings and zero errors (`TreatWarningsAsErrors` is already set in `Directory.Build.props`).
2. All 588 accepted baseline tests still pass, unchanged, on Windows and Ubuntu.
3. New Fourier tests pass, with tolerances fixed in `T6-TEST-PLAN.md` before production results exist.
4. Independent direct-DFT reference agreement for every supported length class.
5. No change to any existing public signature, package version, dependency graph, JSON schema, unit, or coordinate convention.
6. Resource estimates recorded as v1 formulas with their inventory and their "estimate, not measurement" caveat.
7. Cancellation limitation stated, not obscured.
8. Exact-SHA hosted workflow validation on both platforms for each stage commit, with job logs inspected.
