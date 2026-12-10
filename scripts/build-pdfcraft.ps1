# Builds the PDF engine of the Vprint Editor: PdfCraft (MIT OR Apache-2.0), pinned to one commit.
# About 30 minutes the first time. Result: apps/desktop/src-tauri/binaries/pdfcraft-cli.exe
$ErrorActionPreference = 'Stop'
$commit = 'deb20c391c1068e6482885b698a6f564d80c5472'
$work = Join-Path $env:TEMP 'vprint-pdfcraft'
$dest = Join-Path $PSScriptRoot '..\apps\desktop\src-tauri\binaries'
if (-not (Test-Path $work)) { git clone https://github.com/storytold/pdfcraft $work }
git -C $work fetch --quiet origin
git -C $work checkout --quiet $commit
Push-Location $work
cargo build --release -p pdfcraft-cli
Pop-Location
New-Item -ItemType Directory -Force $dest | Out-Null
Copy-Item (Join-Path $work 'target\release\pdfcraft-cli.exe') (Join-Path $dest 'pdfcraft-cli.exe') -Force
Write-Host "Done -> $dest\pdfcraft-cli.exe"
