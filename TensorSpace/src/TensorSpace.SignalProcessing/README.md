# TensorSpace.SignalProcessing

`TensorSpace.SignalProcessing` provides general-purpose .NET 10 signal-processing algorithms, identity and configurable trailing simple-moving-average smoothing, spectral analysis, and fixed-frequency harmonic regression on TensorSpace.Core data contracts. Harmonic frequencies use cycles per sample and the fitted model uses a centered cosine/sine convention.

The package depends on `TensorSpace.Core` and MathNet.Numerics. It does not contain application-specific forecasting or financial logic.

```xml
<PackageReference Include="TensorSpace.SignalProcessing" Version="1.0.0" />
```

For portable harmonic model snapshots, use the separate optional `TensorSpace.Serialization.Json` package. Evaluation outside the training sample-index interval is mathematical extrapolation, not a validated forecast.

Trailing SMA emits complete windows only, labeled at each window's right endpoint. Its output has `N-w+1` samples, the input sample interval and value unit, and an explicit `w-1` output-to-input index offset in `SmoothingResult.Diagnostics`. FFT and harmonic regression operate on output-local coordinates. Consumers that need original-input coordinates must retain the smoothing configuration and offset alongside persisted harmonic snapshots; snapshots continue to describe only the transformed series' local training coordinates.

For a reproducible public-API example covering identity, SMA-2/3/5, analytical frequency response, FFT and harmonic integration, residuals, mapping, and JSON restoration, see [`samples/TensorSpace.Scientific.Smoothing.Consumer`](../../samples/TensorSpace.Scientific.Smoothing.Consumer/README.md).
