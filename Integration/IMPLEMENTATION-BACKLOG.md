# Ordered Implementation Backlog

## Sprint 0 — Repository/bootstrap
- [ ] Create private TensorSpace and Aetherion repositories and branch protection.
- [ ] Create .NET 10 solutions, Directory.Build.props, nullable/analyzers, .editorconfig, CI, xUnit.
- [ ] Implement TensorSpace sampled series and time axis with unit validation.
- [ ] Add synthetic data generator and independent known-answer fixtures.
- [ ] Write architecture tests that prevent finance/infrastructure references in TensorSpace.

## Sprint 1 — TensorSpace spectrum
- [ ] Implement train-window detrending and windowing.
- [ ] Implement spectral estimate via vetted numerical dependency.
- [ ] Define candidate frequency detection, limits and diagnostics.
- [ ] Test aliasing, spectral leakage, noise, short series and missing-data rejection.

## Sprint 2 — TensorSpace harmonic fit
- [ ] Fit harmonic coefficients via QR/SVD least squares.
- [ ] Recover amplitude and phase with documented convention.
- [ ] Produce immutable fit snapshot, reconstruction and diagnostics.
- [ ] Add fit/predict contract and model/version metadata.

## Sprint 3 — Aetherion data + CLI
- [ ] Define instrument/bar/snapshot types and trading calendar.
- [ ] Load validated offline CSV fixtures; no paid provider dependency yet.
- [ ] Create JSON experiment config and CLI runner.
- [ ] Save reproducible forecasts and hashes; export CSV/JSON.

## Sprint 4 — Aetherion scientific baseline
- [ ] Implement random-walk and drift baselines.
- [ ] Integrate harmonic forecast adapter for 1/2/3/5 trading days.
- [ ] Walk-forward with training-only fitting and nested tuning.
- [ ] Compute MAE/RMSE/directional scores and comparison reports.
- [ ] Add leakage tests and negative-control experiments.
- [ ] Produce first limitations report and go/no-go decision.

## Acceptance gate for research v0.1
A single command reproduces the same historical experiment from a pinned fixture and configuration; report includes provenance, train/test dates, models, forecasts, actuals, failures, baseline comparisons and warnings. No desktop UI needed for this gate.

## Local LLM handoff prompt
"Implement only the next unchecked backlog item. Read README, both architectures, numerical spec and research protocol. Do not change public contracts without an ADR. Add known-answer tests, run the solution test suite, document any limitations, and update migration-log.md. Never use future observations during training."
