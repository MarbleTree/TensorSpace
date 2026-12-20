# ADR-T6-001: General-purpose Fourier API as an independent capability

- **Status:** T6.0-R2 design refinement **accepted with tracked obligations**; **T6.1 (complex forward/inverse subset) is implemented and closed**; **T6.2 (frequency utilities and shift) is implemented and closed including the reviewer-approved T6.2-R1 refinements**; **T6.3 (`ForwardReal` and `FourierRealReconstructor`) and T6.3-R1 (F99-F101 closure refinement) are independently accepted** — see `T6.3-VALIDATION.md`; **T6.4 (scientific integration, hardening and final closure) is implemented from the independently accepted closure head `8d778e5fad12ffa947f43eb584845edc355feedb` (workflow #128, run ID 50430874251, 974/974 on both platforms)** — see `T6.4-VALIDATION.md` and `T6-CLOSURE.md`, and the T6.4 chain (T6.4, T6.4-R1 and T6.4-R2) is independently accepted, so **T6 is accepted and closed** at the closure head `650b83d5871809ae22aa2937927d84808ad3bc41`. The implementation head `31a7344845773629a0c39b14c3b2b9c2d1357096` passed the hosted Release gate on Windows and Ubuntu (workflow #124, run ID 49946752369, Windows job 153948267488, Ubuntu job 153948267096): **971/971** tests, zero failures, zero skips, `0 Warning(s) / 0 Error(s)`, three `1.0.0` packages, and both consumers passing. T0–T5 remain accepted and closed and are not reopened. F28, F99 and F100 are closed; the residual F98/F101 documentation items are closed in T6.4, and F102-F108 are closed in T6.4-R1 and T6.4-R2. **T6 is accepted and closed** at the closure head `650b83d5871809ae22aa2937927d84808ad3bc41` (`TensorSpace CI` workflow #134, run ID 50584090381, Windows job 156083393641, Ubuntu job 156083393842, 990/990 on both platforms, three `1.0.0` packages and both consumers passing); the F106 Bluestein accuracy limitation is accepted with further improvement deferred and no T6.4-R3 is required.
- **Date:** 2026-11-28 (T6.0); refined 2026-12-02 (T6.0-R1), 2026-12-05 (T6.0-R2); T6.1 implementation 2026-12-09
- **Decision owner:** TensorSpace numerical review
- **Baseline:** `d4d84a195bc415e8ec0d87155f36f368efe69632` (refining the T6.0-R1 baseline `689c9a1257f8d29a86c92a114a55e34e71fc938f`, itself refining `499e2dff34637386bdea82663d0871fe08fe6392`). **T6.1 implementation baseline:** `e193613999024015c088989c3e7e089c84dead68`.

## Context

T1 exposes a domain-shaped spectral estimator: `SampledSeries` plus a `WindowDefinition` in, a one-sided `N/2 + 1` bin array out, unnormalized forward DFT only, with amplitude and power spectral density derived under window-energy normalization. That contract is accepted and closed. It is not a general Fourier engine: it cannot produce a full complex transform, cannot invert, cannot select a normalization, and forces a sampling axis and a window even for callers who only want arithmetic on a sequence.

A general-purpose Fourier capability is needed by downstream consumers (Aetherion FD5 is a motivating use case, not a dependency). Before designing it, the actual backend was inspected rather than assumed. Verified facts from the `MathNet.Numerics` 5.0.0 sources shipped as the existing dependency, pinned at upstream tag `v5.0.0` (C# sources under `src/Numerics/IntegralTransforms/`; the earlier claim that these were Dart/transpiled sources was inaccurate and is removed — F11):

1. `FourierTransformControl` holds a **process-global, lazily initialized** provider; `UseDefault()` reads the `MathNetNumericsFFTProvider` environment variable and otherwise calls `UseBest()`, which probes for a native MKL Fourier provider before falling back to `UseManaged()`. `UseManaged()`, `UseNativeMKL()` and `TryUse()` are public mutators of that global. Provider identity is therefore not pinned by anything in the current code.
2. **`ManagedFourierTransformProvider` is a public type and is publicly constructible** (`public sealed partial class … : IFourierTransformProvider`, with a public static `Instance` accessor initialized by `new ManagedFourierTransformProvider()`), and its `Forward(Complex[] samples, FourierTransformScaling scaling)` / `Backward(…)` methods are public. `FourierTransformScaling` is a public nameable enum `{ NoScaling, SymmetricScaling, ForwardScaling, BackwardScaling }`. `IsAvailable()` is `true`, `InitializeVerify()` and `FreeResources()` are empty. A compile probe against the installed 5.0.0 package reported **0 errors / 0 warnings** for `new ManagedFourierTransformProvider()`, `Forward(a, FourierTransformScaling.NoScaling)`, `Backward(a, FourierTransformScaling.BackwardScaling)` and a read of `FourierTransformControl.Provider`. A run probe (F24) confirmed two private constructions are **distinct objects** and neither equals `Instance`, while all report `ToString() == "Managed"`; the class carries no mutable instance state, so isolation is **structural**, not identity-based. **Isolated provider invocation is therefore available (F01 resolved); no blocker.**
3. `FourierOptions` is a `[Flags]` enum (`InverseExponent = 0x01`, `AsymmetricScaling = 0x02`, `NoScaling = 0x04`, `Default = 0`, `Matlab = AsymmetricScaling`, `NumericalRecipes = InverseExponent | NoScaling`). There is **no** `DivideByN` or `DivideBySqrtN` member, and **no option combination yields a negative-exponent forward transform scaled by `1/N`**.
4. `Fourier.Forward(a)` with no options argument applies `SymmetricScaling` (`1/√N`), not identity. T6 does not use these static entry points at all (F01).
5. The managed radix-2 butterfly uses twiddle exponent `-1` for `Forward` and `+1` for `Inverse`, matching the accepted T1 negative-exponent convention.
6. Length dispatch: power-of-two → radix-2 (serial below 1024, `CommonParallel.For` chunk 64 at or above 1024); non-power-of-two → **Bluestein** convolution with internal length `m = CeilingToPowerOfTwo(2N − 1)`, three length-`m` transforms, temporaries of size `N + 2m`, and an internal rescale by `1/m`. `BluesteinSequenceLengthThreshold = 46341` guards `k²` overflow.
7. The vendor path has **no cancellation, deadline, or progress hook anywhere**, and uses a process-global parallel context (`MathNet.Numerics.Threading.CommonParallel`) for the internally parallel cases — the only residual process-global dependency once the Fourier provider global is no longer read.
8. The vendor mutates its input array in place. `ForwardReal` requires an `n+2` even (or `n+1` odd) padded layout and throws `NotSupportedException` for `InverseExponent`.

## Decision

Add an independent Fourier capability inside the existing `TensorSpace.SignalProcessing` assembly, in a new sibling namespace `TensorSpace.SignalProcessing.FourierTransforms` (F30: the drafted name `TensorSpace.SignalProcessing.Fourier` shadows MathNet's `Fourier` class inside `…Spectral` and cannot be used without editing T1), with:

- **Full-length complex forward and inverse transforms** — output length always equals input length; no half-spectrum, no padding, no truncation. Inputs are `ReadOnlySpan<Complex>` / `ReadOnlySpan<double>` so an `ImmutableArray<Complex>` is consumed directly with no caller-side allocation; results are `ImmutableArray<Complex>`.
- **A new `FourierNormalization` enum** `{ Backward, Forward, Orthonormal, None }`, validated with the accepted `Enum.IsDefined` pattern, **required at the call site** (no default). `DftScalingConvention` in `…Spectral` is **not** widened.
- **Explicit scaling applied by TensorSpace, through a privately constructed provider instance.** The backend is always invoked as `provider.Forward/Backward(work, FourierTransformScaling.NoScaling)` on a **privately constructed `ManagedFourierTransformProvider`** (`new ManagedFourierTransformProvider()`, not the `Instance` accessor); the normalization factor is applied in a separate, checkpointed pass and reported as `ScaleFactor` — the binary64 factor actually computed and applied (F05). `NumericContext` is required.
- **No process-global Fourier provider mutation in any form (F01).** No call to `FourierTransformControl.UseManaged()`/`UseBest()`/`UseDefault()`/`UseNativeMKL()`, no read of `FourierTransformControl.Provider`, no call to `Fourier.Forward`/`Fourier.Backward`. Failure to obtain the private instance fails with `fourier.backend_unavailable`; there is no silent fallback. (F37: the code is **reserved** — the managed provider exposes no availability state to query, so no T6.1 path emits it.)
- **Real-input convenience** (`ForwardReal`) producing full complex output, implemented by expanding to complex storage in TensorSpace rather than by using the vendor's real-input overloads.
- **Real reconstruction as a separate operation** with the explicit conjugate-symmetry contract of F06 (pairwise comparisons with a four-component scale, overflow-safe comparison, inclusive boundary, reported input symmetry residual and output imaginary residual, no repair, no silent discard).
- **Pure frequency-bin utilities** — signed bin coordinate, DC and Nyquist identification, conjugate partner index — with no units and no allocation, using the **negative-Nyquist** convention `s(k) = k` for `k ≤ ⌊(N − 1)/2⌋`, else `k − N` (F04), so `CyclesPerSample ∈ [−0.5, 0.5)`.
- **A frequency-axis utility that requires explicit sampling interval and unit**, reusing the accepted `SpectralFrequencyResolution.Calculate` (the single approved cross-namespace reuse, F14), with `FrequencyResolution = 1 / (N · ΔT)`, `Frequency[k] = s(k) · FrequencyResolution`, and **no `FourierNormalization` parameter or field** (F03).
- **`Shift` and `InverseShift`** as production utilities with `AlgorithmCapability.Utility`, defined as `output[j] = input[(j + h) mod N]` with `h = ⌈N/2⌉` and `InverseShift` its exact inverse permutation (F04); shift changes positions, not the signed coordinate of a coefficient. Position-to-bin mapping is exposed as two **allocation-free utilities** (`OriginalIndexAtShiftedPosition`, `ShiftedPositionOfOriginalIndex`) with overflow-safe branch arithmetic; the nullable `ImmutableArray<int> SourceIndex` field is **removed** (F22).
- **Backend path, internal transform length, direction metadata and canonical `FourierBackendProvenance` reported in the result** (F12, F13), with **distinct descriptors** `fourier.forward` / `fourier.inverse` (and `fourier.shift` / `fourier.inverse-shift`). **No Bluestein warning** (approved R1 decision): dispatch is normal result metadata.
- **New `fourier.*` error codes** including `fourier.unsupported_length` (F07) and `fourier.invalid_sampling_interval`, and **one** warning code `fourier.normalization_underflow` (F05), following the accepted dotted-prefix pattern.
- **No new FFT implementation.** The existing vendor backend is reused through the isolated instance.

Frequency-component selection, harmonic ranking, financial interpretation, windowing, padding, smoothing, detrending, and any pipeline or registry framework remain outside the engine.

## Alternatives

- **Reuse or extend `SpectralEstimator`:** reject. It is an accepted domain contract with window and axis requirements and a one-sided output; widening it would change accepted T1 and T5 contracts and its JSON/metadata surface.
- **Widen `DftScalingConvention` to carry the four modes:** reject. It is an accepted single-valued T1 enum carried into `SpectrumResult`; changing it changes an accepted contract.
- **Rely on `FourierOptions` for normalization:** reject on evidence. The requested "Forward" mode (forward `1/N`) is not expressible, and the no-options default silently applies `1/√N`. Explicit scaling is the only uniform path for all four modes.
- **Restrict T6 to power-of-two lengths:** reject. The requirement covers odd, prime, and composite lengths, and the vendor already supports them via Bluestein. The cost is documented, not avoided.
- **Write a mixed-radix Cooley–Tukey implementation:** reject. It is a new numerical surface with no evidence of need, and it would duplicate the vendor without independent validation.
- **Use the vendor's `ForwardReal`:** reject. Its `n+2` padding requirement and `NotSupportedException` for `InverseExponent` would leak a vendor quirk into the contract.
- **Bind the Fourier API to `SampledSeries`:** reject. A general transform is unit-free; forcing an axis would duplicate T1 and make the math API unusable for plain sequences. Physical coordinates are obtained through the explicit frequency-axis utility instead.
- **Make round-trip validation a production operation:** reject. It would imply an analysis methodology the engine must not prescribe; it stays test-only.
- **Expose chirp/window/padding construction:** reject for T6. Each is a separate capability with its own numerical contract, and none is required by the transform itself.
- **Claim bounded cancellation latency:** reject on evidence. No hook exists inside the vendor transform; the limitation is stated instead.
- **Pin the Fourier provider globally through `FourierTransformControl.UseManaged()`:** reject (F01). It mutates process-global vendor state, is order-dependent with other consumers, and would change T1's behaviour. The isolated private instance is reachable in the installed dependency and verified by probe.
- **Warn on every Bluestein dispatch:** reject (approved R1 decision and F12). Dispatch is normal result metadata; a routine warning would make every non-power-of-two call look degraded.
- **Use positive Nyquist (`+N/2`) for the full complex frequency coordinates:** reject (F04). It duplicates a bin, makes `CyclesPerSample` non-injective over the full transform, and breaks the half-open interval `[-0.5, 0.5)`. T1's positive one-sided Nyquist bin is preserved separately.
- **Carry `FourierNormalization` in the frequency-axis operation or result:** reject (F03). The axis is a property of the bin index and sampling interval, not of the scaling applied to coefficients.
- **Publish a MathNet-specific numerical error bound, or claim Bluestein error is always at least radix-2 error:** reject (F02, F11). Neither is established; the model is TensorSpace-derived with an unknown backend constant, and no ordering law exists.
- **Reject transforms whose unscaled intermediates might overflow (magnitude preflight):** reject (F05, Q-14). It would refuse representable normalized results and add a non-contractual numerical gate.
- **Introduce a shared cross-operation budget framework:** reject (F07). Existing contracts have no cumulative elapsed accounting across independent operations, and none is authorized.

## Consequences

**Preserved:** three production assemblies and the unchanged dependency graph; every existing public API; T1 spectral conventions and `DftScalingConvention`; T5 spectral descriptions; all JSON schemas (T6 adds none); numerical, execution, and resource contracts; the 588-test accepted regression baseline.

**Accepted costs and limitations:**

- Non-power-of-two lengths carry Bluestein temporaries (`N + 2m` complex) and extra rounding; the path and `m` are reported as metadata, not warned.
- Cancellation latency remains bounded only by the whole transform. This is stated, not obscured.
- The vendor's global **parallel context** is shared state. The Fourier **provider** global is no longer shared: T6 never reads or writes it (I-17), and the accepted T1 path's dependence on it is recorded as a **pre-existing T1 limitation** that this decision does not change (F15).
- Estimates remain operation-owned engineering estimates, not peak-live memory or cumulative-allocation ceilings; the vendor's per-thread structures are not inventoried.
- No correctly rounded FFT, no proven error constant, no cross-platform bitwise equality, no ordering law between radix-2 and Bluestein error, no transcendental correct-rounding claim.
- Unscaled backend intermediates can overflow even when the normalized result would be representable; such transforms fail with `fourier.non_finite_output`.
- Lengths above `MaxSupportedTransformLength = 2²⁹ = 536_870_912` are rejected with `fourier.unsupported_length` because the Bluestein internal length `m = CeilingToPowerOfTwo(2N − 1)` would exceed the vendor's `2³⁰` guard (F18; the earlier `2^29 + 1` was off by one).

## Decision register (Q-1 … Q-14)

All fourteen are recorded and resolved in `T6-ARCHITECTURE.md` §8; the material resolutions after R1:

- **Q-1:** global pinning **rejected**; T6 uses a private isolated instance (F01), and T1's residual exposure is documented, not changed.
- **Q-3, Q-4, Q-5, Q-8, Q-9:** adopted as proposed (separate reconstruction operation, new enum, no mandatory `SampledSeries`, production shift utilities, test-only round-trip validation).
- **Q-6:** Bluestein accepted; the routine warning is dropped and replaced by result metadata.
- **Q-7:** Bluestein formula accepted, with `MaxSupportedTransformLength` and `fourier.unsupported_length` above it.
- **Q-10:** `NumericContext` is required, no default argument.
- **Q-11:** sampling-independent descriptors use the literal `"none"`; existing descriptor id and schema-version conventions followed.
- **Q-12:** Nyquist signed coordinate is **`−N/2`** for the full complex transform (F04); T1's `+0.5` one-sided bin is preserved through `|s(N/2)| / N = 0.5`.
- **Q-13:** normalization underflow to zero is **accepted** with the warning `fourier.normalization_underflow` and a diagnostic element count (F05).
- **Q-14:** the `Math.ILogB` magnitude preflight is **rejected outright** (F05); no magnitude-based preflight rejection is authorized.

## Refinement findings and validation status

T6.0-R1 records findings **F01–F15** and T6.0-R2 records **F16–F25**, both with full traceability in `T6.0-REVIEW-REFINEMENT.md`. Summary of how each is addressed in this design set:

| Finding | Resolution in this design set |
|---|---|
| F01 backend isolation | Private `ManagedFourierTransformProvider` instance; global mutation rejected; availability verified by pinned source and a 0-error compile probe |
| F02 numerical error model | `‖F‖₂ = √N` correction, normalization-dependent scaling, round-trip/Parseval/symmetry tolerances re-derived, Bluestein ordering claim removed, reference error made explicit |
| F03 physical frequency coordinates | `FrequencyResolution = 1 / (N · ΔT)` reusing `SpectralFrequencyResolution.Calculate`; normalization removed from the axis; literal fixtures added |
| F04 signed frequency convention | Negative Nyquist, `s(k)` definition, `CyclesPerSample ∈ [−0.5, 0.5)`, shift moves positions only, T1 mapping stated |
| F05 normalization accuracy | `ScaleFactor` defined as the applied binary64 factor; exactness claims corrected; underflow warning added; no magnitude preflight |
| F06 real reconstruction contract | Pairwise comparisons, four-component scale, overflow-safe comparison, inclusive boundary, reported residuals, no repair, no silent discard |
| F07 execution and resources | Work/memory re-derived per operation from inventory, preflight ordering, checkpoints on every linear pass, checked arithmetic, length limits, `elapsed >= deadline`, no shared-budget framework |
| F08 test methodology | Predeclared constants `C₁ = 64`, `C₂ = 64` (raised to `128` by F26), `C₃ = 256`; observation seams by distinct failure codes and metadata; ownership test corrected |
| F09 decision register | Q-1 … Q-14 completed with resolutions |
| F10 determinism | Contradictory cross-platform bitwise-determinism claim removed; determinism scoped to same runtime/provider instance/input/options |
| F11 source language | Dart/transpiled statement removed; pinned `v5.0.0` C# source references provided |
| F12 provenance | Single canonical `FourierBackendProvenance` type used identically in architecture, contracts, diagnostics and plan |
| F13 direction metadata | Distinct `fourier.forward` / `fourier.inverse` descriptors plus `FourierDirection` result metadata |
| F14 boundary test | Restated as an allow-list naming only the approved `SpectralFrequencyResolution` reuse |
| F15 historical records | T1 power-of-two-only test coverage and T1's Bluestein-unmodelled work/memory gap confirmed as **pre-existing T1 limitations**; hosted-run reconciliation closed by independent review (F25) |
| F16 numerical equations | Corrected normwise `c·u·L·√N·‖x‖₂`, per-element `c·u·L·N·M`, and `\|α\|`-scaled forms carried into every equation; constants re-justified |
| F17 literal fixtures | `N = 4, ΔT = 0.25` fixture corrected to `0, 1, -2, -1`; signed-index range proof uses `−floor(N/2)` |
| F18 length limits | `MaxSupportedTransformLength = 2²⁹`; radix-2 and Bluestein path limits derived separately, vendor `CeilingToPowerOfTwo` guard verified |
| F19 preflight ordering | Mandated 14-step order adopted in `T6-IMPLEMENTATION-PLAN.md` §3 and §6, with resource-before-input precedence documented |
| F20 real reconstruction | Pair count `floor(N/2) + 1`; input residual in input units, output residual in normalized inverse-output units; overflow-safe algorithm specified |
| F21 backend observation | Internal deterministic backend adapter with invocation count, dispatch observation, simulated in-backend cancellation/deadline; no public test-only API |
| F22 shift mapping | Allocation-free mapping utilities replace the nullable `SourceIndex` array |
| F23 normalization test | `ScaleFactor` asserted against the specified binary64 expression, not against a correctly rounded ideal |
| F24 backend accuracy | One-ulp twiddle claim removed; singleton-vs-constructed-instance clarified; no claim of complete isolation from vendor parallel infrastructure |
| F25 hosted validation | Workflows #68–#71 reconciled at exact SHAs and run IDs by independent reviewer; blocker removed |
| F26 round-trip model | Composed normwise model `‖ê_rt‖₂ ≲ (c_f + c_i)·u·L·\|β\|·‖x‖₂` with `β = α_f·α_i·N` taken from reported binary64 `ScaleFactor`s; conservative per-element form carries `√N`; the tighter form is recorded as rejected; `C₂` raised to `128` |
| F27 exactness | Power-of-two exact round-trip requirement removed; only `N = 1` is asserted exact; general comparisons use the tolerance policy |
| F28 real reconstruction | **Open blocking obligation for T6.3 - resolution proposed at T6.3.0 and corrected at T6.3.0-R1, pending independent acceptance.** The exponent-only conjugate-symmetry comparison is rejected and not implemented; a complete overflow-safe comparison retaining exponent **and** significand information, with literal boundary tests, is required before T6.3. The corrected replacement contract, predeclared fixtures and independently derived expected results are recorded in `T6.3.0-NUMERICAL-REFINEMENT.md` sections 2-6 and 11 with raw output in `scripts/t6-3-0-conjugate-symmetry-reference-output.txt` |
| F29 implementation consistency | Work/memory formulas reconciled with actual passes and allocation inventory; tolerance example corrected; the "caller tolerances are always looser" claim removed; radix-2/Bluestein memory description corrected; completion-checkpoint test pattern and integer modular phase reduction adopted |
| F30 namespace collision | `TensorSpace.SignalProcessing.Fourier` renamed `TensorSpace.SignalProcessing.FourierTransforms` because it shadows MathNet's `Fourier` class at `SpectralEstimator.cs` line 162; T1 unchanged |
| F31 invocation-count test | The vacuous counter is replaced by a counting adapter wrapping the delegates the operation actually calls; zero invocations asserted after argument rejection in both directions |
| F32 execution-test matrix | Full rejection/success matrix asserted with actual invocation counts in both directions, the `elapsed == deadline` boundary, final-publication failures with one invocation, and the `3N + 4` observer inventory |
| F33 result invariants | `FourierTransformResult` and `FourierBackendProvenance` constructors made `internal`; types and properties remain public and immutable; O(1) invariants only, no duplicated O(N) pass |
| F34 provider isolation and concurrency | Behavioral isolation test implemented using the transitively available `MathNet.Numerics` (no dependency added), restoring the previous provider in a `finally`; concurrency extended to `N = 256/1024/1023/1025` both directions; shared `CommonParallel` caveat retained |
| F35 numerical independence | Independent mathematical round-trip targets derived from requested modes; magnitude convention corrected to maximum complex modulus (`‖x‖₂ ≤ √N·M`); norm-preservation fact renamed and a genuine β-invariant relative reconstruction measure added (`C₄ = 256`) |
| F36 planning arithmetic | Checked length/backend-path/internal-length/work/memory arithmetic extracted into one internal allocation-free `FourierTransformPlan.Create` consumed by production; no public planning API; limit unchanged |
| F37 documentation and consumer | xUnit (not MSTest) recorded; service-owned provider versus operation-owned working buffers; `fourier.backend_unavailable` reserved; underflow count as warning-message text; isolated package-only consumer extended with a T6.1 Fourier example |
| F38 provider isolation | A test-only discriminating `IFourierTransformProvider` records every complex one-dimensional entry point; both T6 directions record zero invocations while an explicit global control call records exactly one and reproduces the published coefficients bitwise; install/restore asserted; the facts run inside a `DisableParallelization` xUnit collection so no other test executes during their global-provider window |
| F39 result invariants | The internal result constructor revalidates length, expected backend path and expected internal length through `FourierTransformPlan.Create`; literal counterexamples `N = 3`/Radix2/3, `N = 5`/Bluestein/8, `N = 8`/Bluestein/16 rejected; complete descriptor metadata validated; no O(N) pass added |
| F40 targeted test improvements | Completion-checkpoint facts assert `2N + 3` observations and zero `output normalization`/`result publication` observations; concurrent results selected by invocation index and requested direction; warnings compared by code and message; argument-name assertions use the exception message because this SDK exposes no `ParameterName` accessor |
| F41 evidence and documentation | Workflow #75 (run 49008702329, commit `dbad597…`, jobs 150742372425/150742372620, 679/679) recorded as independently inspected hosted evidence with the verbatim consumer output; provider-isolation claims reconciled with the discriminating-provider methodology; the checked-overflow failure-code claim corrected to "defensive and unreachable"; the #71/`d4d84a1…` versus `e193613…` baseline attribution corrected |
| F42 shift metadata (reviewer-approved refinement) | `FourierShiftDirection { Shift, InverseShift }` added as immutable result metadata; `ShiftAmount` is the applied source-index offset per direction (`⌈N/2⌉` / `⌊N/2⌋`); internal constructor validates direction, length, offset and coefficient count; permutation algorithms unchanged |
| F43 coordinate arithmetic | The exponent-scaled product helper is removed; coordinates are the ordinary binary64 product `(double)s(k) * FrequencyResolution`; the coordinate-underflow limitation is removed because `abs(s·df) >= df > 0` for nonzero `s`; non-finite products rejected with `fourier.non_finite_output` naming the first offending bin |
| F44 shift input contract (reviewer-approved refinement) | `Shift`/`InverseShift` take `ReadOnlySpan<Complex>` plus a required `NumericContext`; array-only and optional-context overloads removed; `ImmutableArray.AsSpan()` composes directly with T6.1 coefficients; caller no-concurrent-mutation ownership documented |
| F45 resource estimates | Estimates recomputed from the actual per-operation inventory in one internal `FourierFrequencyPlan` with checked arithmetic: axis `7N + 19 + 2U` work (final form after F49) / `20N + 1024` bytes; permutation `6N + 13` work / `16N + 512` bytes; the incomplete-lower-bound wording removed; blank-unit scan moved after the resource preflight |
| F46 axis invariants | The internal axis constructor requires a finite positive resolution independently before the numeric (`==`, not bitwise) T1-consistency comparison, rejecting the `N = 1, ΔT = 5e-324` counterexample where the T1 helper itself returns `+Infinity` |
| F47 shared helper | One internal `FourierShiftCoordinates` holder provides both overflow-safe index mappings to the scalar utilities and the permutations; no new public API |
| F48 tests and documentation | Direction/offset metadata, span composition, caller immutability, subnormal nonzero coordinates, binary64 multiplication consistency, absence of `FourierNormalization`, production estimate boundaries, the full `InverseShift` execution matrix and sequential-versus-concurrent metadata asserted; the incorrect scalar integer-overflow justification for the `2^29` limit removed, limit retained as an approved consistency policy |
| F49 resource inventory (final closure) | Frequency-axis work estimate accounts conservatively for **both** sampling-unit scans (`ResolveFrequencyAxis` plus the internal `FourierFrequencyAxis` constructor): `W_axis = 7N + 19 + 2U`; the admitted scans are not individually checkpointed per character; the memory inventory no longer attributes a derived unit string to the operation because `FrequencyUnit` is generated on property access; coordinate mathematics unchanged |
| F50 test evidence (final closure) | Four facts call the internal `FourierFrequencyPlan` helpers directly at `N = 1`, representative lengths, `N = 2^29` and sampling-unit character counts `1, 6, 1000, 4096, 1000000` with independently calculated literal work and memory figures and no large allocations; the existing axis fact verifies the actual public API has no `FourierNormalization` input or output across all four modes |

**Unresolved blockers (explicit):**

1. **No production Fourier code exists**, so every numerical statement in this design set is a definition, a derivation, or a verified backend statement — none is measured production behavior. Measured probe data is labelled informational.
2. **T1 is not modified.** Its provider-global dependence and its Bluestein-unmodelled estimates remain pre-existing limitations, recorded for the reviewer.
3. **Residual vendor process-global parallel context.** `MathNet.Numerics.Threading.CommonParallel` remains shared for internally parallel transform cases; it is scheduling-only and documented, not eliminated.
4. **F28 remains open** and is an explicit prerequisite for T6.3 real reconstruction; it does not block T6.1, which does not implement reconstruction. A corrected replacement contract and an extended independent fixture set were proposed at T6.3.0 and corrected at T6.3.0-R1 (`T6.3.0-NUMERICAL-REFINEMENT.md` sections 2-6 and 11); F28 stays open until that proposal is independently accepted, and T6.3 remains unauthorized.

**Resolved by independent review (F25):** the hosted-run reconciliation blocker is closed. Workflows #68 (`2a77642…`, run 48831788997), #69 (`689c9a1…`, run 48832894071), #70 (`17284d9…`, run 48927484368) and #71 (`d4d84a1…`, run 48927656258) all succeeded; the Windows and Ubuntu logs for #69 and #71 were inspected by the independent reviewer and show 588/588 tests passing with zero failures, zero skipped tests, zero build warnings and zero build errors, and the isolated external package-only consumer passed.

**Resolved by T6.1 implementation:** the T6.1 subset (complex transforms, normalization, results, provenance, descriptors, preflight, checkpoints, internal backend adapter) is implemented and validated in `T6.1-VALIDATION.md`. T6.2 and T6.3 remain unauthorized until T6.1 is independently accepted.

**Resolved by T6.1-R1 refinement (F31–F37):** the targeted contract and validation refinements above are implemented; the public surface is unchanged, no new dependency or public type is introduced, and the shared vendor parallel context remains the only documented residual global. F28 still gates T6.3.

**Resolved by T6.1 closure (F38–F41):** the discriminating provider-isolation test, the plan-based result-constructor invariants, the targeted test strengthening, and the evidence/documentation corrections are complete. The public surface, the numerical engine, the normalization policy and the resource-estimation formulas are unchanged; the suite is 682 tests locally (Core 34, SignalProcessing 624, Serialization.Json 24). F28 still gates T6.3, and final independent closure verification gates T6.2.

**Resolved by T6.2 implementation (commit `046f748fc2e22958239768aa24bfa62560e408fd`):** the independent frequency-coordinate and coefficient-permutation subset is implemented in the approved namespace - `FourierBinCoordinate`, `FourierFrequencyUtility`, `FourierFrequencyAxis`, `FourierShift`, `FourierShiftResult` - usable without performing any transform, with no MathNet call and no vendor global touched. Invariant I-12 is enforced by calling `SpectralFrequencyResolution.Calculate` and requiring the published resolution to be finite, positive and numerically equal to the T1 derivation inside the axis constructor; invariant I-11 is asserted against actual T1 one-sided spectrum output. One contract gap required a documented decision rather than a workaround: the accepted design did not define the case where the frequency resolution is finite and positive but a signed-index multiple is not representable, so the smallest compatible rule (reject with `fourier.non_finite_output` naming the first offending bin, publish nothing) was recorded in `T6-FOURIER-CONTRACTS.md` §13 and `T6.2-VALIDATION.md` §5 for reviewer confirmation. `ForwardReal` and `FourierRealReconstructor` remain proposals, and F28 still gates T6.3. T6.2 acceptance is pending independent review.

**Addressed by T6.2-R1 refinement (F42–F48, from baseline `1c7bad0d749e96940654da8f53c6c910ed3275d5`):** the reviewer-accepted T6.2 mathematical conventions are unchanged; the refinements are the shift direction metadata and per-direction applied offset (F42), ordinary binary64 coordinate multiplication with the underflow limitation removed (F43), span-based shift inputs with a required context (F44), inventory-matched work and memory estimates in an internal planning helper (F45), an independent finite-positive resolution rule in the axis constructor (F46), one shared internal shift-coordinate holder (F47), and strengthened tests plus the removal of the incorrect integer-overflow justification for the `2^29` consistency limit (F48). F42 and F44 are reviewer-approved refinements to the original design, not developer implementation defects. The local Release gate is 783 tests (Core 34, SignalProcessing 725, Serialization.Json 24) with zero failures, zero skips, zero warnings and zero errors, three `1.0.0` packages and both consumers passing; hosted workflow **#78** (run 49063003195, Windows job 150918770394, Ubuntu job 150918770050, 773/773 on both platforms at the T6.2 baseline) is recorded as independently inspected hosted evidence. **Independent T6.2-R1 acceptance is not claimed here**, and T6.3 remains unauthorized with F28 open.

**Closed by T6.2 final closure (F49, F50):** T6.2-R1 was independently accepted at implementation `5b697f3cbd3a31c08bd457b1874c57c732491004` and documentation `28fb06f0fab5634531ebad25c43eef515bd1601b`, with F42, F43, F44, F46 and F47 resolved and F45 and F48 substantially resolved; the two final-closure obligations are resolved in this segment and no T6.2-R2 milestone is required. The frequency-axis work estimate now admits both sampling-unit scans (`7N + 19 + 2U`) and states that the scans are not checkpointed per character; the memory inventory no longer counts a derived unit string because `FrequencyUnit` is generated on property access; and four new facts exercise the internal planning helpers directly with independently calculated literal figures. The documented permutation limit figure at `N = 2^29` is `8,589,935,104` bytes (`16·N + 512`), correcting an arithmetic error in the earlier record. The local Release gate is 787 tests (Core 34, SignalProcessing 729, Serialization.Json 24) with zero failures, zero skips, zero warnings and zero errors, three `1.0.0` packages and both consumers passing. Hosted workflow **#79** (run 49078453833, Windows job 150967789600, Ubuntu job 150967789826, 783/783 on both platforms at `28fb06f…`) is recorded as independently inspected hosted evidence. **Independent T6.2 acceptance is requested, not claimed here**; T6.3 is not authorized and F28 remains open.

**Proposed by T6.3.0 numerical refinement (F28 resolution, pending independent acceptance):** the
conjugate-symmetry acceptance decision is re-specified as an overflow-safe comparison that keeps
both exponent and significand information - exact component differences, an overflow-safe complex
2-norm residual `rho`, the accepted four-component scale `sigma`, a checked-add tolerance
`tau = absTol + relTol*sigma`, and the inclusive binary64 decision `rho <= tau` - with separate
input-symmetry and output-imaginary-residual acceptance contracts, explicit zero, signed-zero,
subnormal, maximal-finite and nonrepresentable-residual/tolerance rules, DC and Nyquist
self-paired rules, and a 25-fixture independent reference set whose expected values are derived
without production code. No production reconstruction code, public member, error code,
dependency, package version or serialization change was made; all 921 accepted regression tests
remain. F28 is still open and T6.3 is still unauthorized.

**Corrected by T6.3.0-R1 numerical refinement (F94-F98, pending independent acceptance):** the
F28 proposal is re-specified after independent review. The misuse of Sterbenz's lemma is removed
and the residual components are ordinary rounded binary64 operations, with `3.0 - 2^-52` (rounded)
and `1.0 - 2^-53 = 0x1.fffffffffffffp-1` (exact, but outside Sterbenz's hypothesis) as
counterexamples; the scaled-norm overflow guarantee is restated (no intermediate
can overflow, the final product rounds to `+Infinity` only at or above `2^1024 - 2^970` - half
an ULP above `DBL_MAX`, with equality rounding to `+Infinity` - and the earlier
"therefore unrepresentable norm" implication is false at `large = DBL_MAX`, `small = +0.0`);
computed acceptance and exact mathematical acceptance are separated into two named contracts and
the unsupported universal `2u` divergence band is replaced by named divergence classes; the
checkpoint inventory is recalculated to `3*N + floor(N/2) + 5` over eight labels; `E_imag` gains an
overflow-safe evaluation order `((C1*u)*L)*(|alpha_i|*N)*M` with a finiteness proof, the maximum
complex modulus convention, and zero/subnormal/nonrepresentable threshold rules; and the reference
generator gains two-component norm-overflow fixtures, ordinary 3-4-5 fixtures, output-acceptance
boundary fixtures and budget-boundary fixtures, replaces the logarithm-based exponent oracle with
exact `math.frexp` extraction, reconciles failure precedence with the algorithm, and exits
nonzero on unexpected results. No production assembly, public API, dependency, package version or
serialization change was made; all 921 accepted regression tests remain. F28 is still open and T6.3
is still unauthorized.

**Refined by T6.3-R1 implementation closure (F99-F101, pending independent acceptance):** from the
independently verified T6.3 baseline `c0f6269aa71ae1ea732816fd62497f358047d9d5`, the accepted T6.3
implementation receives only the targeted closure corrections. F99 removes the unconditional
diagnostic-string construction from the conjugate-symmetry validation loop, so the successful
symmetry path performs no per-pair managed allocation while diagnostic content, failure precedence,
ascending bin traversal, the comparison count `floor(N/2) + 1`, the numerical results, the accepted
work and memory formulas and the checkpoint ordering stay unchanged. F100 adds the two-component
subnormal fixture `SN1` (exact norm `sqrt(2) * s` versus computed scaled norm `s` at `s = 2^-1074`,
computed acceptance `true` and exact mathematical acceptance `false`), the finite-exact-norm
overflow fixture `NO3` (operands `0x1.00385c67dfe33p+1023` and `0x1.bb471f800f2c7p+1023` read off
the independently derived bit patterns `0x7fe00385c67dfe33` and `0x7febb471f800f2c7`, both below
the overflow-rounding threshold `2^1024 - 2^970` (half an ULP above `DBL_MAX`, equality rounding
to `+Infinity`), with an exact squared norm not exceeding `DBL_MAX^2` so NO3's exact mathematical
norm lies inside the finite binary64 range (a representable exact norm against a non-finite computed norm rejected as a nonrepresentable residual)
and the simultaneous residual/tolerance overflow fixture `NO4`; the reference generator now carries
35 fixtures with a 662-line committed raw output and still exits nonzero on any unexpected decision.
F101 reconciles the documentation: the accepted T6.3.0-R1 baseline `ae6c8479…` belongs to workflow
#119 (run 49747994091), backward-normalized `ForwardReal` publishes scale factor `1` while
backward-normalized inverse reconstruction publishes `1/N`, the successful reconstruction checkpoint
count is `3N + floor(N/2) + 5` and the count through backend completion is `2N + floor(N/2) + 4`,
the `X4` fixture's real residual overflows while its imaginary residual is zero, the overflow-rounding
threshold is `2^1024 - 2^970`, half an ULP above `DBL_MAX` with equality rounding to `+Infinity`, the unsupported universal one-ULP norm-divergence guarantee is removed,
and `1 - 2^-53 = 0x1.fffffffffffffp-1` is stated as exact. The outstanding F98 administrative items
are completed without reopening T2.6. No new mathematical capability, public API member, dependency,
package version or serialization change was made; the accepted computed binary64 contract, `NumericContext`
and `NumericBudget` are unchanged; all 971 existing regression tests are preserved and the expected
total is 974. The implementation head `0e3668ce03a30e7ea3de32377da33b40928a3284` passed the hosted
Release gate on both platforms at that exact commit (workflow #126, run 50427145959, Ubuntu job
155591404846, Windows job 155591405202, both `success`): `0 Warning(s) / 0 Error(s)`, 974/974 tests
(Core 34, SignalProcessing 916, Serialization.Json 24) with zero failures and zero skips, three
`1.0.0` packages and both consumers passing. **Independent T6.3-R1 acceptance is requested, not
claimed here**, and T6.4 is not begun.

**Closed by T6.4 scientific integration, hardening and final closure (from the independently accepted
T6.3-R1 closure head `8d778e5fad12ffa947f43eb584845edc355feedb`, workflow #128, run 50430874251, 974/974
on both platforms):** no production source file, public signature, numerical contract, tolerance, dependency,
package version or serialization format changed. The complete T6 public surface is exercised end to end
through representative independent scientific scenarios (`FourierScientificIntegrationTests`, 8 facts): complex
forward and inverse against the defining DFT sums, closed-form impulse/sinusoid/Nyquist targets, the real
forward plus reconstruction scientific loop, frequency coordinates and shifting, caller-composed forward-then-shift-then-inverse
composition bounded by the accepted round-trip model with `beta = 1`, Parseval at `N = 1023/1024/4095/4096`, and
conjugate symmetry of real inputs, on both backend paths across odd and even lengths. The accepted absolute
single-transform bound is a function of `N` while the Bluestein chirp convolution's error tracks the padded internal
length `m`, so unit-modulus sinusoids at `N = 1023`/`N = 4095` are outside the accepted model; that limitation is
documented rather than worked around, and no bound was widened. Release-mode benchmark evidence
(`samples/TensorSpace.Fourier.Benchmarks`, committed raw output `scripts/t6-4-fourier-benchmark-output.txt`) records
median elapsed time, throughput and measured managed allocation for both backend paths with a 3-warm-up/7-measured
methodology and an environment header, keeps the accepted work and memory estimates beside (never substituted for)
the measurements, and re-confirms the F99 absence of per-compared-pair allocation on the successful symmetry path
through a differential residual of `-56` to `96` bytes per whole operation. No machine-dependent timing assertion is
a CI gate. The hardening audit found one genuine gap - the real surface had no concurrency, immutability or provider-isolation
coverage of its own - closed by `FourierRealSurfaceHardeningTests` (8 facts) including the real surface never reaching the
discriminating global provider or the complex entry points. The remaining F98/F101 documentation items from the independent
T6.3-R1 review are re-verified and closed, and milestone status is reconciled across the roadmap, this ADR, the T6
implementation and test plans and the migration log. Sixteen new facts take `TensorSpace.SignalProcessing` from 916 to 932
and the expected total from 974 to **990**; all 974 accepted regression tests are preserved. **Independent final T6 acceptance
is requested, not claimed here**; no package publication, release tag, new mathematical capability, public API member,
`NumericContext`/`NumericBudget` change or successor milestone was made.

**T6.4-R2 (final evidence and administrative closure, F106-F108).** This round changes no API decision, no
signature, no numerical contract, no tolerance constant and no production path. It adds one non-gating
executable diagnostic, `TensorSpace/samples/TensorSpace.Fourier.NumericalDiagnostics`, which re-measures the
three reported Bluestein closed-form sinusoid counterexamples and commits its raw stdout as
`scripts/t6-4-r2-bluestein-probe-output.txt` (131 lines, exit 0), including the actual binary64 input
component bit patterns; a numerical-model overrun there is a reported measurement, an execution failure
(a failed `NumericResult`) is reported distinctly, and no test or CI gate consumes the artefact. The
general-purpose Fourier API therefore keeps its accepted accuracy statement in the form it was accepted in:
the per-element bound `C1*u*L(N)*|alpha|*N*M` bounds a transform of length `N`, the Bluestein chirp
convolution's observed error tracks the padded internal length `m`, and the resulting limitation is
**accepted by the architect with further improvement deferred**. Nothing in this ADR, and nothing in any
milestone-acceptance wording, claims a universally proven FFT error bound or a proven bound for the chirp
construction; evaluating the same algebraic expression with `m` substituted is a diagnostic observation only.
The documented maximum stage count over the admissible lengths is 32 (attained at `N = 2^29 - 1` with
`m = 2^30`), correcting the figure 31 in earlier records without changing any constant. The independent
reference generator consumes the exported bit patterns and regenerates its committed output at 290 lines,
exit 0. **T6 is accepted and closed** at the closure head `650b83d5871809ae22aa2937927d84808ad3bc41` (`TensorSpace CI`
workflow **#134**, run ID `50584090381`, Windows job `156083393641`, Ubuntu job `156083393842`, 990/990 per platform,
three `1.0.0` packages and both consumers passing); the F102-F108 dispositions are accepted, the F106 Bluestein accuracy
limitation is accepted with further improvement deferred, no T6.4-R3 is required, and no package publication, release tag
or successor milestone was made.
