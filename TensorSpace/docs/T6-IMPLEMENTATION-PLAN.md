# T6 Fourier Implementation Plan

**Status:** historical implementation-plan record. T6.1, T6.2 (frequency utilities and shift), T6.3 (`ForwardReal`, `FourierRealReconstructor`) and T6.3-R1 (F99-F101) are implemented and independently accepted; **T6.4 is implemented as the final T6 round** and adds no production code at all - it contributes the scientific-integration and real-surface hardening test classes, the Release benchmark evidence generator `samples/TensorSpace.Fourier.Benchmarks`, the independent scientific reference `scripts/t6-4-scientific-reference.py`, and the closure documents `T6.4-VALIDATION.md` and `T6-CLOSURE.md`. Sections written before a stage was authorized keep their original wording and are labelled by that stage. Nothing in this plan authorizes a successor milestone.

**T6.3.0 design refinement (F28 resolution proposed, pending independent acceptance).** The
conjugate-symmetry acceptance comparison drafted for T6.3 is superseded; the replacement contract,
predeclared fixtures, expected results and the T6.3 execution/resource contracts are recorded in
`T6.3.0-NUMERICAL-REFINEMENT.md` and referenced from section 14 below. T6.3 remains unauthorized
and unimplemented.

**T6.0 baseline:** `499e2dff34637386bdea82663d0871fe08fe6392`. **T6.0-R1 baseline:** `689c9a1257f8d29a86c92a114a55e34e71fc938f`. **T6.0-R2 baseline:** `d4d84a195bc415e8ec0d87155f36f368efe69632`. **T6.1 implementation baseline:** `e193613999024015c088989c3e7e089c84dead68`. Findings F01–F15 are resolved in `T6.0-REVIEW-REFINEMENT.md` §2, findings F16–F25 in §9, and findings F26–F30 in §11.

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

	**Implemented T6.1 layout (F29 reconciliation).** The T6.1 stage ships these files, and two planned shapes were folded rather than reproduced verbatim:

	* `FourierForwardDescriptor.cs` and `FourierInverseDescriptor.cs` are **not** separate files; the two `AlgorithmDescriptor` constants live as `static readonly` members of `FourierTransform.cs`. The descriptors themselves are exactly as designed (distinct ids `fourier.forward` / `fourier.inverse`, version `1.0.0`, capability `AlgorithmCapability.Transform`, `"none"` sampling assumption, schema `"1"`), so F13 is satisfied; only the file split differs.
	* `FourierBackendAdapter.cs`, `FourierDirection.cs` and `FourierBackendPath.cs` are **added** (the adapter is specified in §9.1; the two enums back the result metadata).
	* T6.2/T6.3 files (`FourierFrequencyUtility.cs`, `FourierBinCoordinate.cs`, `FourierFrequencyAxis.cs`, `FourierShift.cs`, `FourierShiftResult.cs`, `FourierRealReconstructor.cs`, `FourierRealReconstructionResult.cs`) are **not created** in T6.1.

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

The ordering below is the **contract** (F19): it is the order every operation must execute, and every step is either a checkpoint boundary or contains per-element checkpoints.

1. **Constant-time argument and length validation.** Null checks (`ArgumentNullException.ThrowIfNull`), `ValidateEnum` on `normalization`, `Length >= 1` (empty → `fourier.empty_input`), and `Length <= MaxSupportedTransformLength` (§4.3, → `fourier.unsupported_length`). **No element of the input is read in this step.**
2. **Initial cancellation and deadline checkpoint.**
3. **Checked work and memory estimate calculation.** Compute in `long`, with explicit overflow checks (`AddChecked`/`MulChecked` helpers, no silent wrap):
   * `twoNMinusOne = 2·N − 1`
   * `m = CeilingToPowerOfTwo(twoNMinusOne)` for the non-power-of-two path
   * array byte sizes `16·N`, `16·m`, `8·N`, `4·N`
   * the work estimate `W` (§4) and the memory estimate `M` (§5)
   The checks are defensive: **no overflow-to-failure-code mapping is claimed (F41 correction).** For every eligible length `1 ≤ N ≤ 2²⁹` the largest derived work estimate is `106,837,311,485` and the largest memory estimate `60,129,543,120` bytes, both far below `9,223,372,036,854,775,807`, so no checked overflow is reachable inside the supported range; the guards exist to keep the arithmetic total. Lengths outside eligibility fail with `fourier.unsupported_length` in step 1 or from the plan status in step 3, before allocation.
4. **Work and memory preflight.** `W > context.Budget.MaxIterations` → `fourier.resource_budget_exceeded`; `M > context.Budget.MaxMemoryMegabytes · 1024 · 1024` → the same code. **Documented precedence (F19):** a resource-budget failure may take precedence over a non-finite-input failure, because an unaffordable operation is rejected before the input is scanned. **No unbounded linear input scan may precede this step.**
5. **Checkpointed finite-input validation.** Scan every element; any NaN or ±∞ → `fourier.non_finite_input`, with a per-element execution checkpoint.
6. **Private buffer allocation and copying.** Obtain the operation's **private, isolated** managed provider instance (§9) — a constant-time construction that reads no vendor global — then allocate `Complex[N]` and copy element-wise with a checkpoint per element. This is required because the vendor permutes and overwrites its argument (§4.6 of the architecture document). Acquisition cannot fail for the managed provider (the class is constructible and `IsAvailable()` is `true` by source), so `fourier.backend_unavailable` is retained only for a future provider-selection change and is not reachable in T6.1 as designed.
7. **Dispatch checkpoint** labelled `"fourier backend dispatch"`.
8. **Single backend call.** `provider.Forward(work, FourierTransformScaling.NoScaling)` for forward, `provider.Backward(work, FourierTransformScaling.NoScaling)` for inverse. **No checkpoint exists inside this call.**
9. **Post-backend checkpoint** labelled `"fourier backend completion"`.
10. **Output validation and normalization.** Finite check per element (→ `fourier.non_finite_output`), then multiply every element by the `ScaleFactor` computed in §4.4, both checkpointed per element, counting elements whose nonzero magnitude flushes to zero (→ `fourier.normalization_underflow` warning with the count).
11. **Complete immutable result construction.** `ImmutableArray<Complex>.Builder` → `MoveToImmutable()`, then the complete `FourierTransformResult` including provenance, direction metadata and the warnings list.
12. **Complete `NumericResult` success construction.** The full success wrapper is built before any further checkpoint.
13. **Final checkpoint** immediately before publication (the accepted publication-differential pattern).
14. **Return** the already-constructed `NumericResult<FourierTransformResult>`.

The output-validation and normalization passes of step 10 may be fused only if a benchmark demonstrates benefit; the fused form must preserve the per-element checkpoint sequence and the reported `ScaleFactor`.

## 4. Work estimates (v2)

Engineering estimates derived from the vendor source inventory (§9 references), in the same unit as the accepted T1–T5 formulas ("iterations", not primitive operations). They are **preflight estimates**, not measured operation counts, not peak-live memory, and not cumulative allocation ceilings.

Notation: `N` = transform length, `p = ⌈log₂N⌉`, `m = CeilingToPowerOfTwo(2N − 1)` for the non-power-of-two path.

**Radix-2 path (`N = 2^p`), derived from `Radix2Reorder` + `⌈log₂N⌉` levels of `N/2` butterflies:**

```
W_radix2(N) = N · (⌈log₂N⌉ + 3)
```

One butterfly is counted as one iteration; the `+ 3` accounts for the reorder pass, the private copy pass, and the normalization pass. The expression is **derived from this operation's own pass inventory**; it happens to coincide with the accepted T1 formula, and that coincidence is noted for cross-milestone comparability but is not the reason the formula is chosen (F19).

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

**Implemented T6.1 formulas (F29 reconciliation with actual passes).** The complex forward/inverse row is what T6.1 implements, expanded so the preflight code and the document use one expression:

```
W_radix2_total(N)    = N · (⌈log₂N⌉ + 6)                      = N·(⌈log₂N⌉ + 3) + 3·N
W_bluestein_total(N) = 3·m·(⌈log₂m⌉ + 1) + 7·N + 3·m + 4      = [3·m·(⌈log₂m⌉ + 1) + 4·N + 3·m + 4] + 3·N
```

with `⌈log₂v⌉` computed as the bit count of `v − 1` (so `⌈log₂1⌉ = 0`). The three extra `N` terms are the finite-input scan, the private copy scan and the fused output-validation-plus-normalization scan; the vendor reorder and butterfly levels are inside `W_path`. The implemented code is identical to these expressions, so no formula drift exists (F29).

### 4.3 Supported length limits (checked arithmetic) (F18)

`Length` is `int`, so `N ≤ 2³¹ − 1` by type. The path-specific limits are derived separately, and one conservative common limit is then adopted.

**Radix-2 path arithmetic.** `Radix2Forward`/`Radix2Inverse` loop `for (levelSize = 1; levelSize < data.Length; levelSize *= 2)` and `Radix2Step` computes `step = levelSize << 1`, touching `samples[i]` and `samples[i + levelSize]`. With `N ≤ 2³⁰`, `levelSize ≤ 2²⁹` and `step ≤ 2³⁰`, so no `int` overflow occurs on this path; its binding constraint is the array-length limit, not an arithmetic one.

**Bluestein path arithmetic.** `BluesteinConvolutionParallel` computes `m = ((n << 1) - 1).CeilingToPowerOfTwo()`. `MathNet.Numerics.Euclid.CeilingToPowerOfTwo` (pinned `v5.0.0`, `src/Numerics/Euclid.cs`) rejects any argument above `0x40000000 = 2³⁰` with `ArgumentOutOfRangeException` and returns at most `2³⁰`. Measured against the installed 5.0.0 package:

```
CeilingToPowerOfTwo(1_073_741_821) = 1_073_741_824
CeilingToPowerOfTwo(1_073_741_823) = 1_073_741_824
CeilingToPowerOfTwo(1_073_741_825) throws ArgumentOutOfRangeException
```

So the Bluestein path requires `2N − 1 ≤ 2³⁰`, which for integer `N` gives `N ≤ 2²⁹`:

```
MaxSupportedTransformLength = 2²⁹ = 536_870_912
```

The earlier draft's `2²⁹ + 1` was **off by one**: `N = 2²⁹ + 1 = 536_870_913` gives `2N − 1 = 1_073_741_825 > 2³⁰`, which the vendor rejects with `ArgumentOutOfRangeException`, and the internal length would be `2³¹`, not a positive `Int32`.

**Runtime array-length restriction.** .NET caps array length below `2³¹ − 1`; both `N ≤ 2²⁹` and `m ≤ 2³⁰` sit inside that cap, so the binding constraint is the vendor's `CeilingToPowerOfTwo` guard rather than the runtime cap.

**Checked arithmetic.** `twoNMinusOne = 2·N − 1` and the byte/work estimates are computed in `long` with explicit checks **before** any `int` narrowing, so an `N` above the limit is rejected with `fourier.unsupported_length` rather than wrapped. `N = 2²⁹` is accepted and `N = 2²⁹ + 1` is rejected, asserted by pure arithmetic tests with no array allocation (`T6-TEST-PLAN.md` §3.9). The rejection is a **length-eligibility** failure, not an overflow failure (F41).

**Single planning helper (F36, T6.1-R1; reused for result invariants in F39).** The checked length eligibility, backend-path selection, internal transform length, work estimate and memory estimate are computed once in an internal, allocation-free helper — `FourierTransformPlan.Create(int length)` in `Fourier/FourierTransformPlan.cs` — returning an `internal struct` with `Status`, `BackendPath`, `RequiredInternalLength`, `InternalTransformLength`, `WorkUnits` and `MemoryBytes`. `FourierTransform.Transform` consumes that plan at step 3, and `FourierTransformResult`'s internal constructor calls the same helper (F39) to validate the supported length, the expected backend path and the expected internal transform length, so production construction and production validation share one implementation of the arithmetic. There is **no public planning API**; the helper is reachable only from inside the `TensorSpace.SignalProcessing` package (the test assembly is a friend of it). The supported transform-length limit is unchanged.

**Memory is the practical gate, not the arithmetic one (F29 correction).** `N = 2²⁹` is a power of two, so it takes the **radix-2** path and its owned inventory is `32·N + 1024` ≈ 16 GiB, which the default 1024 MiB memory budget rejects. The largest **Bluestein**-eligible length is `N = 2²⁹ − 1`, where `m = 2³⁰` and the inventory `48·N + 32·m + 1024` ≈ 56 GiB. The earlier draft paired `N = 2²⁹` with a Bluestein inventory of about 80 GiB; that pairing is wrong because Bluestein applies only to non-power-of-two lengths, and it is corrected here. In both cases the memory preflight rejects long before the arithmetic limit matters; the explicit limit exists so the arithmetic is total rather than accidentally wrapped.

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

## 6. Cancellation and deadline contract (F19)

The operation reuses the accepted `CheckExecution(context, stopwatch, label)` shape: cancellation via `context.CancellationToken.IsCancelled` → `fourier.cancellation_requested`; elapsed time beyond `context.Budget.MaxWallClockTime` → `fourier.time_budget_exceeded`, with `elapsed >= deadline` semantics matching the accepted T1–T5 contracts.

Checkpoint sequence, identical to the step order of §3 (F19):

```
1  argument/length validation             (constant time, no checkpoint required)
2  checkpoint                             (initial cancellation + deadline)
3  checked estimate calculation
4  work + memory preflight                (may fail before the input is read)
5  checkpointed finite-input validation   (per-element)
6  allocation + per-element copy          (per-element checkpoint)
7  dispatch checkpoint
8  [ UNINTERRUPTIBLE BACKEND CALL ]       (no checkpoint exists here)
9  backend completion checkpoint
10 output validation + normalization      (per-element checkpoints)
11 immutable result construction
12 complete NumericResult success construction
13 final publication checkpoint
14 return
```

**Checkpoint inventory (F29, implemented).** The observer-call sequence for a complex transform of length `N` is exactly `3·N + 4` invocations, in this order: `"initial validation"` (1), `"input validation"` (one per element), `"input copy"` (one per element), `"fourier backend dispatch"` (1), `"fourier backend completion"` (1), `"output normalization"` (one per element, fused with the finite-output scan), `"result publication"` (1). A test asserts the count and the distinct label set, so a missing checkpoint in any linear pass is detectable.

**Documented precedence (F19):** resource-budget failure at step 4 may take precedence over non-finite-input failure at step 5 when the operation is unaffordable. This is a contract statement, not an implementation convenience: **no unbounded linear input scan may precede work preflight.** Every linear pass (validation, copy/expansion, output validation, normalization, result collection) has a checkpoint.

**Stated limitation, not a workaround:** the vendor Fourier path contains no cancellation, deadline, or progress hook. For `N ≥ 1024` and for every non-power-of-two `N` it also runs on the vendor's global parallel context. Therefore cancellation latency is bounded only by the whole transform. **No bounded cancellation latency inside a transform may be claimed, measured, or implied.** The preflight work estimate is the only mechanism available to a caller who wants to avoid a long transform, and it is an estimate.

## 7. Atomic publication

The complete success object — `ImmutableArray` transfer, `FourierTransformResult` with provenance and direction metadata, the warnings list, and the `NumericResult` wrapper — is constructed **before** the final publication checkpoint, then returned. A cancelled or deadline-exceeded operation publishes no partial result, no partially normalized array, and no partially built warnings list.

## 8. Thread safety

- Operations hold no mutable static state of their own.
- The **provider instance is service-owned**: the `FourierTransform` service constructs one private `ManagedFourierTransformProvider` (through the internal `FourierBackendAdapter`) at construction time and reuses it for every call. The **working buffer is operation-owned**: a fresh private copy of the caller's input is allocated per call, so no array is shared between concurrent operations. The managed provider class itself carries no mutable instance state (its transform methods delegate to `static` methods and `InitializeVerify()`/`FreeResources()` are empty by source), so reusing one instance across threads is safe subject to the vendor's shared `CommonParallel` context.
- Concurrent calls with immutable inputs must produce identical values and identical failure classification. A concurrency test runs the same transform on several threads and compares values within the predeclared tolerance (bitwise comparison is used only where the contract establishes bitwise identity, i.e. same process, same provider instance kind, same input).
- `FourierTransformControl.FreeResources()` is a vendor global that T6 does not call; resource release is left to the process owner and that is documented.

## 9. Backend provenance and provider isolation (F01, F11, F12)

**Canonical provenance statement (identical wording in every T6 document):** the Fourier backend is the `MathNet.Numerics` 5.0.0 **managed** Fourier transform provider, invoked through a **private, isolated provider instance**, never through the process-global `FourierTransformControl.Provider`. The realized path is `Radix2` (power-of-two `N`) or `Bluestein` (every other `N`), with internal transform length `N` or `m = CeilingToPowerOfTwo(2N − 1)`. The unscaled transform is always requested; TensorSpace applies the reported `ScaleFactor`.

**Provider isolation is proven, not assumed.** Evidence against the installed dependency (a scratch console project outside the workspace, `MathNet.Numerics` 5.0.0, `net10.0`):

* `new MathNet.Numerics.Providers.FourierTransform.ManagedFourierTransformProvider()` compiles: the class is public and constructible, so a **private instance** can be owned by the operation.
* `instance.Forward(Complex[], FourierTransformScaling.NoScaling)` and `instance.Backward(Complex[], FourierTransformScaling.NoScaling)` compile: `Forward`/`Backward` are public and `FourierTransformScaling` is a public enum with members `NoScaling`, `SymmetricScaling`, `ForwardScaling`, `BackwardScaling`.
* `ManagedFourierTransformProvider.Instance` is also public (a lazily created singleton accessor). T6 does **not** read it: the operation constructs its own object with `new ManagedFourierTransformProvider()`. A probe against the installed 5.0.0 package confirmed the two are **distinct objects** — two private constructions are not `==` to each other, and neither is `==` to `Instance` — while all report `ToString() == "Managed"`. Isolation is therefore **structural, not identity-based**: the class carries no mutable instance state (its transform methods delegate to `static` methods and `InitializeVerify()`/`FreeResources()` are empty by source), so a private instance and the singleton compute the same values and neither reads the provider global. **No claim is made that a private instance is a different implementation from the singleton** (F24). Direct use of `Instance` would also bypass global provider selection and would be acceptable on that ground; T6 prefers a private instance so the object is operation-owned.
* Measured: for `N ∈ {1,2,3,4,5,7,8,16,17,128,1024,1023,1025}` a private instance's `Forward(…, NoScaling)` agreed **bitwise** with the global-provider path (difference `0` for every length), and `IsAvailable()` returned `true` without any initialization call.

**Rejected (F01):** `FourierTransformControl.UseManaged()` and any read or write of `FourierTransformControl.Provider`. Those mutate or observe process-global state, which is not owned by TensorSpace; a caller, a test host, or another library could change it at any time, and the environment variable `MathNetNumericsFFTProvider` can change which provider `UseDefault()` selects. Global mutation is therefore not used as a substitute for isolation.

**Residual global dependency (documented, not removable):** for `N >= 1024` and for every non-power-of-two `N`, the managed provider executes through `MathNet.Numerics.Threading.CommonParallel`, whose parallel context is process-global. Provider *selection* is isolated; low-level parallel scheduling is not, and **complete isolation from shared vendor parallel infrastructure is not claimed** (F24).

### 9.1 Backend execution observer (F21)

Failure codes and backend metadata do **not** prove whether the backend was invoked: a result could carry `BackendPath` without a call having happened. T6 therefore specifies an internal, deterministic observation mechanism.

* **Shape.** A package-private (or `internal`) adapter type in the Fourier namespace — for example `FourierBackendAdapter` — that wraps the single vendor call. Production code depends on it through a **non-public** type; there is **no public test-only API** and **no mutable global production counter**.
* **Test seam.** The adapter is supplied to the operation through an internal construction path that only the test project can reach (a `friend`-style internal factory or an internal overload used by `FourierExecutionTests`), so production call sites cannot select it.
* **Required capabilities.** The observer must support, deterministically:
  1. an actual backend **invocation count** (the adapter records calls it personally made);
  2. **dispatch observation** — which path the adapter was asked to run, asserted against `BackendPath`/`InternalTransformLength`;
  3. **simulated cancellation during backend execution** — the adapter throws/returns a cancellation signal at a controlled point inside the call, so the operation's *next-checkpoint* behavior is testable without relying on an uninterruptible vendor call;
  4. **simulated deadline expiry during backend execution** — the same seam with a stopwatch-expiring fixture;
  5. **no invocation after failed preflight** — count asserted `0`;
  6. **no invocation after invalid-input rejection** — count asserted `0`;
  7. **final-publication cancellation and deadline tests** — the adapter count is asserted `1` while publication is asserted suppressed.
* **Preservation.** Real-backend integration tests remain in addition to the controlled execution tests: the ordinary production path is still compared against the independent reference, so the observer never becomes the only evidence of backend behavior.
* **Prohibited as evidence.** "Absence of a warning is not evidence that the backend was never called" (F08/F21): the count, not the warning list, is the observation.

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
6. Resource estimates recorded as v2 formulas with their inventory and their "estimate, not measurement" caveat.
7. Cancellation limitation stated, not obscured, and the §3 step order (F19) implemented exactly, including the resource-before-input precedence.
8. Backend invocation counts observed through the internal adapter (F21) for the preflight-failure, invalid-input, success, and publication-cancellation cases.
9. Length-limit arithmetic asserted at `N = 2²⁹` (accepted) and `N = 2²⁹ + 1` (rejected) with no array allocation (F18).
10. Exact-SHA hosted workflow validation on both platforms for each stage commit, with job logs inspected.

## 13. T6.2 implementation record (actual, at `046f748fc2e22958239768aa24bfa62560e408fd`)

Files created under `TensorSpace/src/TensorSpace.SignalProcessing/Fourier/`, following the existing source-folder organization:

| File | Role | Public surface |
|---|---|---|
| `FourierBinCoordinate.cs` | `public readonly record struct FourierBinCoordinate(int Index, int SignedIndex, double CyclesPerSample, bool IsDc, bool IsNyquist, int ConjugatePartnerIndex)` — no `Length` member | record |
| `FourierFrequencyUtility.cs` | `public sealed class FourierFrequencyUtility` — total scalar accessors `Resolve`, `SignedIndex`, `ConjugatePartnerIndex`, `IsDcIndex`, `IsNyquistIndex`, `OriginalIndexAtShiftedPosition`, `ShiftedPositionOfOriginalIndex`; context-aware `ResolveFrequencyAxis`; descriptor accessors | public |
| `FourierFrequencyAxis.cs` | `sealed class` with get-only properties and an **internal** constructor enforcing the coordinate invariants in constant time (including the finite-positive resolution rule, F46) | result type |
| `FourierShift.cs` | `public sealed class FourierShift` — `Shift`/`InverseShift(ReadOnlySpan<Complex>, NumericContext)` (F44), sharing one private `Permute` driven by `FourierShiftDirection` (F42) | operation |
| `FourierShiftResult.cs` | `sealed class` with an internal constructor validating direction, length, the **applied** offset for that direction and the coefficient count (F42) | result type |
| `FourierUtilityDescriptors.cs` | `internal sealed class` holding the four `internal static readonly AlgorithmDescriptor` values | internal metadata |
| `FourierShiftDirection.cs` | `public enum FourierShiftDirection { Shift, InverseShift }` (F42) | direction metadata |
| `FourierShiftCoordinates.cs` | `internal sealed class` with the two overflow-safe index mappings, shared by `FourierFrequencyUtility` and `FourierShift` (F47) | internal helper |
| `FourierFrequencyPlan.cs` | `internal struct` with allocation-free, checked work/memory planning for both context-aware operations (F45) | internal planning |

Implementation decisions that refine the plan:

1. **Length guard.** Every T6.2 entry point rejects `length > FourierTransform.MaxSupportedTransformLength` with `fourier.unsupported_length` (the plan's §10 table implied but did not state this for the utilities); `length < 1` remains `fourier.invalid_length`, preserving the accepted precedence order.
2. **Axis endpoint invariants corrected against the plan's prose.** The constructor requires `SignedIndex[0] == 0` and `SignedIndex[length - 1] == (length == 1 ? 0 : -1)`, plus the most-negative-coordinate check at `length / 2` (even) or `(length + 1) / 2` (odd). The earlier draft of the plan implied a most-negative value at index `0`, which is wrong for the signed ordering.
3. **Descriptor accessors are needed for testability.** `BinCoordinateAlgorithmDescriptor` and `FrequencyAxisAlgorithmDescriptor` are public accessors on the utility (the shift descriptors are reachable through `FourierShiftResult`); without them the axis/bin-coordinate metadata would be unobservable, which the plan did not anticipate.
4. **No `SourceIndex` array is allocated** for the shift (F22), and no intermediate full-length array is used: the permutation writes directly into the output builder.
5. **Checkpoint count is `N + 2`** for both context-aware operations (`"initial validation"`, `N ×` per-element phase, `"result publication"`), matching the T6.1 checkpoint-inventory style; the axis loop observes cancellation/deadline once per coordinate, the shift loop once per permuted coefficient.
6. **Reuse table §10 is satisfied literally:** `SpectralFrequencyResolution.Calculate` is called (not reimplemented) inside `ResolveFrequencyAxis`, and the axis constructor re-derives it and requires the published resolution to be finite, positive and numerically equal before publication (I-12, F46).
7. **No MathNet call appears anywhere in T6.2**, so the §3 step order applies to validation/preflight/publication only and the "uninterruptible backend call" caveat is explicitly not inherited.

### 13.2 T6.2-R1 implementation record (reviewer-approved refinements)

Recorded against the T6.2 baseline `1c7bad0d749e96940654da8f53c6c910ed3275d5` (hosted workflow #78, run ID `49063003195`, Windows job `150918770394`, Ubuntu job `150918770050`, 773/773 both platforms). Accepted mathematical conventions are unchanged; F42 and F44 are reviewer-approved refinements to the original design rather than developer implementation defects.

1. **F42** `FourierShiftDirection` added; `ShiftAmount` reports the applied source-index offset per direction (`(length / 2) + (length % 2)` for `Shift`, `length / 2` for `InverseShift`); the internal constructor validates direction, length, applied offset and coefficient count. Permutation algorithms unchanged.
2. **F43** `TryRepresentableProduct` removed; the coordinate is `(double)signed * frequencyResolution` with non-finite products rejected by `fourier.non_finite_output` naming the first offending bin. The coordinate-underflow limitation is removed (`abs(s * df) >= df > 0`).
3. **F44** shift inputs are `ReadOnlySpan<Complex>` with a required `NumericContext`; the null-context rule and empty-view rule are the only argument rejections (a span has no null state).
4. **F45** estimates re-derived from the actual inventory in `FourierFrequencyPlan.cs` (axis `7N + 19 + 2U` in final form after F49 / `20N + 1024`; permutation `6N + 13` / `16N + 512`) with checked arithmetic; the blank-unit scan moved after the resource preflight.
5. **F46** the axis constructor requires a finite positive resolution before the T1-consistency comparison, rejecting the `+Infinity` counterexample.
6. **F47** the duplicated index mappings extracted into the internal `FourierShiftCoordinates` helper.
7. **F48** tests and documentation strengthened (101 facts / 2,378 lines; SignalProcessing 725/725; local total 783/783); the incorrect scalar integer-overflow justification for the `2^29` limit was removed and the limit retained as an approved Fourier API consistency policy.

### 13.3 T6.2 final-closure implementation record (F49, F50)

Recorded against the independently accepted T6.2-R1 implementation `5b697f3cbd3a31c08bd457b1874c57c732491004` and documentation `28fb06f0fab5634531ebad25c43eef515bd1601b` (hosted workflow #79, run ID `49078453833`, Windows job `150967789600`, Ubuntu job `150967789826`, 783/783 both platforms). No T6.2-R2 milestone was required.

1. **F49** `FourierFrequencyPlan.CreateFrequencyAxis` now returns work `checked(checked(7L * length) + checked(19L + checked(2L * samplingUnitCharacters)))`, i.e. `7N + 19 + 2U`, because the sampling-unit string is scanned once in `ResolveFrequencyAxis` and once again in the internal `FourierFrequencyAxis` constructor. The fixed-overhead inventory lists two sampling-unit scan entries (the null/empty guard being part of the first scan entry) instead of a separate constant. The contract states that the admitted scans are not individually checkpointed per character. The memory inventory (`20N + 1024`) no longer counts a derived unit string, because `FrequencyUnit` is generated on property access and is not an operation-owned allocation; the fixed overhead remains conservative. No coordinate mathematics, checkpoint count or allocation strategy changed.
2. **F50** four new facts call the internal `FourierFrequencyPlan` helpers directly (`FrequencyAxisPlanMatchesIndependentlyCalculatedLiteralFigures`, `FrequencyAxisPlanAtTheSupportedLengthBoundaryStaysRepresentable`, `FrequencyAxisPlanScalesWithLargeSamplingUnitCharacterCounts`, `CoefficientPermutationPlanMatchesIndependentlyCalculatedLiteralFigures`) at `N = 1`, `2, 7, 8, 16, 1024`, `N = 2^29` and unit character counts `1, 6, 1000, 4096, 1000000`, asserting independently calculated literal work and memory figures without allocating large coefficient or coordinate arrays. The existing `FourierFrequencyAxisExposesNoNormalizationInputOrOutput` fact was strengthened to assert identical coordinates, resolution and an empty warning set across all four `FourierNormalization` modes rather than duplicating the check.
3. The documented permutation limit figure `16·N + 512` at `N = 2^29` is `8,589,935,104` bytes; the `8,589,938,688` figure that had been recorded for the T6.2-R1 boundary was an arithmetic error and is corrected in every current claim (the historical T6.2 record of the pre-R1 formulas is preserved unchanged).
4. **F48** final counts: 105 T6.2 facts / 2,453 test lines; SignalProcessing 729/729; local total 787/787.



## 14. T6.3.0 numerical refinement record (F28 resolution proposed - not implemented)

**Baseline:** `d8e3257a8a99138058b7a21653c8655884f2f078`. Design and reference validation only:
no `ForwardReal`, no `FourierRealReconstructor`, no new public type, member, error code,
dependency, package version or serialization change. All 921 accepted regression tests are
preserved unchanged.

**Superseded in place:** the exponent-only `AcceptPair` form in `T6-FOURIER-CONTRACTS.md` section
4 and the exponent-scaled symmetry decision in `T6-NUMERICAL-SPEC.md` section 4 (F06). Both remain
visible, marked superseded, with the replacement contract beside them.

**Replacement contract** (`T6.3.0-NUMERICAL-REFINEMENT.md` sections 2-4): exact component
differences, overflow-safe complex 2-norm `rho`, four-component scale `sigma`, checked-add
tolerance `tau = absTol + relTol*sigma`, inclusive binary64 decision `rho <= tau`; non-finite
residual and non-finite `tau` are failures with the operands reported. Self-paired DC and Nyquist
bins use `rho = |im|` and `sigma = max(|re|,|im|)`.

**Preserved resource contracts (formulas unchanged):** real reconstruction work stays
`W_path(N) + 9*N` (section 4, real reconstruction row); real reconstruction memory stays
`24*N + 1024` radix-2 and `40*N + 32*m + 1024` Bluestein (section 5). The comparison allocates
nothing, so no new allocation appears in the inventory. The implemented T6.1 checkpoint inventory
`3*N + 4` (section 6) is unchanged; the T6.3 reconstruction checkpoint inventory is
predeclared in `T6.3.0-NUMERICAL-REFINEMENT.md` section 6 as `3*N + floor(N/2) + 5` observer
invocations with the labels listed there (recalculated at T6.3.0-R1 from the proposed passes).

**Execution contracts carried forward unchanged:** F19 cancellation precedence, resource-budget
failure before input read, deadline equality at `elapsed == deadline`, atomic result publication
with final publication checks, and the uninterruptible backend call.

**T6.3.0-R1 corrections (F94-F98, this round).** The proposal above was corrected after
independent review; the corrections are recorded in `T6.3.0-NUMERICAL-REFINEMENT.md` section 11
and are re-verified by a regenerated reference run. The checkpoint inventory is
**`3*N + floor(N/2) + 5`** observer invocations over eight labels (the earlier `5*N + floor(N/2) + 5`
figure double-counted a separate `output acceptance` pass alongside `output normalization`; the
accepted T6.1 fusion of the finite-output scan with normalization is preserved). The residual
components are ordinary rounded binary64 operations, the Sterbenz claim is removed, the scaled-norm
overflow guarantee is restated with its counterexample, the universal `2u` divergence-band claim is
removed in favour of named divergence classes, `E_imag` gains an overflow-safe evaluation order with
a finiteness proof and zero/subnormal/nonrepresentable rules, and the reference generator gains
two-component norm-overflow fixtures, ordinary 3-4-5 fixtures, output-acceptance boundary fixtures,
budget-boundary fixtures, exact `math.frexp` exponent extraction and a nonzero exit status on
unexpected results. The accepted work and memory rows are unchanged.

**Independent evidence:** `scripts/t6-3-0-conjugate-symmetry-reference.py` (25 fixtures, three
oracles: exponent-only, replacement contract, exact rational) and
`scripts/t6-3-0-conjugate-symmetry-reference-output.txt` (raw output). Four fixtures (B2, B3, B4,
P3) show the superseded rule deciding wrongly; one (X5) shows the replacement contract diverging
from the exact rational decision only because the tolerance itself is not representable, which is
a stated limitation rather than a defect.

**Status:** F28 remains open until this contract is independently accepted. T6.3 is unauthorized,
T6.4 is not begun.