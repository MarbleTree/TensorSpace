# T6 General-Purpose Fourier API — Architecture

**Current status:** T6.0 design only. **No production Fourier API is implemented, and none is claimed.** T6.0 authorizes design documentation only; T6.1 implementation is separately authorized only after independent architectural and numerical review of this design set.

**Accepted baseline for T6.0:** `499e2dff34637386bdea82663d0871fe08fe6392`. T0–T5 are independently accepted and closed and are not reopened by this design. The baseline carries 588 passing Release regression tests on Windows and Ubuntu, three production packages at version `1.0.0` / `net10.0`, an unchanged dependency graph, and validated scientific and isolated package-only external consumers.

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
| Namespace | `TensorSpace.SignalProcessing.Spectral` | `TensorSpace.SignalProcessing.Fourier` |

**Compatibility rule:** T6 must not change `SpectrumResult`, `SpectrumBin`, `DftScalingConvention`, `SpectralFrequencyResolution`, `SpectralEstimator`, `SpectralPeakDetector`, any `spectral.*` code, or any T5 spectral-description contract. `SpectralPeakDetector` re-derives `FrequencyResolution` from `SpectrumResult` metadata and therefore constrains nothing in T6, but it is a regression guard: T6 changes must leave 588 tests green.

## 3. Existing components reused (no new dependency, no new assembly)

All T6 production contracts live inside the existing `TensorSpace.SignalProcessing` assembly, which already depends on `MathNet.Numerics` 5.0.0. No new production package, project, or dependency is authorized during T6.

| Need | Existing component | Consequence for T6 |
|---|---|---|
| Result, warnings, failures | Core `NumericResult<T>`, `NumericWarning` | Every T6 operation returns `NumericResult<…>`; stable `fourier.*` codes |
| Execution, tolerances, budget, cancellation | Core `NumericContext`, `NumericBudget` | Reused unchanged; tolerances drive symmetry/round-trip validation, budget drives preflight |
| Algorithm identity/metadata | Core `AlgorithmDescriptor` | One stable descriptor per T6 operation |
| Capability classification | Core `AlgorithmCapability` | `Transform` for transforms; `Utility` for frequency-bin utilities. No enum change needed |
| FFT backend | `MathNet.Numerics.IntegralTransforms.Fourier` | Reused; see §4 backend findings. No new FFT implementation is proposed |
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

### 4.2 Provider selection is process-global and unpinned

`MathNet.Numerics.Providers.FourierTransformControl` holds a **static, lazily initialized** provider under a static lock. `UseDefault()` reads the process environment variable `MathNetNumericsFFTProvider`; absent that variable it calls `UseBest()`, which attempts a native MKL provider probe and falls back to `UseManaged()`. `UseManaged()` and `UseNativeMKL()` are public setters of that same global.

Consequences that must be documented, not hidden:

1. **Backend identity is not pinned by the current code.** On a host where an MKL Fourier provider is present and enabled, T1 (and T6) would silently use it. This is a reproducibility risk for the accepted baseline, not only a T6 risk.
2. **Design decision D-1:** T6.1 pins the provider deterministically. The operation records the provider identity it used in the result's backend metadata, and the package initialization path calls `FourierTransformControl.UseManaged()` exactly once, guarded and idempotent. Rationale: bitwise-stable, cross-platform, dependency-version-stable results are a stated acceptance criterion; an unpinned global cannot provide them.
3. **Open question Q-1 (see §8):** pinning inside T6 does not pin T1. Either T1 is retrofitted to the same pinned initialization (a behavior-preserving change that must be justified against the accepted T1 contract) or the difference is documented as an accepted limitation. This is an unresolved decision for review.

### 4.3 Sign and scaling semantics

`FourierOptions` is a `[Flags]` enum: `InverseExponent = 0x01`, `AsymmetricScaling = 0x02`, `NoScaling = 0x04`, `Default = 0`, `Matlab = AsymmetricScaling`, `NumericalRecipes = InverseExponent | NoScaling`. There is **no** `DivideByN` or `DivideBySqrtN` member.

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

**Design decision D-2:** T6 always requests `FourierOptions.NoScaling` from the backend and applies the normalization factor **explicitly in TensorSpace**, in a separate, checkpointed pass. Rationale: (a) it is the only way to express all four normalizations; (b) it gives one scaling code path for every mode; (c) the applied factor becomes observable in the result, so Parseval identities can be asserted independently; (d) it removes dependence on the vendor's scaling-flag semantics, which are asymmetric and easy to misuse.

### 4.4 Length dispatch and arbitrary N

The managed provider dispatches on length:

- **`N` a power of two** → `Radix2Forward` / `Radix2Inverse`. Serial for `N < 1024`; `CommonParallel.For` (chunk 64) for `N ≥ 1024`.
- **`N` not a power of two** → `BluesteinForward` / `BluesteinInverse`, implemented as `BluesteinConvolutionParallel` with `m = CeilingToPowerOfTwo(2N − 1)`: allocate `sequence[N]`, `a[m]`, `b[m]`; build a chirp sequence using `exp(iπk²/N)`; run two length-`m` radix-2 forwards, a pointwise multiply, and one length-`m` radix-2 inverse; combine as `samples[i] = (1/m) · conj(sequence[i]) · a[i]`. `BluesteinSequenceLengthThreshold = 46341` selects an overflow-safe index form for `k²`. `BluesteinInverse` swaps real/imaginary before and after the same convolution (conjugation trick).

Consequences:

1. **Arbitrary lengths are supported** — odd, prime, and non-power-of-two composite — but through Bluestein, not a mixed-radix Cooley–Tukey. `N = 1` is a power of two and takes the radix-2 path with zero butterfly stages, i.e. the identity transform.
2. **Non-power-of-two transforms allocate `N + 2m` complex values** (16 bytes each) and perform **three** length-`m` transforms. The existing T1 memory estimate does not account for this; it under-reserves for non-power-of-two `N`. This is a documented compatibility risk, not a T6 change to T1.
3. **Bluestein rescales by `1/m` internally** and multiplies by a chirp conjugate, adding rounding error beyond the radix-2 bound. Accuracy for non-power-of-two `N` must be described as backend behavior, never as exact.
4. **Design decision D-3:** T6 reports the realized backend path (`Radix2` or `Bluestein`) and the internal transform length `m` in the result, and emits a warning when Bluestein is used. Callers can then request a padded length if they need radix-2-only behavior; T6 itself never pads.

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
TensorSpace.SignalProcessing.Fourier
```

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

## 7. Thread safety and determinism promise

- Operations are stateless and safe for concurrent invocation given immutable caller-owned inputs.
- Determinism is promised for a **fixed runtime, pinned provider, input, and options**: identical ordering, identical failure classification, bitwise-identical output on the same platform and provider.
- **No cross-platform bitwise equality is promised** where floating-point libraries participate; the accepted T1/T2 wording is preserved.
- Global vendor state (provider global, parallel context) is documented in §4.2/§4.5 and is the reason the pinned-provider decision exists.

## 8. Unresolved decisions for independent review

These are the decisions this design asks reviewers to confirm or amend before T6.1 implementation. Each is genuinely open; none is a formality.

| ID | Question | Proposed answer | Why it matters |
|---|---|---|---|
| **Q-1** | Should the vendor Fourier provider be pinned globally at package initialization, and may that pinning touch the accepted T1 path? | Pin for T6 via an idempotent initialization; leave T1 unchanged and document the residual risk | Unpinned provider selection makes accepted T1 results host-dependent where a native MKL Fourier provider exists |
| **Q-2** | Is `System.Numerics.Complex` acceptable as the public element type, or should T6 expose a `double` real/imaginary pair record? | `System.Numerics.Complex` | It is already the accepted element type in the T1 FFT path; a pair record adds a second representation with no benefit |
| **Q-3** | Should the real-reconstruction convenience be a separate operation or an option on inverse? | Separate operation with its own error code | The conjugate-symmetry precondition is a distinct mathematical contract; an option would hide a failure mode inside a general operation |
| **Q-4** | Should `FourierNormalization` be a new enum, or should `DftScalingConvention` be widened? | New enum in `Fourier`; `DftScalingConvention` stays single-valued | Widening an accepted T1 enum changes an accepted contract and its JSON/metadata surface |
| **Q-5** | Should T6 expose `SampledSeries` overloads at all? | No in T6.1; the frequency-axis utility takes explicit `sampleInterval` + `unit` only | A general transform is unit-free; forcing `SampledSeries` would make the math API unusable for pure sequences and duplicate T1 |
| **Q-6** | Is Bluestein-via-MathNet acceptable, or is a mixed-radix implementation required for non-power-of-two `N`? | Accept Bluestein, report the path and `m`, warn on it | A new implementation is a new numerical surface with no evidence it is needed; Bluestein already gives correct arbitrary `N` |
| **Q-7** | Should the memory estimate for non-power-of-two `N` be the Bluestein formula, or should T6 reject non-power-of-two `N`? | Bluestein formula, accept the length | Rejecting non-power-of-two lengths would make the API less general than the stated requirement |
| **Q-8** | Should `Shift`/`InverseShift` be production operations or test-only helpers? | Production operations, `Utility` capability | They are exact, unit-free, and required by any consumer plotting a centered frequency axis; they introduce no interpretation |
| **Q-9** | Should round-trip validation be a production operation or test-only? | Test-only | A production round-trip check would imply a methodology the engine must not prescribe |

## 9. Compatibility assessment

**Preserved by construction:** three production assemblies and the dependency graph; all existing public APIs; T1 spectral conventions and `DftScalingConvention`; T5 spectral descriptions; JSON schemas (T6 adds none in T6.0); numerical, execution, and resource contracts; the 588-test regression baseline.

**Risks identified:**

1. **Non-power-of-two lengths are currently untested and undocumented** in T1. T6 will be the first capability to define them; the Bluestein facts in §4.4 must be reflected in `T6-NUMERICAL-SPEC.md` and must not be back-ported into T1 claims.
2. **Provider global mutation** (§4.2) is shared state that T1 already depends on.
3. **Vendor in-place mutation** (§4.6) is a trap for any future caller that reuses an input array.
4. **Vendor default scaling** (§4.3 trap 1) is a trap for any future caller omitting options.
5. **`ForwardReal` padding quirk** (§4.7) is avoided by decision D-4.
6. **Memory under-reservation for Bluestein in T1** (§4.4 item 2) is a pre-existing gap; T6 documents it and does not silently fix T1.

## 10. Staging plan (design only; authorization is separate)

| Stage | Scope | Gate |
|---|---|---|
| **T6.0** | This design set, roadmap and migration-log records | Independent architectural and numerical review of the design |
| **T6.1** | Complex forward and inverse transforms, `FourierNormalization`, result types, backend metadata, budgets, checkpoints | Independent review + hosted Windows/Ubuntu validation |
| **T6.2** | Frequency-bin utilities, frequency-axis utility, `Shift`/`InverseShift` | Independent review + hosted validation |
| **T6.3** | Real-input forward convenience and real reconstruction with symmetry validation | Independent review + hosted validation |
| **T6.4** | Validation, hardening, benchmark record, closure | Independent acceptance |

No stage implicitly authorizes the next. No package publication, release tag, or Aetherion change is authorized by T6.0.

## 11. Documents in this design set

- `T6-ARCHITECTURE.md` (this file) — boundaries, reuse, backend findings, staging, unresolved decisions.
- `T6-FOURIER-CONTRACTS.md` — proposed public signatures, types, enums, error and warning codes, invariants.
- `T6-NUMERICAL-SPEC.md` — mathematical conventions, derivations, error model, tolerances, Parseval identities, symmetry, ordering, overflow/underflow, backend behavior.
- `T6-IMPLEMENTATION-PLAN.md` — ordered implementation steps, resource formulas, checkpoint placement, file layout.
- `T6-TEST-PLAN.md` — independent reference strategy and fixture catalogue.
- `docs/ADR/ADR-T6-001-general-purpose-fourier-api.md` — decision record.
