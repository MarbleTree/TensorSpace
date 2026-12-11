# ADR-T6-001: General-purpose Fourier API as an independent capability

- **Status:** T6.0 design only — **proposed, not accepted**. Independent architectural and numerical review of the T6.0 design set is required before T6.1 implementation is authorized. T0–T5 remain accepted and closed and are not reopened.
- **Date:** 2026-11-28
- **Decision owner:** TensorSpace numerical review
- **Baseline:** `499e2dff34637386bdea82663d0871fe08fe6392`

## Context

T1 exposes a domain-shaped spectral estimator: `SampledSeries` plus a `WindowDefinition` in, a one-sided `N/2 + 1` bin array out, unnormalized forward DFT only, with amplitude and power spectral density derived under window-energy normalization. That contract is accepted and closed. It is not a general Fourier engine: it cannot produce a full complex transform, cannot invert, cannot select a normalization, and forces a sampling axis and a window even for callers who only want arithmetic on a sequence.

A general-purpose Fourier capability is needed by downstream consumers (Aetherion FD5 is a motivating use case, not a dependency). Before designing it, the actual backend was inspected rather than assumed. Verified facts from the `MathNet.Numerics` 5.0.0 sources shipped as the existing dependency:

1. `FourierTransformControl` holds a **process-global, lazily initialized** provider; `UseDefault()` reads the `MathNetNumericsFFTProvider` environment variable and otherwise calls `UseBest()`, which probes for a native MKL Fourier provider before falling back to `UseManaged()`. Provider identity is therefore not pinned by anything in the current code.
2. `FourierOptions` is a `[Flags]` enum (`InverseExponent = 0x01`, `AsymmetricScaling = 0x02`, `NoScaling = 0x04`, `Default = 0`). There is **no** `DivideByN` or `DivideBySqrtN` member, and **no option combination yields a negative-exponent forward transform scaled by `1/N`**.
3. `Fourier.Forward(a)` with no options argument applies `SymmetricScaling` (`1/√N`), not identity.
4. The managed radix-2 butterfly uses twiddle exponent `-1` for `Forward` and `+1` for `Inverse`, matching the accepted T1 negative-exponent convention.
5. Length dispatch: power-of-two → radix-2 (serial below 1024, `CommonParallel.For` at or above 1024); non-power-of-two → **Bluestein** convolution with internal length `m = CeilingToPowerOfTwo(2N − 1)`, three length-`m` transforms, temporaries of size `N + 2m`, and an internal rescale by `1/m`. `BluesteinSequenceLengthThreshold = 46341` guards `k²` overflow.
6. The vendor path has **no cancellation, deadline, or progress hook anywhere**, and uses a process-global parallel context for the internally parallel cases.
7. The vendor mutates its input array in place. `ForwardReal` requires an `n+2` even (or `n+1` odd) padded layout and throws `NotSupportedException` for `InverseExponent`.

## Decision

Add an independent Fourier capability inside the existing `TensorSpace.SignalProcessing` assembly, in a new sibling namespace `TensorSpace.SignalProcessing.Fourier`, with:

- **Full-length complex forward and inverse transforms** — output length always equals input length; no half-spectrum, no padding, no truncation.
- **A new `FourierNormalization` enum** `{ Backward, Forward, Orthonormal, None }`, default `Backward`, validated with the accepted `Enum.IsDefined` pattern. `DftScalingConvention` in `…Spectral` is **not** widened.
- **Explicit scaling applied by TensorSpace.** The backend is always called with `FourierOptions.NoScaling`; the normalization factor is applied in a separate, checkpointed pass and reported as `ScaleFactor` in the result.
- **Real-input convenience** (`ForwardReal`) producing full complex output, implemented by expanding to `Complex[]` in TensorSpace rather than by using the vendor's real-input overloads.
- **Real reconstruction as a separate operation** with explicit conjugate-symmetry validation and a reported maximum residual, not as an option on the general inverse.
- **Pure frequency-bin utilities** — signed bin coordinate, DC and Nyquist identification, conjugate partner index — with no units and no allocation.
- **A frequency-axis utility that requires explicit sampling interval and unit**, reusing the accepted `SpectralFrequencyResolution.Calculate` so T6 and T1 agree numerically.
- **`Shift` and `InverseShift`** as production utilities with `AlgorithmCapability.Utility`, defined as `h = ⌈N/2⌉` and `g = ⌊N/2⌋` rotations.
- **Backend path and internal transform length reported in the result**, with a `fourier.non_power_of_two_backend` warning whenever Bluestein is used.
- **New `fourier.*` error and warning codes**, following the accepted dotted-prefix pattern.
- **No new FFT implementation.** The existing vendor backend is reused.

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

## Consequences

**Preserved:** three production assemblies and the unchanged dependency graph; every existing public API; T1 spectral conventions and `DftScalingConvention`; T5 spectral descriptions; all JSON schemas (T6 adds none); numerical, execution, and resource contracts; the 588-test accepted regression baseline.

**Accepted costs and limitations:**

- Non-power-of-two lengths carry Bluestein temporaries (`N + 2m` complex) and extra rounding; the path and `m` are reported and warned.
- Cancellation latency remains bounded only by the whole transform. This is stated, not obscured.
- The vendor's global parallel context and provider global are shared state; T6 pins the provider but the accepted T1 path is not retrofitted by this decision.
- Estimates remain operation-owned engineering estimates, not peak-live memory or cumulative-allocation ceilings; the vendor's per-thread structures are not inventoried.
- No correctly rounded FFT, no proven error constant, no cross-platform bitwise equality.

## Unresolved questions for independent review

Recorded in `T6-ARCHITECTURE.md` as Q-1…Q-14. The material ones:

- **Q-1:** may the vendor provider be pinned, and may the accepted T1 path be touched to share that pinning?
- **Q-3:** is real reconstruction correctly a separate operation?
- **Q-6:** is Bluestein-via-MathNet acceptable, or is a mixed-radix path required?
- **Q-8:** are `Shift`/`InverseShift` production utilities or test-only helpers?
- **Q-12:** is the Nyquist sign convention (`+N/2` unshifted, `−N/2` shifted) acceptable as stated?
- **Q-13:** is scaling underflow to zero correctly accepted rather than rejected, given T1's precedent of rejecting windowing underflow?

## Refinement findings and validation status

No findings are recorded yet; T6.0 produces no implementation, no hosted run, and no test. This ADR is **proposed** and becomes accepted only through independent architectural and numerical review of the full T6.0 design set.
