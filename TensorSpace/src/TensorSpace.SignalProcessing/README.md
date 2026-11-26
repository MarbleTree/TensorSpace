# TensorSpace.SignalProcessing

`TensorSpace.SignalProcessing` provides general-purpose .NET 10 signal-processing algorithms, identity and configurable trailing simple-moving-average smoothing, exact causal backward differences, spectral analysis, and fixed-frequency harmonic regression on TensorSpace.Core data contracts. Harmonic frequencies use cycles per sample and the fitted model uses a centered cosine/sine convention.

The package depends on `TensorSpace.Core` and MathNet.Numerics. It does not contain application-specific forecasting or financial logic.

```xml
<PackageReference Include="TensorSpace.SignalProcessing" Version="1.0.0" />
```

For portable harmonic model snapshots, use the separate optional `TensorSpace.Serialization.Json` package. Evaluation outside the training sample-index interval is mathematical extrapolation, not a validated forecast.

Trailing SMA emits complete windows only, labeled at each window's right endpoint. Its output has `N-w+1` samples, the input sample interval and value unit, and an explicit `w-1` output-to-input index offset in `SmoothingResult.Diagnostics`. FFT and harmonic regression operate on output-local coordinates. Consumers that need original-input coordinates must retain the smoothing configuration and offset alongside persisted harmonic snapshots; snapshots continue to describe only the transformed series' local training coordinates.

`Analysis.Differential.BackwardDifferenceAnalyzer` exposes raw first/second differences and separately named divided-difference estimates. It requires finite observations on a positive, uniform sample interval, emits complete causal stencils only, and reports output endpoint, mathematical evaluation and availability offsets separately. Divided outputs use value-unit/sample-interval-unit and value-unit/(sample-interval-unit)^2 labels. Finite differences are descriptive estimates, not exact derivatives or noise-removal operations. After smoothing, consumers explicitly add the smoother's endpoint offset to the difference diagnostics; the local `TimeAxis` is not silently shifted.

`Analysis.Trends.TrendAnalyzer` provides whole-record centered linear trend summaries and complete trailing-window summaries by reusing the existing T2 harmonic-regression fit path. Results distinguish exact endpoint net change/slopes from T2-fitted regression slopes, report explicit sample and interval units, residual RMS and an R-squared metric, and expose window endpoint/evaluation/availability mappings. Global trends require the whole record; trailing results are available at their right endpoints. A finite negative R-squared is retained with a warning, and constant-source R-squared is explicitly undefined. These are descriptive numerical characteristics, not direction classifications, forecasts, or financial signals. T5.3 is accepted and closed at implementation SHA `76646c00fa4ff68ca2d16427d164cea6375b4712`; T5.4 is ready for separate authorization but is not authorized.

For a reproducible public-API example covering identity, SMA-2/3/5, differences after smoothing, analytical frequency response, FFT and harmonic integration, residuals, mapping, and JSON restoration, see [`samples/TensorSpace.Scientific.Smoothing.Consumer`](../../samples/TensorSpace.Scientific.Smoothing.Consumer/README.md).

T4.4 scientific hardening adds independent binary64 expected-bit fixtures and coherent public-API FFT, common-coordinate harmonic-fit, and residual `1-H(f)` response tests. Fixture-specific parameters, errors, tolerances, benchmark results, and resource-estimate limitations are recorded in [`docs/T4-NUMERICAL-SPEC.md`](../../docs/T4-NUMERICAL-SPEC.md). The standalone performance harness is [`samples/TensorSpace.Smoothing.Benchmarks`](../../samples/TensorSpace.Smoothing.Benchmarks/README.md); its rolling-sum baseline is approximate and performance-only. Run the package-only external NuGet consumer from the repository root with `powershell.exe -NoProfile -ExecutionPolicy Bypass -File TensorSpace\scripts\validate-external-consumer.ps1` on Windows, or `pwsh -NoProfile -File TensorSpace/scripts/validate-external-consumer.ps1` on Linux.
