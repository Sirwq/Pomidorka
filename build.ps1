param([ValidateSet("Blood","Rattle-Rust","Both")] [string] $Variant="Blood", [switch] $Smoke)
$ErrorActionPreference="Stop"
Set-Location $PSScriptRoot
dotnet publish desktop/Pomodoro.csproj --source https://api.nuget.org/v3/index.json -c Release -o dist/host -p:DebugType=None
if ($LASTEXITCODE) {throw 'Host build failed'}
$engines = @{"Blood"="blood/bin/timer.exe";"Rattle-Rust"="rattle/timer.exe"}
foreach ($name in $engines.Keys) {
  if ($Variant -ne "Both" -and $name -ne $Variant) {continue}
  $dir="dist/$name"
  $open = Get-Process -Name Pomodoro -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Path
  if ($open -contains (Join-Path $PSScriptRoot "$dir/Pomodoro.exe")) {
    $dir = "dist/updated/$name"
    Write-Host "Keeping the running app open. Building in $dir"
  }
  New-Item -ItemType Directory -Force $dir | Out-Null
  Copy-Item dist/host/* $dir -Recurse -Force
  Copy-Item index.html,timer.js,palette.js,dropdown.js,dropdown.css,polish.css,assets,images $dir -Recurse -Force
  Copy-Item $engines[$name] "$dir/timer.exe" -Force
  Set-Content "$dir/engine.txt" $name -Encoding ascii
  if ($Smoke) {
    $proc=Start-Process -FilePath "$dir/Pomodoro.exe" -ArgumentList '--smoke' -WindowStyle Hidden -PassThru
    if (!$proc.WaitForExit(30000)) { $proc.Kill(); throw "Timeout $name" }
    Get-Content "$dir/smoke.log" -Encoding utf8
    if ($proc.ExitCode -ne 0) {throw "Smoke failed for $name"}
    Remove-Item -LiteralPath "$dir/smoke.log"
  }
  Compress-Archive -Path $dir -DestinationPath "dist/Pomodoro-$name.zip" -Force
}
