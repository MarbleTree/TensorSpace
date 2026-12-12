# T6 Fourier Implementation Plan (design only)

**Status:** T6.0 design, refined at T6.0-R1. **Nothing in this plan is implemented.** The plan exists so that T6.1 implementation can be reviewed against a fixed, pre-committed shape. No stage below authorizes the next.

**T6.0 baseline:** `499e2dff34637386bdea82663d0871fe08fe6392`. **T6.0-R1 baseline:** `689c9a1257f8d29a86c92a114a55e34e71fc938f`. Findings F01–F15 are resolved in `T6.0-REVIEW-REFINEMENT.md`.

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
	FourierTransform.cs                 // complex Forward and Inverse
	FourierForwardDescriptor.cs         // F13: distinct forward/inverse descriptors
	FourierInverseDescriptor.cs
	FourierTransformResult.cs
	FourierBackendProvenance.cs         // F12: one provenance type, used by every operation
	FourierNormalizationScale.cs        // ScaleFactor computation + underflow diagnostics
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

1. **Argument-shape validation.** Null checks (`ArgumentNullException.ThrowIfNull`), `ValidateEnum` on `normalization`, `Length >= 1` (empty → `fourier.empty_input`), and `Length <= MaxSupportedTransformLength` (§4.3, → `fourier.unsupported_length`).
2. **Checked derived quantities.** Compute, in `long`, with explicit overflow checks (`AddChecked`/`MulChecked` helpers, no silent wrap):
   * `twoNMinusOne = 2·N − 1`
   * `m = CeilingToPowerOfTwo(twoNMinusOne)` for the non-power-of-two path
   * array byte sizes `16·N`, `16·m`, `8·N`, `4·N`
   * the work estimate `W` (§4) and the memory estimate `M` (§5)
   Any checked overflow fails with `fourier.unsupported_length` before allocation.
3. **Finite-input validation pass.** Scan every element; any NaN or ±∞ → `fourier.non_finite_input`, with a per-element execution checkpoint. This pass runs **before** preflight and before allocation, so a non-finite input never reaches the backend.
4. **Work preflight.** `W > context.Budget.MaxIterations` → `fourier.resource_budget_exceeded`.
5. **Memory preflight.** `M > context.Budget.MaxMemoryMegabytes · 1024 · 1024` → `fourier.resource_budget_exceeded`. Both preflights precede **any** substantial allocation and any unbounded linear work beyond the single input scan.
6. **Provider acquisition (F01).** Obtain the operation's **private, isolated** managed provider instance (§9). No read of, write to, or initialization of `FourierTransformControl.Provider` occurs anywhere. Acquisition cannot fail for the managed provider (the class is constructible and `IsAvailable()` is `true` by source), so `fourier.backend_unavailable` is retained only for a future provider-selection change and is not reachable in T6.1 as designed.
7. **Private work buffer.** Allocate `Complex[N]` and copy element-wise with a checkpoint per element. This is required because the vendor permutes and overwrites its argument (§4.6 of the architecture document).
8. **Dispatch checkpoint** labelled `"fourier backend dispatch"`.
9. **Single backend call.** `provider.Forward(work, FourierTransformScaling.NoScaling)` for forward, `provider.Backward(work, FourierTransformScaling.NoScaling)` for inverse. **No checkpoint exists inside this call.**
10. **Post-backend checkpoint** labelled `"fourier backend completion"`.
11. **Output validation pass.** Finite check per element (→ `fourier.non_finite_output`), checkpointed per element.
12. **Normalization pass.** Multiply every element by the `ScaleFactor` computed in step §4.4, checkpointed per element, counting elements whose nonzero magnitude flushes to zero (→ `fourier.normalization_underflow` warning with the count).
13. **Result construction.** `ImmutableArray<Complex>.Builder` → `MoveToImmutable()`, then the complete `FourierTransformResult` including provenance, direction metadata, warnings list, and the success `NumericResult` wrapper.
14. **Final checkpoint** immediately before publication (the accepted publication-differential pattern).
15. **Return** the already-constructed `NumericResult<FourierTransformResult>`.

Steps 11–12 may be fused only if a benchmark demonstrates benefit; the fused form must preserve the per-element checkpoint sequence and the reported `ScaleFactor`.

## 4. Work estimates (v2)

Engineering estimates derived from the vendor source inventory (§9 references), in the same unit as the accepted T1–T5 formulas ("iterations", not primitive operations). They are **preflight estimates**, not measured operation counts, not peak-live memory, and not cumulative allocation ceilings.

Notation: `N` = transform length, `p = ⌈log₂N⌉`, `m = CeilingToPowerOfTwo(2N − 1)` for the non-power-of-two path.

**Radix-2 path (`N = 2^p`), derived from `Radix2Reorder` + `⌈log₂N⌉` levels of `N/2` butterflies:**

```
W_radix2(N) = N · (⌈log₂N⌉ + 3)
```

One butterfly is counted as one iteration; the `+ 3` accounts for the reorder pass, the private copy pass, and the normalization pass. This is deliberately the accepted T1 formula so a T6 transform and a T1 spectral estimate preflight identically for the same `N`.

**Bluestein path, derived from `BluesteinConvolutionParallel`:** three length-`m` radix-2 transforms (`Radix2Forward(b)`, `Radix2Forward(a)`, `Radix2InverseParallel(a)`), a chirp build over `N` elements, two padded fills over `m`, one pointwise multiply over `m`, and a final combine over `N`:

```
W_bluestein(N) = 3 · m · (⌈log₂m⌉ + 1) + 4 · N + 3 · m + 4
```

**Per-operation inventory (all linear passes counted):**

| Operation | Work |
|---|---|
| Complex forward / inverse | `W_path(N) + 3·N` (input finite scan, output finite scan, normalization pass) |
| Real-input forward | `W_path(N) + 4·N` (real→complex expansion replaces the complex copy scan) |
| Real reconstruction | `W_path(N) + 9·N` (pairwise symmetry scan over `N/2` pairs with four component comparisons, imaginary-residual scan, real extraction) |
| Frequency axis | `4·N + 8` (three output arrays plus the resolution computation) |
| Shift / inverse shift | `2·N` (one read and one write per element, no arithmetic) |
| Bin-coordinate utilities | `1` (constant work, no allocation) |

### 4.3 Supported length limits (checked arithmetic)

`Length` is `int`, so `N ≤ 2³¹ − 1`. The Bluestein path additionally requires `m` to be a valid `int` array length, and the vendor's own `k²` guard is `BluesteinSequenceLengthThreshold = 46341` (it switches the chirp expression, it does not bound `N`).

```
twoNMinusOne = 2·N − 1                       (computed in long, checked)
m            = CeilingToPowerOfTwo(twoNMinusOne)  (must be <= 2^30 to stay a safe int array length)
MaxSupportedTransformLength = 2²⁹ + 1 = 536_870_913
```

`N > MaxSupportedTransformLength` fails with `fourier.unsupported_length` before allocation. In practice the memory preflight rejects such lengths far earlier; the explicit limit exists so the arithmetic is total rather than accidentally wrapped.

### 4.4 Scale-factor computation (F05)

```
None, Backward(forward)                → 1.0
Forward(forward), Backward(inverse)    → 1.0 / (double)N
Orthonormal                            → 1.0 / Math.Sqrt((double)N)
```

`ScaleFactor` in the result is the binary64 value actually computed and applied, not a mathematical ideal. Exactness is claimed only where the contract establishes it (§`T6-NUMERICAL-SPEC.md` §2, corrected per F05).

## 5. Memory estimates (v2)

Operation-owned engineering estimates in bytes, re-derived from the step inventory in §3 and the vendor temporaries in `BluesteinConvolutionParallel`. Element sizes are derived at runtime with the established `Unsafe.SizeOf<T>()` pattern, with the measured x64 values recorded: `System.Numerics.Complex` = 16 bytes, `double` = 8, `int` = 4.

| Operation | Estimate | Inventory |
|---|---|---|
| Complex forward/inverse, radix-2 | `32·N + 1024` | private `Complex[N]` (16·N) + published `ImmutableArray<Complex>` (16·N) + result, provenance, descriptor and warning allowance (1024) |
| Complex forward/inverse, Bluestein | `48·N + 32·m + 1024` | the above plus vendor `sequence[N]` (16·N) plus `a[m]` and `b[m]` (32·m) |
| Real-input forward, radix-2 | `32·N + 1024` | `Complex[N]` built directly from the caller's real sequence + published array |
| Real-input forward, Bluestein | `48·N + 32·m + 1024` | as above plus vendor temporaries |
| Real reconstruction, radix-2 | `24·N + 1024` | `Complex[N]` copy (16·N) + published `ImmutableArray<double>` (8·N) |
| Real reconstruction, Bluestein | `40·N + 32·m + 1024` | as above plus vendor temporaries |
| Frequency axis | `20·N + 1024` | `double[N]` frequency + `double[N]` cycles/sample + `int[N]` signed index + allowance |
| Shift / inverse shift | `16·N + 512` | builder allocated at final size, `MoveToImmutable` transfers without copying |
| Bin-coordinate utilities | `512` | no per-element allocation |

The allowance grew from `512` to `1024` for the radix-2 rows because the result now also carries direction metadata, provenance, and a distinct descriptor (F12/F13). No vendor temporary is omitted from the Bluestein rows: `sequence`, `a`, and `b` are all inventoried.

**Explicit distinction (required by the accepted resource vocabulary):** these are preflight, operation-owned estimates. They are **not** measured peak-live memory, **not** cumulative allocation, and **not** process limits. The vendor's `CommonParallel` context allocates its own per-thread structures which are **not** inventoried here; that omission must be stated in the implementation record, not silently absorbed.

**Compatibility note carried forward (verified against source):** the accepted T1 estimates are `N · (⌈log₂N⌉ + 3)` iterations and `16·N + 64·binCount + 512` bytes (`SpectralEstimator.cs`). Neither models the Bluestein path: for non-power-of-two `N` the vendor performs three length-`m` transforms and allocates `N + 2m` complex temporaries. T1's spectral tests use only power-of-two lengths, so this gap is a **confirmed pre-existing T1 limitation that is never exercised in T1**. T6 documents it; T1 is not modified.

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

The complete success object — `ImmutableArray` transfer, `FourierTransformResult` with provenance and direction metadata, the warnings list, and the `NumericResult` wrapper — is constructed **before** the final publication checkpoint, then returned. A cancelled or deadline-exceeded operation publishes no partial result, no partially normalized array, and no partially built warnings list.

## 8. Thread safety

- Operations hold no mutable static state of their own.
- The provider instance is immutable per operation (or an immutable module-level constant holding a private instance); the managed provider class carries no mutable instance state (its methods delegate to static methods, and `InitializeVerify()`/`FreeResources()` are empty by source), so concurrent invocation on distinct arrays is safe subject to the vendor's shared `CommonParallel` context.
- Concurrent calls with immutable inputs must produce identical values and identical failure classification. A concurrency test runs the same transform on several threads and compares values within the predeclared tolerance (bitwise comparison is used only where the contract establishes bitwise identity, i.e. same process, same provider instance kind, same input).
- `FourierTransformControl.FreeResources()` is a vendor global that T6 does not call; resource release is left to the process owner and that is documented.

## 9. Backend provenance and provider isolation (F01, F11, F12)

**Canonical provenance statement (identical wording in every T6 document):** the Fourier backend is the `MathNet.Numerics` 5.0.0 **managed** Fourier transform provider, invoked through a **private, isolated provider instance**, never through the process-global `FourierTransformControl.Provider`. The realized path is `Radix2` (power-of-two `N`) or `Bluestein` (every other `N`), with internal transform length `N` or `m = CeilingToPowerOfTwo(2N − 1)`. The unscaled transform is always requested; TensorSpace applies the reported `ScaleFactor`.

**Provider isolation is proven, not assumed.** Evidence against the installed dependency (a scratch console project outside the workspace, `MathNet.Numerics` 5.0.0, `net10.0`):

* `new MathNet.Numerics.Providers.FourierTransform.ManagedFourierTransformProvider()` compiles: the class is public and constructible, so a **private instance** can be owned by the operation.
* `instance.Forward(Complex[], FourierTransformScaling.NoScaling)` and `instance.Backward(Complex[], FourierTransformScaling.NoScaling)` compile: `Forward`/`Backward` are public and `FourierTransformScaling` is a public enum with members `NoScaling`, `SymmetricScaling`, `ForwardScaling`, `BackwardScaling`.
* `ManagedFourierTransformProvider.Instance` is also public (a lazily created singleton), but T6 does not use it: a private instance keeps the operation independent of any other component's provider choice.
* Measured: for `N ∈ {1,2,3,4,5,7,8,16,17,128,1024,1023,1025}` a private instance's `Forward(…, NoScaling)` agreed **bitwise** with the global-provider path (difference `0` for every length), and `IsAvailable()` returned `true` without any initialization call.

**Rejected (F01):** `FourierTransformControl.UseManaged()` and any read or write of `FourierTransformControl.Provider`. Those mutate or observe process-global state, which is not owned by TensorSpace; a caller, a test host, or another library could change it at any time, and the environment variable `MathNetNumericsFFTProvider` can change which provider `UseDefault()` selects. Global mutation is therefore not used as a substitute for isolation.

**Residual global dependency (documented, not removable):** for `N >= 1024` and for every non-power-of-two `N`, the managed provider executes through `MathNet.Numerics.Threading.CommonParallel`, whose parallel context is process-global. Provider *selection* is isolated; low-level parallel scheduling is not, and that is stated.

**Upstream source references, pinned to the release tag `v5.0.0`** (the version the dependency ships). The Fourier sources are **C#** (`.cs`) files under `src/Numerics/`, not Dart:

* `https://github.com/mathnet/mathnet-numerics/blob/v5.0.0/src/Numerics/IntegralTransforms/Fourier.cs`
* `…/v5.0.0/src/Numerics/IntegralTransforms/FourierOptions.cs`
* `…/v5.0.0/src/Numerics/Providers/FourierTransform/FourierTransformControl.cs`
* `…/v5.0.0/src/Numerics/Providers/FourierTransform/IFourierTransformProvider.cs`
* `…/v5.0.0/src/Numerics/Providers/FourierTransform/ManagedFourierTransformProvider.cs`
* `…/v5.0.0/src/Numerics/Providers/FourierTransform/ManagedFourierTransformProvider.Radix2.cs`
* `…/v5.0.0/src/Numerics/Providers/FourierTransform/ManagedFourierTransformProvider.Bluestein.cs`
* `…/v5.0.0/src/Numerics/Providers/FourierTransform/ManagedFourierTransformProvider.Scaling.cs`

At tag `v5.0.0`, `src/` contains `Numerics` (there is no `src/main`), and the files above carry the standard Math.NET C# copyright headers and C# method signatures. The earlier statement that the repository stores these sources in Dart, transpiled to C#, was inaccurate and is removed (F11). Every backend claim in this design set is additionally corroborated by compiling against the installed 5.0.0 package, as recorded above.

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
