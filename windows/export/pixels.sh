#!/bin/bash
# Writes the Mac app's pixel theme to a file the Windows app can read. Needs macOS.
# Usage: windows/export/pixels.sh <output.json>
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
output="${1:?output file}"
tool="$(mktemp -d)/ExportPixels"

# Everything the Mac app is built from, except the files that are programs of their own.
sources=()
for file in "$here"/../../native/*.swift; do
  case "$(basename "$file")" in GenerateIcon.swift|test_*) continue ;; esac
  grep -q '^@main' "$file" || sources+=("$file")
done

swiftc -parse-as-library -suppress-warnings "${sources[@]}" "$here/ExportPixels.swift" -o "$tool"
"$tool" "$output"
