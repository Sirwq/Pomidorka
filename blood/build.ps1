param([string]$Toolchain = "$env:TEMP\pomodoro-blood-0.0.24")

$ErrorActionPreference = 'Stop'
$previousPath = $env:PATH
$previousCpu = $env:BLOOD_CPU
Push-Location $PSScriptRoot
try {
    $compiler = Join-Path $Toolchain 'bin\blood.exe'
    if (-not (Test-Path -LiteralPath $compiler)) {
        $archive = Join-Path $Toolchain 'blood.zip'
        New-Item -ItemType Directory -Force $Toolchain | Out-Null
        $url = 'https://github.com/anomalyco/blood/releases/download/v0.0.24/blood-0.0.24-windows-x86_64.zip'
        curl.exe -fsSL --retry 2 -o $archive $url
        if ($LASTEXITCODE) { throw 'Blood download failed' }
        if ((Get-FileHash $archive -Algorithm SHA256).Hash -ne '4ccd1918b849cb54553112a2b00e8241a4e9b2b5f195dd6adef20937a86e1ab2') {
            throw 'Unexpected Blood archive SHA-256'
        }
        tar.exe -xf $archive -C $Toolchain
        if ($LASTEXITCODE) { throw 'Blood extraction failed' }
    }

    # Unity's WebGL module also ships Clang and the multi-driver LLD binary.
    if (-not ($env:BLOOD_CC -or (Get-Command clang.exe -ErrorAction SilentlyContinue))) {
        $clang = Get-Item "$env:ProgramFiles\LLVM\bin\clang.exe",
            "$env:ProgramFiles\Unity\Hub\Editor\*\Editor\Data\PlaybackEngines\WebGLSupport\BuildTools\Emscripten\llvm\clang.exe" `
            -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($clang) {
            $llvm = $clang.DirectoryName
            $env:PATH = "$llvm;$env:PATH"
            if (-not (Test-Path "$Toolchain\bin\lld-link.exe") -and
                -not (Test-Path "$llvm\lld-link.exe") -and (Test-Path "$llvm\lld.exe")) {
                Copy-Item "$llvm\lld.exe" "$Toolchain\bin\lld-link.exe"
            }
        }
    }
    $env:PATH = "$Toolchain\bin;$env:PATH"
    $env:BLOOD_CPU = 'x86-64'
    New-Item -ItemType Directory -Force bin | Out-Null
    foreach ($step in 'check', 'lint', 'test') {
        & $compiler $step
        if ($LASTEXITCODE) { throw "Blood $step failed" }
    }
    & $compiler build --release -o bin/timer.exe
    if ($LASTEXITCODE) { throw 'Blood build failed' }
} finally {
    $env:PATH = $previousPath
    $env:BLOOD_CPU = $previousCpu
    Pop-Location
}
