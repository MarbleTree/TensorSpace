# TensorSpace T1 — Signal Processing Implementation

**Role:** Senior Scientific Computing Engineer / C# .NET 10 Developer

**Milestone:** T1 — Signal Processing

**Repository:** MarbleTree/TensorSpace

**Prerequisite:** T0 and T0.1 completed

## 1. Objective

Implement a numerically reliable, deterministic, reusable signal-processing library within TensorSpace.

The library must support preprocessing and spectral analysis of uniformly sampled numerical signals, providing the mathematical foundation for future harmonic regression and frequency estimation.

Prioritize:

1. Mathematical correctness
2. Numerical stability
3. Reproducibility
4. Clear mathematical contracts
5. Maintainable architecture
6. Performance, only after correctness

Do not implement financial analysis, forecasting, AI/ML, or application-specific functionality.

## 2. Read Existing Documentation

Before writing code, read:

- `TensorSpace/docs/ARCHITECTURE.md`
- `TensorSpace/docs/NUMERICAL-SPEC.md`
- `TensorSpace/docs/TEST-STRATEGY.md`
- `TensorSpace/docs/ROADMAP.md`
- `TensorSpace/docs/EXTENSIBILITY-AND-API.md`
- `TensorSpace/migration-log.md`
- Relevant ADRs and existing T0/T0.1 implementation

Use the existing architecture and contracts.

Do not introduce breaking public API changes without documenting the reason and requesting approval.

## 3. Architecture

Create a new project:

`TensorSpace.SignalProcessing`

Suggested structure:

```text
TensorSpace/
  src/
    TensorSpace.Core/
    TensorSpace.SignalProcessing/
      Preprocessing/
      Windows/
      Spectral/
      Diagnostics/
  tests/
    TensorSpace.Core.Tests/
    TensorSpace.SignalProcessing.Tests/
```

Dependencies:

- SignalProcessing may reference Core.
- Core must not reference SignalProcessing.
- Neither project may depend on Aetherion, databases, HTTP, UI frameworks, or financial-domain libraries.

Use a vetted FFT library such as Math.NET Numerics when appropriate. Avoid implementing a production FFT algorithm from scratch.

Use immutable public results and stateless processing services.

## 4. T1.1 — Preprocessing

Implement the following operations:

**Mean removal**

\[
y[n]=x[n]-\bar{x}
\]

**Linear detrending**

Fit:

\[
x[n]\approx a+bn
\]

and subtract the fitted trend.

Requirements:

- Use numerically stable fitting, such as centered coordinates.
- Do not use unstable normal-equation inversion.
- Preserve input immutability.
- Return fitted trend parameters and diagnostic information.
- Support constant signals and very short series with explicit behavior.
- Do not silently interpolate missing values.

Implement normalization only if its precise mathematical definition and zero-variance behavior are documented.

## 5. T1.2 — Window Functions

Implement:

- Rectangular
- Hann
- Hamming
- Blackman

Define the exact coefficient formula for each window.

For example, the symmetric Hann window is:

\[
w[n]=\frac12\left(1-\cos\frac{2\pi n}{N-1}\right)
\]

Document the distinction between symmetric and periodic windows. Do not mix conventions silently.

Requirements:

- Explicit behavior for N=1 and N=2.
- Deterministic coefficients.
- No mutation of source samples.
- Window coherent gain and energy normalization metadata.
- Validation of window length and options.

## 6. T1.3 — Spectral Analysis

Implement a one-sided FFT-based spectral estimator for real-valued, uniformly sampled signals.

The discrete Fourier transform convention is:

\[
X[k]=\sum_{n=0}^{N-1}x[n]e^{-i2\pi kn/N}
\]

Use an explicit FFT scaling convention.

For amplitude estimation, document the coherent-gain correction and the distinction between DC, interior frequency bins, and Nyquist.

For example, with window coefficients \(w[n]\), define the unnormalized DFT of \(x[n]w[n]\). For an interior bin of a bin-centered sinusoid, a common one-sided amplitude estimate is:

\[
A[k]=\frac{2|X[k]|}{\sum_n w[n]}
\]

Do not apply the factor of two to DC or Nyquist.

Document limitations of this estimate for non-bin-centered signals, short windows, and window leakage.

Requirements:

- Support even and odd signal lengths.
- Correct frequency-bin mapping.
- Explicit sample-interval units.
- One-sided amplitude and power definitions must not be confused.
- Expose frequency resolution.
- Reject timestamped axes unless an explicitly documented conversion is performed.
- Reject NaN and infinity for FFT processing, regardless of container-level allowance.
- Do not silently replace missing observations.
- Return useful failure diagnostics for invalid input.

Do not implement irregular-sampling spectral estimation in T1.

## 7. T1.4 — Frequency Peak Detection

Implement deterministic candidate peak selection from the spectral estimate.

Support:

- Configurable minimum and maximum frequency.
- Maximum number of candidate peaks.
- Minimum peak separation.
- Configurable handling of DC and Nyquist bins.
- Deterministic tie-breaking.
- Peak magnitude and frequency metadata.

Define whether peak separation is measured in bins or physical frequency units.

Do not claim that a spectral peak is an accurately recovered physical oscillator frequency when frequency resolution or signal-to-noise ratio does not support that conclusion.

Do not implement nonlinear frequency refinement; that belongs to T2 or a later milestone.

## 8. T1.5 — Numerical Diagnostics

Provide diagnostic information including:

- Input sample count
- Sampling interval and units
- Frequency resolution
- Window type and normalization
- Detrending method
- Detected spectral peaks
- Missing/non-finite input rejection
- Insufficient-data conditions
- Aliasing and resolution limitations where detectable
- Algorithm and configuration versions

Use existing `NumericResult<T>`, `NumericContext`, and diagnostic contracts where appropriate.

Do not introduce duplicate result abstractions without justification.

## 9. Numerical Correctness Tests

Create independent known-answer tests.

**Test A — Constant signal**

A constant signal should produce only a DC component when no detrending is applied, subject to the selected window's spectral behavior.

After mean removal, the residual spectrum should be approximately zero.

**Test B — Bin-centered cosine**

Generate:

\[
x[n]=3\cos(2\pi(8/128)n)
\]

With a rectangular window, verify:

- Peak frequency = 8/128 cycles/sample
- One-sided amplitude ≈ 3
- Other non-DC bins ≈ 0 within numerical tolerance

**Test C — Two frequencies**

Generate:

\[
x[n]=2\cos(2\pi(5/256)n)+0.75\cos(2\pi(40/256)n)
\]

Verify both identifiable peaks and their amplitudes.

**Test D — Linear trend**

Generate:

\[
x[n]=4+0.02n
\]

Verify detrending recovers the trend coefficients and produces near-zero residuals.

**Test E — Sampling interval**

Use a sample interval of 0.25 seconds and verify that frequency conversion from cycles/sample to Hz is correct.

**Test F — Spectral leakage**

Generate a sinusoid whose frequency does not coincide with an FFT bin.

Compare rectangular and Hann windows.

Verify the expected leakage behavior without assuming perfect frequency recovery.

**Test G — Invalid inputs**

Test:

- Empty or insufficient series
- NaN
- Positive and negative infinity
- Timestamped axes
- Invalid options
- Invalid frequency ranges
- Cancellation
- Resource limits

**Test H — Determinism**

Run identical analyses repeatedly with the same inputs and configuration.

Verify reproducibility under the documented floating-point policy.

**Test I — Odd and even FFT lengths**

Verify bin counts, frequency mapping, and Nyquist handling for both odd and even lengths.

**Test J — Input immutability**

Verify that preprocessing, windowing, and spectral analysis never mutate input samples.

## 10. Test Quality Requirements

Do not write tests that merely repeat the implementation's formulas without independent verification.

Use:

- Analytical known-answer signals
- Independently calculated reference values
- Property-based relationships where appropriate
- Numerical tolerance assertions justified per test

Do not use one arbitrary tolerance for every test.

Do not modify expected test values merely to make failing tests pass.

If a mathematical assumption is incorrect, report it and correct the specification before changing the implementation.

## 11. Engineering Requirements

- Target .NET 10.
- Enable nullable reference types.
- Follow existing code style.
- Treat compiler warnings as errors.
- Preserve thread safety and input immutability.
- Respect cancellation and resource budgets where applicable.
- Avoid global mutable state.
- Avoid unnecessary abstractions.
- Use synchronous CPU-bound algorithms.
- Keep public APIs small and documented.

Fix the previously identified synthetic-generator sample-interval validation issue before relying on it for new reference fixtures.

## 12. Implementation Sequence

Implement T1 incrementally:

**T1.1 — Preprocessing**

Implement and test mean removal and linear detrending.

**T1.2 — Window Functions**

Implement and test window coefficients and normalization metadata.

**T1.3 — Spectral Estimation**

Implement and test the FFT adapter, frequency mapping, and amplitude conventions.

**T1.4 — Peak Detection**

Implement and test candidate frequency selection.

**T1.5 — Integration and Hardening**

Run integrated synthetic signal experiments, verify diagnostics, and update documentation.

Build and test after each submilestone.

Do not proceed to the next submilestone while known correctness defects remain unresolved.

## 13. Explicitly Out of Scope

Do not implement:

- Harmonic least-squares fitting
- Nonlinear frequency optimization
- Phase/amplitude parameter fitting across multiple harmonics
- Future signal forecasting
- Financial market models
- Wavelets or empirical mode decomposition
- Machine learning
- GPU acceleration
- Desktop UI or REST APIs

These belong to later milestones.

## 14. Completion Criteria

T1 is complete only when:

- All T1.1–T1.5 functionality is implemented.
- Mathematical contracts are documented.
- Independent known-answer tests pass.
- Spectral frequency and amplitude conventions are verified.
- Input immutability is verified.
- Edge cases and failure diagnostics are covered.
- The complete solution builds without warnings.
- All tests pass on Windows and Linux CI.
- No architectural dependency violations exist.
- `TensorSpace/migration-log.md` is updated.

The completion report must include:

1. Implemented components and public APIs.
2. Mathematical conventions used.
3. Dependencies added and their versions.
4. Test counts and results.
5. Numerical tolerances and known limitations.
6. Any deviations from the design.
7. Remaining risks and questions.
8. Commit SHA for review.

**Do not declare T1 complete merely because the code compiles or unit tests pass. Numerical reference validation is mandatory.**

## 15. Execution Instruction

Begin with T1.1 only.

First inspect the existing code and propose the public API and test plan. Then implement T1.1, build the solution, execute the tests, and update the migration log.

Stop after T1.1 and provide the results for review before proceeding to T1.2.