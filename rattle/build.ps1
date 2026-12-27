$ErrorActionPreference = 'Stop'
$source = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'timer.rt') -Encoding UTF8
if ($source[0] -ne '#![dialect(Rust)]') {
    throw 'The Windows compatibility build requires the Rattle Rust dialect.'
}

# rustc already uses this dialect. Omit only the Rattle crate attribute.
Write-Host 'Building the Windows compatibility executable with rustc'
$output = Join-Path $PSScriptRoot 'timer.exe'
$source | Select-Object -Skip 1 | rustc --edition 2024 --crate-name timer -O -C panic=abort -C overflow-checks=yes -C target-feature=+crt-static -C strip=symbols -o $output -
if ($LASTEXITCODE -ne 0) { throw "rustc failed with exit code $LASTEXITCODE" }
