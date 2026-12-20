# T6 General-Purpose Fourier API — Closure Record

This document closes the T6 milestone family. It records every T6 review-finding
disposition, the capabilities that are actually supported, the capabilities that
were deliberately deferred, and the validation evidence for each accepted head.

Status of this round: **T6.4-R2 is independently accepted and the T6 milestone family is
accepted and closed.** The accepted head is `650b83d5871809ae22aa2937927d84808ad3bc41`, verified by
`TensorSpace CI` workflow **#134** (run ID `50584090381`, Windows job `156083393641`, Ubuntu job
`156083393842`), 990/990 tests on each platform. T6.0 through T6.3-R1 remain independently accepted,
the F102-F108 dispositions are accepted, the F106 Bluestein accuracy limitation is accepted with
further improvement deferred, and no T6.4-R3 is required. Section 8 records the acceptance.

## 1. Milestone chain and accepted heads

| Milestone | Role | Head / evidence |
| --- | --- | --- |
| T6.0 | Design and documentation only | from accepted baseline `499e2dff34637386bdea82663d0871fe08fe6392`; design set proposed, reviewed with F01–F15 |
| T6.0-R1 | Design refinement (F01–F15) | from `689c9a1257f8d29a86c92a114a55e34e71fc938f`; accepted in principle with F16–F25 to resolve |
| T6.0-R2 | Final design refinement (F16–F25) | accepted with tracked implementation obligations |
| T6.1 | Complex forward/inverse implementation | from `e193613999024015c088989c3e7e089c84dead68`; accepted in principle with F31–F37 substantially resolved |
| T6.1-R1 | Targeted implementation refinement (F31–F37) | from `dbad597535f64d2f6e72cce43faac1b9eec07a7a` |
| T6.1 closure | Evidence and documentation closure | accepted and closed at `a29f1f7c0c826d608e79664a96a8175a2b046f9a`, workflow **#77**, run `49032673490`, 682/682 per platform |
| T6.2 | Frequency coordinates, shifting, frequency axis | reviewed from `1c7bad0d749e96940654da8f53c6c910ed3275d5`; implementation `5b697f3cbd3a31c08bd457b1874c57c732491004`, documentation `28fb06f0fab5634531ebad25c43eef515bd1601b` |
| T6.2-R1 | Frequency utility contract refinement (F42–F48) | accepted |
| T6.2 final closure | F49, F50 | accepted and closed |
| T6.3.0 | F28 conjugate-symmetry contract, design and reference validation only | from the accepted T2.6 closure head `d8e3257a8a99138058b7a21653c8655884f2f078`; head `48cce6fd092504e508662c60f12b9acde2647c19` |
| T6.3.0-R1 | F94–F98 corrections to the F28 proposal | head `ae6c8479de56d78f89f0520d8f994442a13defcf`, workflow **#119**, run `49747994091` |
| T6.3 | Real-input forward transform and real reconstruction | implementation `31a7344845773629a0c39b14c3b2b9c2d1357096`, workflow **#124**, run `49946752369`, 971/971; independently verified baseline `c0f6269aa71ae1ea732816fd62497f358047d9d5`, workflow **#125**, run `49950716056` |
| T6.3-R1 | F99–F101 targeted corrections | implementation `0e3668ce03a30e7ea3de32377da33b40928a3284`, workflow **#126**, run `50427145959`, 974/974; SHA-record `53f62fc412f88714d73f4af108b4a79dadac6695`, workflow **#127**, run `50430493298`; closure head `8d778e5fad12ffa947f43eb584845edc355feedb`, workflow **#128**, run `50430874251`, 974/974 |
| T6.4 | Scientific integration, hardening, final closure | implementation head `3fca4825cc38ac6c95da33c162f9c1bdab8b86df` (pushed from `8d778e5…`, workflow matrix run at that exact head); see `T6.4-VALIDATION.md` §10 |
| T6.4-R1 | F102-F105 evidence refinement | from the accepted baseline `73f9c11bc368530c42ff54f202a8bf90a280e502` (workflow **#130**, run `50523482525`); implementation head `a4d663d2ecf011c0f6f8a606bf3ee0c721acbb7d`; reviewed head `b7a99846d9a56bd0b96f8219a16845ff08ad6346` (workflow **#131**, run `50556792767`) |
| T6.4-R2 | Final evidence and administrative closure (F106–F108) | from the reviewed T6.4-R1 head `b7a99846d9a56bd0b96f8219a16845ff08ad6346`; implementation head `230a9a5ccc2b07998c08b8ecc63ae4e82b3148ea`; **accepted and closed** at the closure head `650b83d5871809ae22aa2937927d84808ad3bc41`, workflow **#134**, run `50584090381`, 990/990 per platform |

## 2. Review-finding dispositions

Numbering F01–F101 is shared across the repository. **F51–F93 belong to the T2.6
harmonic-fitting milestone family and are recorded in `T2.6-CLOSURE.md`; they are
outside T6 and are not re-listed here.** The T6 findings are F01–F50 and F94–F101.

| # | Subject | Disposition |
| --- | --- | --- |
| F01 | Backend isolation / process-global provider pinning | Resolved — private isolated provider instance, pinned dependency version |
| F02 | Fourier-matrix norm √N in the error model | Resolved — norm applied in per-element, round-trip, Parseval and symmetry equations |
| F03 | Frequency-axis formula | Resolved — `FrequencyResolution = 1 / (N · ΔT)`, normalization-independent |
| F04 | Signed frequency convention | Resolved — negative Nyquist, shift moves positions not coordinates |
| F05 | Normalization exactness and underflow policy | Resolved — representability of `1/N` and `1/√N` stated correctly, subnormal policy defined |
| F06 | Conjugate-symmetry contract for real reconstruction | Resolved as a contract; the acceptance test itself became F28 |
| F07 | Work and memory estimates from actual inventory | Resolved — derived from the implementation, checked arithmetic, length limits |
| F08 | Test methodology (derived thresholds, invalid evidence patterns) | Resolved — predeclared constants only |
| F09 | Decision register Q-1 … Q-14 | Resolved — complete register |
| F10 | Cross-platform bitwise determinism claims | Resolved — claim restricted to same-operation determinism |
| F11 | MathNet source language claim | Resolved — C# sources, Dart statement removed |
| F12 | Backend provenance consistency | Resolved — one canonical `FourierBackendProvenance` |
| F13 | Shared forward/inverse descriptor | Resolved — distinct descriptors |
| F14 | Architecture-boundary allow-list | Resolved |
| F15 | Historical validation reconciliation | Resolved |
| F16 | √N applied in the actual error equations | Resolved |
| F17 | `N = 4` frequency fixture signed-Nyquist contradiction | Resolved |
| F18 | Transform-length derivation off by one | Resolved — `2N − 1 ≤ 2^30` gives `N ≤ 2^29` |
| F19 | Preflight ordering and T1 formula reuse | Resolved — preflight before any linear input scan, re-derived formula |
| F20 | Conjugate-pair count and residual scaling | Resolved — self-paired bins counted, comparison lattice fixed |
| F21 | Backend-invocation observability | Resolved — backend execution observer |
| F22 | Ambiguous nullable `SourceIndex` | Resolved — allocation-free index-mapping utilities |
| F23 | `ScaleFactor` versus hypothetical rounded result | Resolved — asserted against the accepted exact policy |
| F24 | Twiddle one-ULP claims and provider acquisition | Resolved |
| F25 | Hosted validation reconciliation for #68/#69 | Resolved and closed |
| F26 | Round-trip error model inconsistency | Resolved |
| F27 | Exact power-of-two round-trip requirement | Resolved before implementation — requirement removed, `N = 1` exact identity retained |
| F28 | Conjugate-symmetry test compared only binary exponents | **Closed.** Deferred at T6.0-R2 as a numerical refinement, then resolved by the T6.3.0/T6.3.0-R1 accepted contract (`rho <= tau`, four-component scale, checked-add tolerance) and implemented in T6.3 |
| F29 | Implementation-consistency items | Resolved |
| F30 | `TensorSpace.SignalProcessing.Fourier` breaks accepted T1 code | Resolved by rename to `FourierTransforms` |
| F31 | Disconnected invocation counter in the non-invocation test | Resolved |
| F32 | Invocation counts across the rejection/success matrix | Resolved |
| F33 | Public construction of inconsistent result values | Resolved — internal checked constructors |
| F34 | Behavioral provider-isolation test and wider concurrency lengths | Resolved |
| F35 | Expected values derived from production metadata | Resolved — independent references |
| F36 | Duplicated planning arithmetic between production and tests | Resolved — extracted internal plan helpers |
| F37 | Documentation and consumer gaps | Resolved |
| F38 | Indistinguishable provider-isolation test | Resolved — discriminating global provider instance |
| F39 | Ad-hoc internal result validation | Resolved — validation agrees with the production plan |
| F40 | Execution, concurrency and rejection tests strengthened | Resolved |
| F41 | Hosted evidence, isolation wording, overflow code claim, baseline attribution | Resolved |
| F42 | `ShiftAmount` reported `ceil(N/2)` for both directions | Resolved as the accepted `(N + 1) / 2` convention with `InverseShift` restoring bitwise |
| F43 | `TryRepresentableProduct` exponent-scaled multiplication | Resolved |
| F44 | Shift API signatures | Resolved as an approved API refinement (`ReadOnlySpan` plus context) |
| F45 | Admission-control estimates as incomplete lower bound | Resolved — estimates match the actual inventory |
| F46 | Internal axis constructor accepting the T1 helper's non-finite result | Resolved |
| F47 | Duplicated index-mapping functions | Resolved — one internal holder |
| F48 | Tests, documentation and the `2^29` limit justification | Resolved |
| F49 | Double validation of the sampling-unit string and work estimate | Resolved |
| F50 | Direct evidence that internal plan helpers produce published estimates | Resolved |
| F94 | Floating-point semantics of the residual (Sterbenz misuse) | Resolved — conditional-lemma misuse removed |
| F95 | Scaled-norm overflow guarantee | Resolved — the final product rounds to `+Infinity` only at or above `2^1024 - 2^970` (half an ULP above `DBL_MAX`, equality rounding to `+Infinity`), no intermediate overflow |
| F96 | Checkpoint inventory | Resolved — `3N + floor(N/2) + 5` invocations over eight labels |
| F97 | Output imaginary-residual threshold `E_imag` | Resolved — overflow-safe evaluation order, complex-modulus convention |
| F98 | Administrative T2.6 corrections | **Closed.** Completed across T6.3 and T6.3-R1 without reopening T2.6; the residual items were re-verified in T6.4 (`T6.4-VALIDATION.md` §6) |
| F99 | Per-pair diagnostic allocation on the successful symmetry path | **Closed** at T6.3-R1; recurrence absence re-measured in T6.4 (`t6-4-fourier-benchmark-output.txt` symmetry-path section) |
| F100 | Numerical boundary coverage (`SN1`, `NO3`, `NO4`) | **Closed** at T6.3-R1 |
| F101 | Documentation reconciliation | **Closed** at T6.3-R1; re-verified in T6.4 |
| F102 | Scientific-reference stage count, exactness claims and output regeneration | **Closed** at T6.4-R1 (regenerated again at T6.4-R2, see F107) |
| F103 | Scientific-integration comparison policies and the recorded Bluestein overruns | **Closed** at T6.4-R1; the overruns are re-measured reproducibly in T6.4-R2 (F106) |
| F104 | Benchmark evidence (operation-specific estimates, allocation API, difference column) | **Closed** at T6.4-R1; the `Stopwatch` allocation is documented as inside the measured window (F108) |
| F105 | Administrative F98/F101 corrections in the affected files | **Closed** at T6.4-R1 |
| F106 | Bluestein numerical limitation | **Accepted as a limitation, with further improvement deferred.** A reproducible non-gating diagnostic probe (`TensorSpace/samples/TensorSpace.Fourier.NumericalDiagnostics`, committed stdout `scripts/t6-4-r2-bluestein-probe-output.txt`, 131 lines, exit 0) re-measures the three counterexamples and exports their actual binary64 input bit patterns; a model overrun is a reported measurement, never a gate failure, and an execution failure is reported distinctly. No bound is claimed from the padded internal length. |
| F107 | Numerical-reference corrections (deviation wording, exported inputs, evaluation labelling, stage count 32, finiteness derivation) | **Closed** at T6.4-R2 in `scripts/t6-4-scientific-reference.py`; committed output regenerated at 290 lines, exit 0 |
| F108 | Administrative corrections (finding dispositions, artefact line counts, allocation window, hosted evidence, accepted limitation, acceptance wording) | **Closed** at T6.4-R2 across `T6-CLOSURE.md`, `T6.4-VALIDATION.md`, `T6-NUMERICAL-SPEC.md`, `T6-TEST-PLAN.md`, `T6-FOURIER-CONTRACTS.md`, `T6.3.0-NUMERICAL-REFINEMENT.md`, `docs/ROADMAP.md`, `ADR-T6-001` and `migration-log.md |

## 3. Supported capabilities

The accepted T6 public surface, all of it exercised by the 990-test Release gate
and by the independent scientific scenarios of T6.4:

* **Complex transforms** — `FourierTransforms.FourierTransform.Forward` and
  `.Inverse` over `ReadOnlySpan<System.Numerics.Complex>` with the four
  `FourierNormalization` modes (`None`, `Backward`, `Forward`,
  `Orthonormal`), radix-2 for power-of-two lengths and Bluestein otherwise,
  publishing an immutable `FourierTransformResult` with backend path, internal
  transform length, provenance and warnings.
* **Real-input forward transform** — `FourierTransform.ForwardReal` over
  `ReadOnlySpan<double>`, bitwise equal to `Forward` on the zero-imaginary
  expansion, no half-spectrum storage format and no second numerical engine.
* **Real reconstruction** — `FourierTransforms.FourierRealReconstructor.Reconstruct`
  over the full complex spectrum with the accepted explicit conjugate-symmetry
  validation (`rho <= tau`, four-component scale, checked-add tolerance, DC and
  Nyquist checked individually, `floor(N/2) + 1` comparisons in ascending bin
  order), publishing `ImmutableArray<double>` plus `MaxSymmetryResidual` in input
  units and `MaxOutputImaginaryResidual` in normalized inverse-output units. Input
  is never repaired and unacceptable imaginary content is never discarded.
* **Frequency coordinates** — `FourierTransforms.FourierFrequencyUtility.ResolveFrequencyAxis`
  with `FrequencyResolution = 1 / (N · ΔT)`, signed index range
  `-floor(N/2) … floor((N - 1)/2)` (the negative Nyquist is included and the positive Nyquist
  excluded, so the signed interval is `[-1/2, +1/2)` in cycles per sample for even lengths and
  `[-(N - 1)/(2N), +(N - 1)/(2N)]` for odd lengths), normalization-independent coordinates.
* **Coefficient shifting** — `FourierTransforms.FourierShift.Shift` and
  `.InverseShift` with direction-specific offsets: `Shift` applies the source-index offset
  `ceil(N/2) = (N + 1) / 2` and `InverseShift` applies `floor(N/2) = N - ceil(N/2)`, each published
  as the offset that direction actually applied; the two are a bitwise bijection and compose to the
  identity, positions move and coordinates do not.
* **Composition** — callers may compose forward, shift, inverse and reconstruction
  freely; the accepted round-trip model with `beta = IdealRoundTripFactor(...)`
  bounds the composed error. No mandatory analysis pipeline is provided or implied.
* **Resource and execution contracts** — preflight-before-execution with the
  accepted work and memory rows, checked arithmetic, `NumericContext` iteration,
  memory and wall-clock budgets, cancellation precedence over the deadline, the
  `elapsed == deadline` boundary, and the accepted checkpoint inventory.
* **Provider isolation** — a private isolated managed provider instance; the
  process-global `FourierTransformControl` is never touched, and the discriminating
  provider test proves the real surface never falls back to the complex entry
  points or the global provider.
* **Determinism promise** — same-operation bitwise determinism within one process
  and dependency version; no cross-platform bitwise claim is made.

## 4. Deliberately deferred capabilities

These are **not** part of T6 and were not added by any T6 round:

* Half-spectrum / packed real storage formats and any real-input storage
  optimization (`ForwardReal` deliberately reuses the full complex working buffer).
* An exact-rational or arbitrary-precision conjugate-symmetry test; the accepted
  computed binary64 contract is used, with the exact-mathematics divergence classes
  documented and fixture-tested instead (F28, F95, F100).
* Multi-dimensional, tensor or multi-channel transforms.
* Online / streaming / chunked transforms and any incremental FFT.
* A mandatory analysis pipeline, a fitting layer, or automatic frequency-axis
  interpretation of a caller's spectrum.
* Bluestein length growth beyond the accepted `m = CeilingToPowerOfTwo(2N - 1)` and
  beyond `N ≤ 2^29`.
* Any change to `NumericContext`, `NumericBudget`, the T1 harmonic-fit code, or the
  T2.6 accepted implementation and test literals.
* Package publication, release tags, new dependencies, package version changes and
  serialization format changes.
* Wavelets, adaptive oscillators, coupled systems and symbolic regression (repository
  deferred list).

## 5. Accepted numerical policy (unchanged by T6.4)

`u = 2^-53`, `L(N) = CeilingLog2(m + 1) + (m != N ? 1 : 0)`, `M` the maximum
complex modulus, `|alpha|` the published scale factor:

| Quantity | Bound | Constant |
| --- | --- | --- |
| Per-element forward/inverse | `C1 · u · L · |alpha| · N · M` | `C1 = 64` |
| Round trip (per element, normwise) | `C2 · u · L · |beta| · sqrt(N) · M` | `C2 = 128` |
| Parseval (relative) | `C3 · u · L` | `C3 = 256` |
| Relative reconstruction | `C4 · u · L` | `C4 = 256` |
| Conjugate-symmetry residual | `2 · C1 · u · L · |alpha| · N · M` | — |
| Output imaginary residual `E_imag` | `((C1 · u) · L) · (|alpha_i| · N) · M` | — |

Known limitation, stated rather than worked around: the accepted absolute
single-transform bound is a function of `N`, whereas the Bluestein chirp
convolution's error tracks the padded internal length `m`. A unit-modulus sinusoid
at `N = 1023` or `N = 4095` therefore sits outside the accepted model (measured
ratios 1.49191 and 1.1346 against `C1·u·L·|alpha|·N·M`). The same residuals sit inside
the identical model evaluated at `m` (ratios 0.745 and 0.567), and the independent
reference separates the input-generation part of the divergence at at most `5.02e-13`,
so the overruns are backend error, not input-generation or reference error. Closed-form
fixtures stay in the accepted short-length family; no bound was widened and no tolerance
was retuned.

T6.4-R2 re-measured those counterexamples reproducibly with the non-gating diagnostic
probe (`scripts/t6-4-r2-bluestein-probe-output.txt`, 131 lines, exit 0): measured ratios
1.4919119858635983, 1.134597268437627 and 1.1346032381440292, with informational
controls at `f = 1` inside the model (0.39513937624923007 and 0.6592701181114063). The
limitation is **accepted by the architect, with further improvement of the backend
accuracy deferred**; the `m`-substituted figures (0.807 with `L(m)` and 0.745 with `L(N)`
at `N = 1023`; 0.608 and 0.567 at `N = 4095`) are diagnostic observations only and
establish **no** numerical bound for the chirp construction. Nothing in this round
implies a universally proven FFT error bound: the accepted model bounds a transform of
length `N`, and the maximum stage count over the admissible lengths is 32, attained at
`N = 2^29 - 1` with `m = 2^30`.

## 6. Evidence committed by T6.4

* `TensorSpace/scripts/t6-4-scientific-reference.py` and its committed raw output
  `t6-4-scientific-reference-output.txt` (**290 lines**, exit 0) — an independent
  oracle deriving every target from the defining DFT sums, closed-form
  derivations and exact rational Parseval, never from production. It now states the
  stage count as `ceil(log2(m + 1))` plus the Bluestein stage with literal
  self-checks (including the allocation-free maximum-stage check `N = 2^29 - 1`,
  `m = 2^30`, `L = 32`), separates analytically exact zeros from arbitrary-precision
  evaluation artefacts, rebuilds the Bluestein fixtures from the binary64 bit patterns
  exported by the probe, and labels every printed figure as an exact statement, an
  arbitrary-precision evaluation or a measurement. The 266-line figure recorded at the
  T6.4 and T6.4-R1 heads is the historical artefact size at those heads.
* `TensorSpace/samples/TensorSpace.Fourier.NumericalDiagnostics/` and its committed raw
  output `t6-4-r2-bluestein-probe-output.txt` (**131 lines**, exit 0) — the T6.4-R2
  non-gating numerical diagnostic probe: per counterexample the transform length, internal
  length, stage count, input magnitude, worst coefficient index, expected and actual
  coefficients, absolute error, the original predeclared threshold, the error-to-threshold
  ratio and the verdict, plus the actual binary64 input component bit patterns and a
  wrapping 64-bit checksum. Execution failure is reported distinctly from a numerical-model
  overrun; a known overrun is a measurement and leaves the exit status 0. The project is a
  non-test executable registered in the solution and contributes no test count.
* `TensorSpace/samples/TensorSpace.Fourier.Benchmarks/` and its committed raw
  output `t6-4-fourier-benchmark-output.txt` (194 lines, exit 0, zero `rejected`
  rows) — Release-mode elapsed-time and calling-thread managed-allocation evidence
  (`GC.GetAllocatedBytesForCurrentThread()`, whose counted scope is the calling thread
  only) on both backend paths, reporting the accepted operation-specific work and
  memory estimates for complex transforms, real forward, reconstruction, shift and the
  frequency axis beside the measurements. The symmetry-path section is corroborating
  evidence for F99, not an independent proof of zero allocations.
* 16 new facts: `FourierScientificIntegrationTests.cs` (8) and
  `FourierRealSurfaceHardeningTests.cs` (8), taking `TensorSpace.SignalProcessing`
  from 916 to 932 and the expected total from 974 to **990**.

## 7. Final acceptance request

* **T6.4 implementation head:** `3fca4825cc38ac6c95da33c162f9c1bdab8b86df`, pushed to `main` from the
  independently verified T6.3-R1 closure head `8d778e5fad12ffa947f43eb584845edc355feedb`.
* **T6.4-R1 baseline (accepted):** `73f9c11bc368530c42ff54f202a8bf90a280e502`, the documentation-only
  SHA-record head that follows the T6.4 implementation head.
* **Independently verified hosted evidence for this round.** Workflow **#129** is the `TensorSpace CI`
  matrix triggered by the T6.4 implementation-head push of `3fca4825cc38ac6c95da33c162f9c1bdab8b86df`,
  and workflow **#130** is the matrix triggered by the SHA-record head `73f9c11bc368530c42ff54f202a8bf90a280e502`:
  run ID `50523482525`, Windows job `155893785991` and Ubuntu job `155893785657`, both `success`. Each
  platform reported `0 Warning(s) / 0 Error(s)` in the Release build, **990/990** tests (Core 34,
  `TensorSpace.SignalProcessing` 932, `TensorSpace.Serialization.Json` 24) with zero failures, zero skips,
  the three `1.0.0` production packages packed, and the scientific smoothing consumer and the isolated
  external NuGet package-only consumer both passing. The run and job identifiers of workflow **#129**
  were not supplied to this session and are not invented here; the independent reviewer's record of
  #129 at `3fca4825cc38ac6c95da33c162f9c1bdab8b86df` is the authority for that head.
* **T6.4-R1 implementation head:** `a4d663d2ecf011c0f6f8a606bf3ee0c721acbb7d`, pushed to `main`
  directly from the accepted T6.4-R1 baseline `73f9c11bc368530c42ff54f202a8bf90a280e502`. The
  documentation-only SHA-record commit that follows is the T6.4-R1 closure head.
* **T6.4-R1 reviewed head (independently reviewed, not yet accepted as final):** `b7a99846d9a56bd0b96f8219a16845ff08ad6346`,
  verified by hosted workflow **#131**: run ID `50556792767`, Windows job `155997921583`, Ubuntu job
  `155997921184`, both `success`, each reporting `0 Warning(s) / 0 Error(s)` in the Release build,
  **990/990** tests (Core 34, `TensorSpace.SignalProcessing` 932, `TensorSpace.Serialization.Json` 24)
  with zero failures, zero skips and zero skipped tests, the three `1.0.0` production packages packed,
  and both consumer validations passing.
* **T6.4-R2 commit chain (all pushed to `main` from the reviewed T6.4-R1 head
  `b7a99846d9a56bd0b96f8219a16845ff08ad6346`):** implementation head
  `230a9a5ccc2b07998c08b8ecc63ae4e82b3148ea` (the F106 probe project and its committed raw stdout, the
  F107 reference corrections and regenerated output, the F108 documentation reconciliation), then the
  documentation-only records `bb0073bd237b5e07dd5ddda05e2e262061a6aa08` and
  `74e43c9c0e5a02bdae4f608d9b634d575b3ff34d`, then the documentation-only **T6.4-R2 closure head**, which
  is the head of `main` at which the hosted `TensorSpace CI` Windows and Ubuntu matrix runs. None of the
  documentation-only commits changes source, test, script, dependency, package version or serialization
  surface; the hosted run and job identifiers are supplied by the hosted run and are not invented here.
* The independent **final T6 acceptance** review is requested against the exact SHAs of the T6.4
  implementation head, the accepted T6.4-R1 baseline, the T6.4-R1 implementation head, the reviewed
  T6.4-R1 head `b7a99846d9a56bd0b96f8219a16845ff08ad6346` and the T6.4-R2 heads. Acceptance of T6 means
  acceptance of the accepted numerical model **including the accepted Bluestein accuracy limitation**:
  no milestone-acceptance wording here implies a universally proven FFT error bound, since the accepted
  model bounds a transform of length `N` while the Bluestein chirp convolution tracks `m` and no bound is
  claimed for the chirp construction.
* **T6.4-R2 closure head:** `650b83d5871809ae22aa2937927d84808ad3bc41`, the documentation-only head of `main`
  reached after the implementation head `230a9a5ccc2b07998c08b8ecc63ae4e82b3148ea` and the two documentation-only
  records `bb0073bd237b5e07dd5ddda05e2e262061a6aa08` and `74e43c9c0e5a02bdae4f608d9b634d575b3ff34d`, and the head
  at which the hosted `TensorSpace CI` Windows and Ubuntu matrix ran for the final review.
* T6.4-R2 is the last T6 round: no successor milestone is authorized or begun, no package was published and no
  release tag was made. The final independent acceptance is recorded in section 8.

## 8. Final independent acceptance record

* **Status:** **ACCEPTED AND CLOSED** (2026-12-19). The independent final T6 architectural acceptance was
  granted against the accepted head `650b83d5871809ae22aa2937927d84808ad3bc41`, the T6.4-R2 closure head, whose
  implementation head is `230a9a5ccc2b07998c08b8ecc63ae4e82b3148ea`. No T6.4-R3 is required.
* **Hosted gate at the accepted head.** `TensorSpace CI` workflow **#134**, run ID `50584090381`, Windows job
  `156083393641` and Ubuntu job `156083393842`, both `success`. Each platform reported `0 Warning(s) / 0 Error(s)`
  in the Release build of `TensorSpace/TensorSpace.slnx`, **990/990** tests (Core 34, `TensorSpace.SignalProcessing`
  932, `TensorSpace.Serialization.Json` 24) with zero failures and zero skips, all three `1.0.0` NuGet packages
  created, and both the scientific smoothing consumer and the isolated external NuGet package-only consumer passing.
* **Accepted findings.** The F102-F108 dispositions in section 2 and in `T6.4-VALIDATION.md` §11/§12 are accepted,
  and the F106 Bluestein accuracy limitation is **accepted with further improvement deferred**. The accepted
  accuracy statement remains exactly as accepted: the per-element bound `C1*u*L(N)*|alpha|*N*M` bounds a transform
  of length `N`, the Bluestein chirp convolution's observed error tracks the padded internal length `m`, and no
  bound is claimed for the chirp construction. Nothing in the accepted record asserts a universally proven FFT
  error bound, a proven bound obtained by substituting `m` into the same algebraic expression, or correctly rounded
  exact results.
* **What acceptance does and does not authorize.** It closes T6 and freezes the accepted production implementation
  of T6.0-T6.3-R1 plus the T6.4/T6.4-R1/T6.4-R2 evidence and documentation. It authorizes documentation-only updates
  that record the acceptance. It does not authorize a production-source change, a public API change, a numerical
  contract or tolerance change, a dependency or package-version change, a serialization change, a `NumericContext`
  or `NumericBudget` change, package publication, a release tag, a T2.6 reopening, an Aetherion or DataBench change,
  or any successor milestone; any such work requires new authorization.
