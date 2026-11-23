# Integration Boundaries and Execution

## Dependency graph
```text
Aetherion.Desktop / Aetherion.Cli / (future Api, Web)
                |
       Aetherion.Application
          /            \
Aetherion.Research   Infrastructure adapters
          |
     Aetherion.Analysis ----> TensorSpace packages
          |
     Aetherion.Domain
```
This is a conceptual graph; enforce dependencies via project references and architecture tests. TensorSpace must have no Aetherion references.

## Integration version policy
Initially use local source/project references or pinned internal packages in separate repos; choose one and document in an ADR. Before release, publish versioned TensorSpace NuGet artifacts and pin Aetherion dependency versions. Include model, data, preprocessing and binary versions in all experiment outputs.

## Research workflow
Offline fixture -> CLI experiment config -> validated data snapshot -> training-only transformations -> TensorSpace harmonic fitting -> Aetherion forecast conversion -> walk-forward evaluation -> JSON/CSV/Markdown report. Local LLM may write code, but numerical reference fixtures and tests are authoritative.

## Agent implementation rules
- Work milestone-by-milestone; do not scaffold all deferred products.
- Keep math engine finance-agnostic; no SQL/HTTP/UI in TensorSpace.
- Never introduce future information into a fit; include explicit leakage regression tests.
- Preserve existing public contracts unless ADR and migration plan approved.
- Run tests and provide commit-level summary, failing tests, and updated migration log.
- No performance or financial claims without reproducible holdout evidence.
