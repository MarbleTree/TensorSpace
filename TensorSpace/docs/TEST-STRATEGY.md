# TensorSpace — Test Strategy

## Pyramid
Unit tests: types, transforms, option validation, phase conventions. Numerical known-answer tests: analytically generated signals, reference FFT outputs, least-squares regression against independently calculated fixtures. Property tests: linearity, reconstruction, translation/scaling where valid, invariance under harmless copies. Stress tests: large arrays, ill-conditioned fits, cancellation, memory limits. Integration tests: external math-library adapters.

## Quality gates
- No hidden look-ahead or mutation of input arrays.
- Deterministic results for deterministic algorithms under identical versions and settings.
- Randomized algorithms (if introduced) must be reproducible under explicit fixed seeds and must fail tests if they use implicit global randomness.
- Failure modes (rank deficiency, insufficient samples, nonconvergence) returned explicitly.
- Numerical tolerances documented per fixture; no blanket 'approximately correct' checks.
- Tolerance behavior must be explicit and validated: finite positive relative tolerance and finite nonnegative absolute tolerance.
- Extreme-magnitude fixtures should cover representable results near `double.MaxValue`, scaled residual norms, and explicit failure when a derived result is not representable.
- Resource-budget tests should verify exact accepted/rejected iteration boundaries and explicit time/memory limit failures where the operation can estimate them.
- Window fixtures should compare against independently derived coefficient values, including symmetric/periodic N=1 and N=2 edges, coherent gain, and energy; coefficient formula assertions should use precision justified by floating-point cosine evaluation.
- Spectral tests should independently check forward DFT sign/scaling, odd/even one-sided bins, DC/Nyquist factors, amplitude and PSD separately, and integration of PSD by frequency resolution for analytically known signals.
- Peak-detection tests should use independent single- and multi-tone signals, equal-ranked and adjacent bins, inclusive physical-frequency filters, separation in bins and physical units, endpoint flags, flat/zero/short spectra, deterministic ordering, immutability, invalid options, cancellation, and iteration/memory/time budget boundaries.
- Optional composition tests should verify relevant upstream/downstream metadata, warnings, and coordinate mappings together without defining a required workflow. Cover independent standalone features as well as examples such as smoothing followed by FFT, differences, trends, or observed extrema; spectrum followed by selected descriptions; and fitting followed by residual description. Preserve original observations and inputs. No generic pipeline engine, mandatory stage ordering, or forecasting inference is tested or implied.
- Degenerate windows with zero coherent gain or zero energy must fail explicitly; tests must ensure no division by zero or implicit window replacement occurs.
- CI on Windows and Linux for the core libraries.

## Benchmarking
Track throughput and allocations only after correctness. Benchmark representative series sizes and model complexity; performance regressions should not be traded for numerical instability.
