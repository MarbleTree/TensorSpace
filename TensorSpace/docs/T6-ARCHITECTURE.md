# T6 General-Purpose Fourier API — Architecture

**Current status:** T6.0-R2 design refinement; **T6.1 is independently accepted and closed**; **T6.2 (frequency-bin and shift utilities) is implemented, has undergone independent implementation review with findings F42–F48 resolved as T6.2-R1, and its final-closure obligations F49–F50 are resolved and awaiting independent acceptance**. T6.3 (real-input convenience and reconstruction) remains a design proposal and is not implemented.

**Accepted baseline for T6.0-R2:** `d4d84a195bc415e8ec0d87155f36f368efe69632`. T0–T5 are independently accepted and closed and are not reopened by this design. The baseline carries 588 passing Release regression tests on Windows and Ubuntu, three production packages at version `1.0.0` / `net10.0`, an unchanged dependency graph, and validated scientific and isolated package-only external consumers. Earlier baselines in this design set: T6.0 `499e2dff34637386bdea82663d0871fe08fe6392`, T6.0-R1 `689c9a1257f8d29a86c92a114a55e34e71fc938f`, T6.1 implementation `e193613999024015c088989c3e7e089c84dead68`.

---

## 1. Purpose and boundary

T6 introduces a **general-purpose discrete Fourier transform capability**: full complex forward and inverse transforms with explicit, selectable normalization, plus pure frequency-bin utilities.

The capability is **application-neutral**. It performs arithmetic on finite numeric sequences and reports what it did. It does not:

- select frequency components, rank harmonics, or choose a basis;
- interpret frequencies physically, financially, or otherwise;
- window, pad, trim, detrend, smooth, interpolate, or resample;
- convert between units of time;
- assume a sampling interval, a unit, or that the input came from a `SampledSeries`.

Aetherion FD5 is a motivating downstream use case only. It is not a dependency, not a constraint, and is not modified by T6.0.

TensorSpace continues to expose **independent, optionally composable capabilities**. No pipeline framework, registry, plugin contract, umbrella API, or analysis methodology is introduced.

## 2. Relationship to the existing T1 spectral capability

T1's `TensorSpace.SignalProcessing.Spectral` namespace is a **domain-shaped spectral estimator**, not a Fourier engine. It is retained unchanged and is not re-expressed in terms of T6.

| Concern | Existing T1 (`Spectral`) | Proposed T6 (`Fourier`) |
|---|---|---|
| Input | `SampledSeries` + `WindowDefinition` (or `WindowApplicationResult`) | Plain finite numeric sequences; no axis, no window, no units |
| Output shape | One-sided half-spectrum, `binCount = N/2 + 1` | **Full** `N`-point complex sequence |
| Normalization | Unnormalized forward only (`DftScalingConvention.UnnormalizedForward`) | Four explicit modes, reported in the result |
| Derived quantities | Amplitude, power spectral density, frequency coordinates | None. Frequency coordinates are a separate utility |
| Window metadata | `WindowDefinition` carried into the result | Absent |
| Error-code prefix | `spectral.*` | `fourier.*` |
| Namespace | `TensorSpace.SignalProcessing.Spectral` | `TensorSpace.SignalProcessing.FourierTransforms` (F30 rename) |

**Compatibility rule:** T6 must not change `SpectrumResult`, `SpectrumBin`, `DftScalingConvention`, `SpectralFrequencyResolution`, `SpectralEstimator`, `SpectralPeakDetector`, any `spectral.*` code, or any T5 spectral-description contract. `SpectralPeakDetector` re-derives `FrequencyResolution` from `SpectrumResult` metadata and therefore constrains nothing in T6, but it is a regression guard: T6 changes must leave 588 tests green.

## 3. Existing components reused (no new dependency, no new assembly)

All T6 production contracts live inside the existing `TensorSpace.SignalProcessing` assembly, which already depends on `MathNet.Numerics` 5.0.0. No new production package, project, or dependency is authorized during T6.

| Need | Existing component | Consequence for T6 |
|---|---|---|
| Result, warnings, failures | Core `NumericResult<T>`, `NumericWarning` | Every T6 operation returns `NumericResult<…>`; stable `fourier.*` codes |
| Execution, tolerances, budget, cancellation | Core `NumericContext`, `NumericBudget` | Reused unchanged; tolerances drive symmetry/round-trip validation, budget drives preflight |
| Algorithm identity/metadata | Core `AlgorithmDescriptor` | One stable descriptor per T6 operation |
| Capability classification | Core `AlgorithmCapability` | `Transform` for transforms; `Utility` for frequency-bin utilities. No enum change needed |
| FFT backend | `MathNet.Numerics` managed Fourier transforms | Reused **through a private provider instance**, never through the process-global selection or the `Fourier.*` static entry points; see §4.2. No new FFT implementation is proposed |
| Complex element type | `System.Numerics.Complex` | Used directly; already imported by `SpectralEstimator` |
| Immutable collections | `ImmutableArray<T>` / builders / `MoveToImmutable` | Established publication pattern |
| Uniform-axis + unit conventions | Core `SampledSeries`/`TimeAxis` (`TryGetUniformSampleInterval`) | Only the frequency-axis utility borrows the *concept* of an explicit interval + unit; it does not require `SampledSeries` |

## 4. Backend findings — verified from source, not assumed

These facts were established by reading the actual `MathNet.Numerics` 5.0.0 sources shipped as the dependency (and the upstream `mathnet/mathnet-numerics` sources for the same release), plus the existing call site in `SpectralEstimator.cs`. They are the basis for every numerical, resource, and execution contract proposed below.

### 4.1 The existing call site

`SpectralEstimator.EstimateCore` performs exactly one backend call:

```csharp
Fourier.Forward(transform, FourierOptions.NoScaling);
```

with `transform` a freshly allocated `Complex[sampleCount]` whose imaginary parts are zero. `NoScaling` means the vendor returns the **raw, unnormalized** transform. Combined with the vendor's forward sign convention (see 4.3), this is exactly the T1 documented convention `X[k] = Σ x[n] exp(-i 2π k n / N)`. T1's work estimate is `N * (⌈log₂ N⌉ + 3)` and its memory estimate is `16·N + 64·binCount + 512` bytes.

### 4.2 Provider selection is process-global — and T6 must not touch it (F01)

`MathNet.Numerics.Providers.FourierTransformControl` holds a **static, lazily initialized** provider under a static lock. `UseDefault()` reads the process environment variable `MathNetNumericsFFTProvider`; absent that variable it calls `UseBest()`, which attempts a native MKL provider probe and falls back to `UseManaged()`. `UseManaged()`, `UseNativeMKL()` and `TryUse()` are public mutators of that same global.

**Rejected (F01):** the first draft's decision D-1 — "the package initialization path calls `FourierTransformControl.UseManaged()` exactly once". That mutates process-global state owned by the host application, changes the backend of any other library in the process (including the accepted T1 path), and makes T6's behavior order-dependent. It is not adopted in any form.

**Adopted instead (D-1, revised):** T6 holds its **own** `ManagedFourierTransformProvider` instance and calls its instance methods directly. Verified against the installed dependency and the upstream source pinned at tag `v5.0.0`:

- `ManagedFourierTransformProvider` is a **public** `sealed partial class` implementing `IFourierTransformProvider`, and the class exposes `public static ManagedFourierTransformProvider Instance { get; } = new ManagedFourierTransformProvider();` — so the type is publicly constructible: `new ManagedFourierTransformProvider()` compiles against the installed 5.0.0 package (compile probe, 0 errors / 0 warnings). A run probe against the installed package confirmed that two privately constructed objects are **not** `==` to each other and neither is `==` to `Instance`, while all report `ToString() == "Managed"` (F24).
- `Forward(Complex[] samples, FourierTransformScaling scaling)` and `Backward(Complex[] samples, FourierTransformScaling scaling)` are **public** instance methods; `FourierTransformScaling` is a public nameable enum with `NoScaling`, `SymmetricScaling`, `ForwardScaling`, `BackwardScaling`, so **explicit no-scaling semantics** are reachable without the `FourierOptions` flag layer.
- `IsAvailable()` returns `true` unconditionally; `InitializeVerify()` and `FreeResources()` are empty, so the instance has **no initialization requirement and no lifetime resource** — it is a stateless dispatcher object.

Consequences that must be documented, not hidden:

1. **Backend identity is not pinned by the current code, and cannot be pinned without touching global state.** On a host where an MKL Fourier provider is present and enabled, the accepted T1 path would silently use it. That is a reproducibility risk for the accepted baseline, not only a T6 risk, and it is recorded as a pre-existing T1 limitation (F15) — T1 is not modified.
2. **Design decision D-1 (revised, F24):** T6 is isolated from the global by construction. Each operation acquires a **privately constructed** instance (`new ManagedFourierTransformProvider()`); it never reads `FourierTransformControl.Provider` and never calls any `FourierTransformControl` mutator. The realized backend is reported in result metadata through the single canonical `FourierBackendProvenance` type (F12). If the instance reports unavailable, the operation fails with `fourier.backend_unavailable` — there is **no silent fallback** to the global. Isolation is **structural rather than identity-based**: the class carries no mutable instance state (its transform methods delegate to `static` methods and `InitializeVerify()`/`FreeResources()` are empty by source), so a private instance and the vendor singleton compute the same values and neither consults the provider global. Using `Instance` directly would also bypass global provider selection and would be acceptable on that ground; T6 prefers a private instance so the object is operation-owned. **No claim is made that a private instance is a different implementation from the singleton** (F24).
3. **Residual global dependency (documented, not eliminated):** the managed radix-2 parallel path (`N ≥ 1024`) and the Bluestein path run through `MathNet.Numerics.Threading.CommonParallel`, which uses a process-global parallel context. That affects scheduling and timing, not values; the probe measured identical results for a private instance and the global managed provider for every tested length. It is stated as a limitation, not as a guarantee of isolation from thread-pool contention.

### 4.3 Sign and scaling semantics (MathNet.Numerics 5.0.0, C# source pinned at tag `v5.0.0` — F11)

The Fourier sources in the shipped dependency are **C#**, under `src/Numerics/IntegralTransforms/` in the `mathnet/mathnet-numerics` tree at tag `v5.0.0` (there is no `src/main` layout at that tag). The first draft's statement that these sources were Dart/transpiled was inaccurate and is removed; exact pinned URLs are listed in `T6-IMPLEMENTATION-PLAN.md` §9.

`FourierOptions` is a `[Flags]` enum: `InverseExponent = 0x01`, `AsymmetricScaling = 0x02`, `NoScaling = 0x04`, `Default = 0`, `Matlab = AsymmetricScaling`, `NumericalRecipes = InverseExponent | NoScaling`. There is **no** `DivideByN` or `DivideBySqrtN` member. The provider-level enum is `FourierTransformScaling { NoScaling, SymmetricScaling, ForwardScaling, BackwardScaling }`, and T6 uses that level directly (F01) rather than the `FourierOptions` layer.

The managed provider's radix-2 butterfly uses twiddle exponent `exponentSign · k · π / levelSize` with `exponentSign = -1` for `Forward` and `+1` for `Inverse`. Therefore:

- `Fourier.Forward(a, FourierOptions.NoScaling)` ⇒ raw `X[k] = Σ x[n] exp(-i 2π k n / N)` — **negative exponent, unscaled**.
- `Fourier.Inverse(a, FourierOptions.NoScaling)` ⇒ raw `Y[n] = Σ X[k] exp(+i 2π k n / N)` — **positive exponent, unscaled** (no `1/N`).

Scaling matrix actually reachable through the vendor flags (verified against the `Forward`/`Inverse` switches):

| Options | `Forward` → provider call | `Inverse` → provider call |
|---|---|---|
| `Default` (0) | `Forward`, `SymmetricScaling` (×1/√N) | `Backward`, `SymmetricScaling` (×1/√N) |
| `NoScaling` (0x04) | `Forward`, no scaling | `Backward`, no scaling |
| `AsymmetricScaling` (0x02) | `Forward`, no scaling | `Backward`, `BackwardScaling` (×1/N) |
| `InverseExponent` (0x01) | `Backward`, `SymmetricScaling` | `Forward`, `SymmetricScaling` |
| `InverseExponent \| NoScaling` (0x05) | `Backward`, no scaling | `Forward`, no scaling |
| `InverseExponent \| AsymmetricScaling` (0x03) | `Backward`, no scaling | `Forward`, `ForwardScaling` (×1/N) |

**Critical trap 1:** `Fourier.Forward(a)` with no options argument applies `SymmetricScaling` (×1/√N), not identity. Any T6 code that omits the options argument silently changes the normalization.

**Critical trap 2:** no option combination yields a **negative-exponent forward transform scaled by 1/N**. The requested "Forward" normalization (forward 1/N, inverse 1) is **not expressible** through vendor flags.

**Design decision D-2 (revised):** T6 always requests **`FourierTransformScaling.NoScaling`** from the private provider instance and applies the normalization factor **explicitly in TensorSpace**, in a separate, checkpointed pass. Rationale: (a) it is the only way to express all four normalizations; (b) it gives one scaling code path for every mode; (c) the applied factor becomes observable in the result, so Parseval identities can be asserted independently; (d) it removes dependence on the vendor's scaling-flag semantics, which are asymmetric and easy to misuse.

### 4.4 Length dispatch and arbitrary N

The managed provider dispatches on length:

- **`N` a power of two** → `Radix2Forward` / `Radix2Inverse`. Serial for `N < 1024`; `CommonParallel.For` (chunk 64) for `N ≥ 1024`.
- **`N` not a power of two** → `BluesteinForward` / `BluesteinInverse`, implemented as `BluesteinConvolutionParallel` with `m = CeilingToPowerOfTwo(2N − 1)`: allocate `sequence[N]`, `a[m]`, `b[m]`; build a chirp sequence using `exp(iπk²/N)`; run two length-`m` radix-2 forwards, a pointwise multiply, and one length-`m` radix-2 inverse; combine as `samples[i] = (1/m) · conj(sequence[i]) · a[i]`. `BluesteinSequenceLengthThreshold = 46341` selects an overflow-safe index form for `k²`. `BluesteinInverse` swaps real/imaginary before and after the same convolution (conjugation trick).

Consequences:

1. **Arbitrary lengths are supported** — odd, prime, and non-power-of-two composite — but through Bluestein, not a mixed-radix Cooley–Tukey. `N = 1` is a power of two and takes the radix-2 path with zero butterfly stages, i.e. the identity transform.
2. **Non-power-of-two transforms allocate `N + 2m` complex values** (16 bytes each) and perform **three** length-`m` transforms. The existing T1 memory estimate does not account for this; it under-reserves for non-power-of-two `N`. This is a documented compatibility risk, not a T6 change to T1.
3. **Bluestein rescales by `1/m` internally** and multiplies by a chirp conjugate, adding rounding error beyond the radix-2 bound. Accuracy for non-power-of-two `N` must be described as backend behavior, never as exact.
4. **Design decision D-3 (revised, F12/F13):** T6 reports the realized backend path (`Radix2` or `Bluestein`), the internal transform length `m`, and the canonical `FourierBackendProvenance` in the result, and carries direction metadata (`FourierDirection`) with distinct descriptors for forward and inverse. **No Bluestein warning is emitted** (approved R1 decision): dispatch is normal result metadata, and a per-result warning would be noise. T6 itself never pads.

### 4.5 The backend is not interruptible and is internally parallel

There are **no cancellation, deadline, or progress hooks anywhere** in the vendor Fourier path. For `N ≥ 1024` or any non-power-of-two `N`, the vendor executes through `MathNet.Numerics.Threading.CommonParallel`, which uses a process-global parallel context and worker threads.

Therefore, and this must be stated rather than worked around:

- **Cancellation latency is bounded only by the whole transform**, not by any checkpoint interval. T6 places checkpoints before and after the backend call only, exactly as T1 does.
- **No bounded cancellation latency inside a single transform may be claimed.** The design says so explicitly.
- Concurrent T6 calls are value-deterministic but share the vendor's global parallel context and provider global; timing, thread scheduling, and `FreeResources()` lifetime are shared state.

### 4.6 The backend mutates its input in place

Every managed path permutes and overwrites the caller's array. T6 therefore always copies the caller's sequence into a fresh `Complex[]` before dispatch, so inputs remain untouched and results are independent arrays. (T1 already does this implicitly by building a fresh array.)

### 4.7 Real-input convenience APIs are not used

The vendor offers `Forward(double[] real, double[] imaginary, options)` and `ForwardReal(double[] data, int n, options)`. `ForwardReal` requires an even `n + 2` (or odd `n + 1`) padded layout and throws `NotSupportedException` for `InverseExponent`. **Design decision D-4:** T6 does not use either real-input vendor overload. Real inputs are expanded into `Complex[]` by TensorSpace, so all lengths behave uniformly and the padding quirk cannot leak into the contract.

## 5. Namespace and operation families

Proposed namespace (sibling of `Spectral`, `Windows`, `Preprocessing`, `Analysis`, `Harmonic*`):

```
TensorSpace.SignalProcessing.FourierTransforms
```

**F30 rename.** The T6.0 draft name `TensorSpace.SignalProcessing.Fourier` is not implementable without editing T1: a nested namespace member called `Fourier` shadows MathNet's `Fourier` class at `SpectralEstimator.cs` line 162 (`Fourier.Forward(transform, FourierOptions.NoScaling)`), which then fails with `error CS0234`. The rename is the smallest change that satisfies the accepted requirement of an independent sibling namespace while leaving T1 byte-for-byte unchanged.

Operation families:

1. **Complex forward transform** — full `N`-point output, explicit normalization.
2. **Complex inverse transform** — full `N`-point output, explicit normalization.
3. **Real-input forward convenience** — real sequence in, full complex sequence out.
4. **Real reconstruction convenience** — full complex sequence in, real sequence out, with explicit conjugate-symmetry validation. This is a separate operation, not an overload of the inverse transform, because it carries an extra mathematical precondition that the general inverse does not.
5. **Frequency-bin utilities** — pure index arithmetic: signed bin coordinate, DC and Nyquist identification, conjugate partner index.
6. **Frequency-axis utility** — physical frequency coordinates, requiring explicit sampling interval and unit.
7. **FFT shift and inverse FFT shift** — exact index permutations.

Explicitly **out of scope** for the Fourier engine: frequency-component selection, harmonic ranking, financial interpretation, windowing, padding, smoothing, detrending, chirp/filter construction, Bluestein internals, and any mixed-radix reimplementation.

## 6. Immutability and result ownership

- Inputs are never retained, mutated, or aliased into the result. The operation owns its copy.
- Outputs are `ImmutableArray<System.Numerics.Complex>` published with the established builder + `MoveToImmutable` transfer.
- Result types are `sealed class` with get-only properties, matching `SpectrumResult`; small value types are `readonly record struct`, matching `SpectrumBin`.
- Options are concrete value types (`FourierNormalization` enum), never bit flags or free-form masks.
- **Construction accessibility (F33, T6.1-R1; F39, T6.1 closure):** the result types and every consumer-facing property remain `public` and immutable, but the **constructors** of `FourierTransformResult` and `FourierBackendProvenance` are `internal`, so callers cannot assemble an inconsistent result. The constructor reuses `FourierTransformPlan.Create(length)` to re-derive eligibility, backend path and internal transform length, validates the complete algorithm-descriptor metadata, and performs O(1) invariant checks only; the O(N) finiteness guarantee comes from the existing production output-validation pass, not from a duplicated pass.
- **Single internal planning helper (F36, T6.1-R1):** length eligibility, backend-path selection, internal transform length, work estimate and memory estimate live in one allocation-free `FourierTransformPlan.Create(length)` inside the package, consumed by the production operation and tested directly. There is no public planning API and no second copy of the arithmetic.
- **Provider ownership (F37, T6.1-R1):** the private managed provider instance is **service-owned** (constructed once per `FourierTransform` service and reused), while the working buffer is **operation-owned** (a fresh private copy per call). Nothing is shared between concurrent operations except the stateless provider object.

## 7. Thread safety and determinism promise (F10)

- Operations are stateless and safe for concurrent invocation given caller-owned inputs; the engine snapshots its input before arithmetic.
- Determinism is promised only for a **fixed runtime, the same pinned provider implementation, identical input, and identical options**: identical ordering, identical failure classification, and bitwise-identical output **on that platform and runtime**.
- **No cross-platform, cross-runtime, cross-compiler, or cross-provider bitwise equality is promised anywhere in this design set.** The earlier claim that bitwise stability held "cross-platform" is removed; it contradicted this section and §10 of `T6-NUMERICAL-SPEC.md`.
- Global vendor state is now only the parallel context (§4.5): the Fourier provider global is never read or written (I-17 in `T6-FOURIER-CONTRACTS.md`).

## 8. Decision register Q-1 … Q-14 (F09: complete, with R1 resolutions)

These are the decisions this design set records. The "R1 resolution" column is the decision as adopted by T6.0-R1 after independent review; the "Why it matters" column is unchanged from T6.0.

| ID | Question | Proposed answer (T6.0) | Why it matters | R1 resolution |
|---|---|---|---|---|
| **Q-1** | Should the vendor Fourier provider be pinned globally at package initialization, and may that pinning touch the accepted T1 path? | Pin for T6 via an idempotent initialization; leave T1 unchanged and document the residual risk | Unpinned provider selection makes accepted T1 results host-dependent where a native MKL Fourier provider exists | **Rejected global pinning.** T6 uses a private `ManagedFourierTransformProvider` instance (F01); T1 is untouched and its residual exposure is recorded as a pre-existing T1 limitation (F15) |
| **Q-2** | Is `System.Numerics.Complex` acceptable as the public element type, or should T6 expose a `double` real/imaginary pair record? | `System.Numerics.Complex` | It is already the accepted element type in the T1 FFT path; a pair record adds a second representation with no benefit | **Adopted as proposed** (approved R1 decision) |
| **Q-3** | Should the real-reconstruction convenience be a separate operation or an option on inverse? | Separate operation with its own error code | The conjugate-symmetry precondition is a distinct mathematical contract; an option would hide a failure mode inside a general operation | **Adopted as proposed**, with the F06 residual contract |
| **Q-4** | Should `FourierNormalization` be a new enum, or should `DftScalingConvention` be widened? | New enum in `Fourier`; `DftScalingConvention` stays single-valued | Widening an accepted T1 enum changes an accepted contract and its JSON/metadata surface | **Adopted as proposed** (approved R1 decision) |
| **Q-5** | Should T6 expose `SampledSeries` overloads at all? | No in T6.1; the frequency-axis utility takes explicit `sampleInterval` + `unit` only | A general transform is unit-free; forcing `SampledSeries` would make the math API unusable for pure sequences and duplicate T1 | **Adopted as proposed** (approved R1 decision: no mandatory `SampledSeries`) |
| **Q-6** | Is Bluestein-via-MathNet acceptable, or is a mixed-radix implementation required for non-power-of-two `N`? | Accept Bluestein, report the path and `m`, warn on it | A new implementation is a new numerical surface with no evidence it is needed; Bluestein already gives correct arbitrary `N` | **Adopted, warning dropped**: path and `m` are result metadata, not a routine warning (approved R1 decision) |
| **Q-7** | Should the memory estimate for non-power-of-two `N` be the Bluestein formula, or should T6 reject non-power-of-two `N`? | Bluestein formula, accept the length | Rejecting non-power-of-two lengths would make the API less general than the stated requirement | **Adopted**, with `MaxSupportedTransformLength = 2²⁹ = 536_870_912` (corrected from `2^29 + 1` by F18) and `fourier.unsupported_length` above it |
| **Q-8** | Should `Shift`/`InverseShift` be production operations or test-only helpers? | Production operations, `Utility` capability | They are exact, unit-free, and required by any consumer plotting a centered frequency axis; they introduce no interpretation | **Adopted as proposed** (approved R1 decision) |
| **Q-9** | Should round-trip validation be a production operation or test-only? | Test-only | A production round-trip check would imply a methodology the engine must not prescribe | **Adopted as proposed** (approved R1 decision) |
| **Q-10** | Is `NumericContext` a required parameter or defaulted? | Required | Resource-controlled operations must state their budget at the call site; T1 requires it explicitly | **Required** (approved R1 decision); no default argument |
| **Q-11** | May sampling-independent descriptors use the literal `"none"` for `requiredSamplingAssumption`? | Yes, as a literal | `AlgorithmDescriptor` requires a non-blank string | **Adopted** (approved R1 decision); existing descriptor id and schema-version conventions followed |
| **Q-12** | Is the Nyquist signed coordinate `+N/2` or `−N/2` for the full complex transform? | `+N/2` matching T1's one-sided bin | T1's final one-sided bin is `+0.5` cycles/sample | **`−N/2`** (F04): `CyclesPerSample ∈ [−0.5, 0.5)`; T1 preserved through the mapping `\|s(N/2)\| / N = 0.5` |
| **Q-13** | Should normalization underflow to zero be rejected (as T1 rejects window underflow) or accepted? | Accepted and documented | It is a property of the requested normalization, not of a data window | **Accepted with a warning** `fourier.normalization_underflow` and a diagnostic element count (F05) |
| **Q-14** | Should an `Math.ILogB` magnitude preflight reject extreme inputs? | Proposed, not adopted | It duplicates the post-check's protection | **Rejected outright** (F05): it would reject valid requests whose normalized results are representable; no magnitude-based preflight is authorized |

## 9. Compatibility assessment

**Preserved by construction:** three production assemblies and the dependency graph; all existing public APIs; T1 spectral conventions and `DftScalingConvention`; T5 spectral descriptions; JSON schemas (T6 adds none in T6.0); numerical, execution, and resource contracts; the 588-test regression baseline.

**Risks identified:**

1. **Non-power-of-two lengths are currently untested in T1 (confirmed, F15).** The accepted T1 spectral tests exercise only power-of-two `sampleCount` values (`2, 16, 32, 64, 128, 256`, plus `sampleCount = 8` and `2`/`32` in the parameterized cases). T6 will be the first capability to define non-power-of-two behavior; the Bluestein facts in §4.4 must be reflected in `T6-NUMERICAL-SPEC.md` and must not be back-ported into T1 claims. Recorded as a **pre-existing T1 limitation**; T1 is not modified.
2. **Provider global mutation** (§4.2) is shared state that T1 already depends on. T6 no longer mutates or reads it (I-17); the residual T1 exposure stays as recorded in item 1 of §4.2.
3. **Vendor in-place mutation** (§4.6) is a trap for any future caller that reuses an input array.
4. **Vendor default scaling** (§4.3 trap 1) is a trap for any future caller omitting options; T6 avoids the static entry points entirely (F01).
5. **`ForwardReal` padding quirk** (§4.7) is avoided by decision D-4.
6. **Memory under-reservation for Bluestein in T1 (confirmed, F15).** T1's estimate `16·N + 64·binCount + 512` and its work formula `N · (⌈log₂ N⌉ + 3)` do not model `m = CeilingToPowerOfTwo(2N − 1)` temporaries or the three length-`m` transforms. Pre-existing gap; T6 documents it and does not silently fix T1.

## 10. Staging plan (design only; authorization is separate)

| Stage | Scope | Gate |
|---|---|---|
| **T6.0** | This design set, roadmap and migration-log records | Independent architectural and numerical review of the design |
| **T6.0-R1** | Refinement of this design set against findings F01–F15 | Independent review of the refinement before T6.1 is authorized |
| **T6.0-R2** | Targeted numerical and contract refinement against findings F16–F25 | Independent review before T6.1 is authorized |
| **T6.1** | Complex forward and inverse transforms, `FourierNormalization`, result types, backend metadata, budgets, checkpoints | Independent review + hosted Windows/Ubuntu validation |
| **T6.2** | Frequency-bin utilities, frequency-axis utility, `Shift`/`InverseShift` | Independent review + hosted validation |
| **T6.3** | Real-input forward convenience and real reconstruction with symmetry validation | Independent review + hosted validation |
| **T6.4** | Validation, hardening, benchmark record, closure | Independent acceptance |

No stage implicitly authorizes the next. No package publication, release tag, or Aetherion change is authorized by T6.0 or T6.0-R1.

## 11. Documents in this design set

- `T6-ARCHITECTURE.md` (this file) — boundaries, reuse, backend findings, staging, decision register.
- `T6-FOURIER-CONTRACTS.md` — proposed public signatures, types, enums, error and warning codes, invariants.
- `T6-NUMERICAL-SPEC.md` — mathematical conventions, derivations, error model, tolerances, Parseval identities, symmetry, ordering, overflow/underflow, backend behavior.
- `T6-IMPLEMENTATION-PLAN.md` — ordered implementation steps, resource formulas, checkpoint placement, file layout, backend provenance.
- `T6-TEST-PLAN.md` — independent reference strategy and fixture catalogue.
- `T6.0-REVIEW-REFINEMENT.md` — F01–F15 traceability table (§2) and F16–F25 traceability table (§9), resolutions, evidence, remaining limitations.
- `docs/ADR/ADR-T6-001-general-purpose-fourier-api.md` — decision record.

## 12. T6.2 implementation record (actual, at `046f748fc2e22958239768aa24bfa62560e408fd`)

The T6.2 staging row is implemented as five public types plus one internal descriptor holder, all inside `TensorSpace.SignalProcessing.FourierTransforms` and all in the existing `TensorSpace/src/TensorSpace.SignalProcessing/Fourier/` folder:

| Type | Boundary role |
|---|---|
| `FourierBinCoordinate` | immutable value returned by the utility; carries no length, so a coordinate cannot be paired with the wrong axis |
| `FourierFrequencyUtility` | the stateless service surface: total O(1) coordinate/partner/shift-position accessors plus the one context-aware operation |
| `FourierFrequencyAxis` | immutable result; the internal constructor is the single place that validates coordinate-count and signed-ordering invariants, requires a finite positive resolution independently, and re-derives the T1 resolution for numeric equality (F46) |
| `FourierShift` | permutation operation over a caller-owned `ReadOnlySpan<Complex>` with a required `NumericContext`; no arithmetic on coefficients (F44) |
| `FourierShiftResult` | immutable permutation result; internal constructor carries the applied offset per direction plus `FourierShiftDirection` metadata and no `SourceIndex` array (F22, F42) |

Architectural consequences of the implementation:

1. **No transform, no backend, no vendor global.** T6.2 contains no MathNet call, so the provider-isolation and `CommonParallel` caveats recorded for T6.1 do not extend to these operations; the only cross-package dependency is the compile-time T1 `SpectralFrequencyResolution` call inside the same assembly (invariant I-12).
2. **Frequency coordinates stay normalization-free (F03).** Neither `ResolveFrequencyAxis` nor `FourierFrequencyAxis` accepts or exposes normalization, keeping coefficient scaling and bin geometry orthogonal.
3. **The T1 one-sided convention is preserved, not reinterpreted (I-11).** T6's signed index is the two-sided ordering; the T1 positive one-sided Nyquist value is reproduced by `abs(s(k))/N` and asserted against real `SpectralEstimator` output. T1 production code is unchanged.
4. **One documented contract-gap decision.** The accepted design left the "finite resolution, non-representable coordinate" case undefined; the smallest compatible rule (reject with `fourier.non_finite_output` naming the first offending bin, publish nothing) is recorded in `T6-FOURIER-CONTRACTS.md` §13 and `T6.2-VALIDATION.md` §5 for reviewer confirmation, with no clamping or saturation anywhere.
5. **T6.3 remains blocked by F28** and no real-input convenience, symmetry validation, component selection or reconstruction type exists in this stage.

### 6.1 T6.2-R1 architectural additions

The T6.2-R1 pass adds two small types inside the same namespace and folder, and moves the resource arithmetic out of the operation bodies:

| Type | Boundary role |
|---|---|
| `FourierShiftDirection` | public `enum` (`Shift`, `InverseShift`) carried by `FourierShiftResult`, so a result states which rotation it applied |
| `FourierShiftCoordinates` | internal sealed holder of the two overflow-safe index mappings, shared by `FourierFrequencyUtility`'s scalar helpers and `FourierShift`'s permutations (F47) |
| `FourierFrequencyPlan` | internal struct returning the engineering work/memory estimates for one operation, computed with checked arithmetic before any allocation (F45) |

Consequences:

1. **The permutation offset is now self-describing.** `FourierShiftResult.ShiftAmount` is the applied source-index offset for the recorded direction, so composing a shift result back through the other direction is readable from the result itself rather than recomputed by the caller.
2. **Span-based shift input removes a forced caller allocation.** `ImmutableArray<Complex>.AsSpan()` composes directly with T6.1 coefficients; the operation still owns a fresh immutable output and never mutates the caller's view.
3. **Estimates are operation-specific and complete.** The admission-control figures count every pass of the operation that performs them, including the immutable-result and `NumericResult` construction and the final publication, so the estimate is no longer described as an incomplete lower bound.
4. **Coordinate arithmetic is the plain binary64 product.** No exponent rescaling remains in T6.2, which is why the subnormal-resolution coordinate limitation was removed rather than re-derived.

### 6.2 T6.2 final-closure additions (F49, F50)

No new type is introduced. The closure pass revises one estimate and adds direct evidence for the planning helpers:

1. **The axis work estimate admits both sampling-unit scans.** `FourierFrequencyPlan.CreateFrequencyAxis` returns `7N + 19 + 2U`, because the supplied unit string is validated once by `ResolveFrequencyAxis` and once again by the internal `FourierFrequencyAxis` constructor. The redundant validation is retained so the constructor keeps its independent invariants (F46); the cost is charged instead. The contract states that the admitted string scans are not individually checkpointed per character.
2. **The memory inventory excludes the generated unit string.** `FrequencyUnit` builds its unit string when the property is accessed, so that string is not an allocation performed by `ResolveFrequencyAxis`; the fixed overhead stays conservative for the builder headers and wrappers.
3. **The planning helpers are tested directly.** Four facts call `CreateFrequencyAxis` and `CreateCoefficientPermutation` with independently calculated literal work and memory figures at `N = 1`, representative lengths, `N = 2^29` and large sampling-unit character counts, without allocating large coefficient or coordinate arrays.
