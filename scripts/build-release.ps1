# Builds the Vprint Windows setup and puts it in E:\Software\PDF\Builds\v<version>\
#   powershell -ExecutionPolicy Bypass -File scripts\build-release.ps1
# Every build or release goes to the Builds folder at the root of the repository.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$conf = Get-Content "$root\apps\desktop\src-tauri\tauri.conf.json" -Raw | ConvertFrom-Json
$ver = $conf.version
$out = Join-Path $root "Builds\v$ver"

Push-Location "$root\apps\desktop"
try {
    npx tauri build --bundles nsis
    if ($LASTEXITCODE -ne 0) { throw "tauri build failed ($LASTEXITCODE)" }
} finally { Pop-Location }

$exe = Get-ChildItem "$root\target\release\bundle\nsis\*_${ver}_*-setup.exe" | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $exe) { throw "No setup for version $ver was made" }
New-Item -ItemType Directory -Force $out | Out-Null
Copy-Item $exe.FullName $out -Force
$dest = Join-Path $out $exe.Name
$hash = (Get-FileHash $dest -Algorithm SHA256).Hash.ToLower()
"$hash  $($exe.Name)" | Set-Content -NoNewline -Encoding ascii "$dest.sha256"
Copy-Item "$root\target\release\unikit-desktop.exe" (Join-Path $out "Vprint-$ver-portable.exe") -Force
foreach ($f in "pdfium.dll", "pdfcraft-cli.exe") { Copy-Item "$root\apps\desktop\src-tauri\binaries\$f" $out -Force }
"Built $($exe.Name) ($([math]::Round($exe.Length / 1MB, 1)) MB) -> $out"
