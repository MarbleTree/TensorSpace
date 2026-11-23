# TensorSpace.SignalProcessing

`TensorSpace.SignalProcessing` provides general-purpose .NET 10 signal-processing algorithms and fixed-frequency harmonic regression on TensorSpace.Core data contracts. Harmonic frequencies use cycles per sample and the fitted model uses a centered cosine/sine convention.

The package depends on `TensorSpace.Core` and MathNet.Numerics. It does not contain application-specific forecasting or financial logic.

```xml
<PackageReference Include="TensorSpace.SignalProcessing" Version="1.0.0" />
```

For portable harmonic model snapshots, use the separate optional `TensorSpace.Serialization.Json` package. Evaluation outside the training sample-index interval is mathematical extrapolation, not a validated forecast.