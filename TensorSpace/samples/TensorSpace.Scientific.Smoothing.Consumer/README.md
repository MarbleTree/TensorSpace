# Scientific smoothing consumer example

A deterministic, domain-neutral console example that exercises TensorSpace's public API in this order:

`synthetic samples -> identity/SMA-2/SMA-3/SMA-5 -> FFT and spectral bins -> harmonic regression -> model snapshot -> JSON roundtrip (SMA-5) -> model evaluation`

The synthetic record contains a constant baseline, a centered linear trend, two known harmonics, and a small deterministic perturbation. For each configuration the report includes algorithm/version, input/output counts, warm-up and coordinate offset, theoretical delay, analytical complex frequency response, measured harmonic amplitudes/phases and errors, nearest FFT-bin values, reconstruction and residual diagnostics, and model evaluations labelled with local and mapped original coordinates. The FFT bins are descriptive: record shortening, resolution, leakage, and the rectangular window mean they are not treated as isolated pure-tone attenuation estimates. The analytical response and harmonic regression provide the frequency-response comparison.

The residual is `input[localIndex + offset] - smoothed[localIndex]`. It contains structured signal as well as any perturbation; it is not automatically classified as noise. The example makes no forecasting or investment-performance claim. In the JSON roundtrip, the harmonic snapshot retains only the transformed series' local training count/center. The consumer retains the smoothing configuration and coordinate offset separately.

Run from the repository root with .NET 10 SDK:

```powershell
dotnet run --project TensorSpace\samples\TensorSpace.Scientific.Smoothing.Consumer\TensorSpace.Scientific.Smoothing.Consumer.csproj -c Release
```

The example uses only deterministic in-process data and existing TensorSpace packages. No external files, network access, package additions, or market data are required.
