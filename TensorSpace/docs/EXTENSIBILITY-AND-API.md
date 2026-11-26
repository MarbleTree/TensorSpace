# TensorSpace — Extensibility & Public API

## Contract sketch (illustrative, not compile-ready)
```csharp
public interface INumericalAlgorithm<in TInput, out TResult>
{
    AlgorithmDescriptor Descriptor { get; }
    TResult Execute(TInput input, NumericContext context);
}

public interface IFittableSignalModel<TFit, TPrediction>
{
    AlgorithmDescriptor Descriptor { get; }
    TFit Fit(SampledSeries training, ModelOptions options, NumericContext context);
    TPrediction Predict(TFit fitted, ReadOnlySpan<double> futureSampleOffsets);
}
```

The `ReadOnlySpan` signature is conceptual; use compatible non-ref-struct contracts where interfaces or serialization require them. `ModelOptions` must be immutable and validated. `TFit` must be an immutable snapshot. Prediction may use only the fit snapshot and requested offsets. **T3.0 does not adopt this generic `IFittableSignalModel` interface:** the initial T3 proposal is harmonic-specific and evaluates explicitly supplied coordinates; it does not define forecasting or a general plugin system.

## Extending
Register trusted, compiled implementations through dependency injection in the host; no reflection scanning or dynamic untrusted DLL loading in MVP. Algorithm descriptor: stable ID, version, capability (transform/decompose/fit/predict), required sampling assumptions, option schema, output schema. Unsupported input must fail explicitly.

Public mathematical features are independent capabilities. Hosts may use each capability alone or compose features explicitly; TensorSpace does not prescribe a pipeline or add an application-specific orchestration layer. Document each actual prerequisite, input/output mapping, unit, resource requirement, and failure contract at the feature boundary. Integration examples are demonstrations, not the public API's required workflow.

## Contract tests
Every algorithm must pass finite-output checks, determinism under fixed seed, input immutability, bounds/cancellation, documented unit behavior, serialization of metadata, and at least one known-answer test.

## Foundation hardening notes (T0.1)
- `SampledSeries` separates missing-observation (`NaN`) policy from infinite-value policy; callers must choose each explicitly where non-default behavior is needed.
- `TimeAxis` uniform-only members throw for timestamped axes; callers should branch with explicit axis checks (for example `TryGetUniformSampleInterval`).
- `NumericResult<T>` uses guarded access semantics: success values and failure payloads are accessed only in their valid state, with `TryGet*` helpers for branch-safe code.

## Future expansion
Matrix/tensor primitives, ODE solvers, stochastic simulation, wavelets, symbolic regression and physics-specific models should be optional modules with separate performance and numerical correctness suites.
