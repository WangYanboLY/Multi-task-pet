#!/bin/bash
# Writes the Mac app's themes and pets to a folder the Windows build can read.
# Usage: windows/export/export.sh <output folder>   (needs macOS)
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
output="${1:?output folder}"
tool="$(mktemp -d)/ExportLooks"

# Everything the Mac app is built from, except the files that are programs of their own.
sources=()
for file in "$here"/../../native/*.swift; do
  case "$(basename "$file")" in GenerateIcon.swift|test_*) continue ;; esac
  grep -q '^@main' "$file" || sources+=("$file")
done

swiftc -parse-as-library -O "${sources[@]}" "$here/ExportLooks.swift" -o "$tool"
rm -rf "$output"
mkdir -p "$output"
"$tool" "$output"
