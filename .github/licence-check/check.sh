#!/usr/bin/env bash
# Checks the licences of all NuGet and npm dependencies (ADR-0023).
# Requires Trivy, restored NuGet packages (dotnet restore) and the npm lock files.
set -euo pipefail

cd "$(dirname "$0")/../.."
dir=".github/licence-check"
common=(--scanners license --exit-code 1 --ignorefile "$dir/exceptions.yaml"
  --skip-dirs "**/bin" --skip-dirs "**/obj" --skip-dirs "**/node_modules" --skip-dirs artifacts)

echo "Shipped dependencies (src/ and the frontend's production dependencies):"
trivy fs "${common[@]}" --config "$dir/shipped.yaml" --skip-dirs tests \
  --severity UNKNOWN,MEDIUM,HIGH,CRITICAL .

echo "Development-only dependencies:"
trivy fs "${common[@]}" --config "$dir/development.yaml" --include-dev-deps \
  --severity UNKNOWN,CRITICAL .
