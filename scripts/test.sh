#!/usr/bin/env bash
# Runs the full test suite and the template validator.
set -euo pipefail

cd "$(dirname "$0")/.."

echo "==> Tests"
dotnet test

echo "==> Template validation"
dotnet run --project tools/GameStudio.TemplateValidator -- templates
