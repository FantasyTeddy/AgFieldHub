# ADR-0026: Licence checks

- Status: Accepted
- Date: 2026-11-15
- Supersedes: the checks in [ADR-0023](0023-dependency-licence-policy.md)

## Context

[ADR-0023](0023-dependency-licence-policy.md) defines which licences dependencies may use and chose Trivy to check them. Tests during project setup showed two gaps:

- Packages without a detectable licence passed silently, both on npm and for NuGet packages that only declare a licence URL.
- Trivy decides from `package.json` which npm packages are shipped. Vite bundles every imported package, including development dependencies, so a disallowed library could ship unchecked.

Options considered: extending the Trivy setup with a custom script, and tools that check exactly what is shipped.

## Decision

- **npm:** the frontend build checks every package in the bundle with rollup-plugin-license. The build fails for a disallowed licence or a package without a licence. The plugin writes the third-party notices for the frontend.
- **NuGet:** CI checks the host project and all its transitive packages with nuget-license. Licence URLs are mapped to licences where possible. The check fails for a disallowed or unknown licence.
- The allowed licences are listed once, in `.config/allowed-licences.json`. Exceptions are listed in `.config/licence-exceptions.json`, each with a reason.
- **Development-only dependencies** are checked by review, not automatically. The rules of ADR-0023 for them are unchanged.
- Trivy is no longer used.

## Consequences

- The check covers exactly what is shipped, including packages without licence information.
- The frontend notices are produced by the same build that checks them. The release workflow still has to add the notices for NuGet packages and the .NET runtime.
- A development-only dependency with an unsuitable licence is only noticed in review.
