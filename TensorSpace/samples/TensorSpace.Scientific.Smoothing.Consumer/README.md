# Scientific smoothing consumer example

A deterministic, domain-neutral console example that exercises TensorSpace's public API through standalone capabilities and several optional compositions:

`synthetic samples -> optional identity/SMA-2/SMA-3/SMA-5 composition examples -> standalone capability examples`

The synthetic record contains a constant baseline, a centered linear trend, two known harmonics, and a small deterministic perturbation. For each optional smoothing configuration, the consumer demonstrates some possible downstream combinations: all four backward differences, observed extrema, FFT/spectrum description, harmonic regression/model evaluation, fit and smoothing residual descriptions, and global/trailing trends. It then invokes identity/SMA-2/SMA-3/SMA-5, statistics, differences, trends, extrema, FFT/spectrum description, direct residual description, harmonic regression/model evaluation, and harmonic-fit residual description independently. These examples do not define a required workflow. The FFT bins are descriptive: record shortening, resolution, leakage, and the rectangular window mean they are not treated as isolated pure-tone attenuation estimates. The analytical response and harmonic regression provide the frequency-response comparison. Finite differences are estimates over the preceding interval, not exact derivatives.

The residual is `input[localIndex + offset] - smoothed[localIndex]`. It contains structured signal as well as any perturbation; it is not automatically classified as noise. The example makes no forecasting or investment-performance claim. In the JSON roundtrip, the harmonic snapshot retains only the transformed series' local training count/center. The consumer retains the smoothing configuration and coordinate offset separately.

The example also runs the local-extrema detector on each optional smoothed output. It displays representative/plateau coordinates and confirmation/availability, then makes the SMA mapping explicit by adding the output-to-input offset to each coordinate. For trailing SMA width m, upstream offset m-1 and phase delay (m-1)/2 remain separate. It does not interpret the result as a forecast or claim that a smoothed extremum is an extremum of the original observations.

Run from the repository root with .NET 10 SDK:

```powershell
dotnet run --project TensorSpace\samples\TensorSpace.Scientific.Smoothing.Consumer\TensorSpace.Scientific.Smoothing.Consumer.csproj -c Release
```

The example uses only deterministic in-process data and existing TensorSpace packages. No external files, network access, package additions, or market data are required.

T4.4 regression coverage includes direct coherent FFT attenuation fixtures for SMA-2/SMA-3 and a spectral null, original-versus-smoothed harmonic comparisons in a shared original-coordinate phase reference, and endpoint-residual harmonic amplitude/phase checks against `1-H(f)`. Those measured fixtures and their fixture-specific tolerances are documented in [`../../docs/T4-NUMERICAL-SPEC.md`](../../docs/T4-NUMERICAL-SPEC.md). The reproducible performance harness is in [`../TensorSpace.Smoothing.Benchmarks`](../TensorSpace.Smoothing.Benchmarks/README.md); the external package-only consumer script is `../../scripts/validate-external-consumer.ps1`. On Windows run `powershell.exe -NoProfile -ExecutionPolicy Bypass -File TensorSpace\scripts\validate-external-consumer.ps1` from the repository root; on Linux run `pwsh -NoProfile -File TensorSpace/scripts/validate-external-consumer.ps1`.
