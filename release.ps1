param([string]$Version="1.0.0")
$ErrorActionPreference="Stop"
Set-Location $PSScriptRoot
if ($Version -notmatch '^\d+\.\d+\.\d+$') {throw 'Expected x.y.z'}
$compiler = Get-Item "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe","${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
if (!$compiler) {throw 'Install Inno Setup 6'}
& ./blood/build.ps1
$stage = Join-Path $PSScriptRoot ("dist/release-"+[guid]::NewGuid())
$payload = "$stage/Pomidorka"
dotnet publish desktop/Pomodoro.csproj --source https://api.nuget.org/v3/index.json -c Release -r win-x64 --self-contained true -p:Version=$Version -p:DebugType=None -o $payload
if ($LASTEXITCODE) {throw 'Publish failed'}
Copy-Item index.html,timer.js,palette.js,dropdown.js,dropdown.css,polish.css,assets,images $payload -Recurse
Copy-Item blood/bin/timer.exe $payload
Set-Content "$payload/engine.txt" Blood -Encoding ascii
$licenses = New-Item -ItemType Directory "$payload/licenses"
Copy-Item "$env:TEMP/pomodoro-blood-0.0.24/LICENSE" "$licenses/Blood.txt"
Copy-Item "$env:TEMP/pomodoro-blood-0.0.24/THIRD-PARTY-NOTICES.md","$env:TEMP/pomodoro-blood-0.0.24/UNICODE-LICENSE.txt" $licenses
$packages = if ($env:NUGET_PACKAGES) {$env:NUGET_PACKAGES} else {"$HOME/.nuget/packages"}
$runtime=(Get-Content "$payload/Pomodoro.runtimeconfig.json" -Raw | ConvertFrom-Json).runtimeOptions.includedFrameworks[0].version
Copy-Item "$packages/microsoft.netcore.app.runtime.win-x64/$runtime/*.txt" $licenses
Copy-Item "$packages/microsoft.windowsdesktop.app.runtime.win-x64/$runtime/LICENSE" "$licenses/Desktop.txt"
$wv=([xml](Get-Content desktop/Pomodoro.csproj -Raw)).Project.ItemGroup.PackageReference | Where-Object Include -eq Microsoft.Web.WebView2
foreach($file in 'LICENSE.txt','NOTICE.txt'){Copy-Item "$packages/microsoft.web.webview2/$($wv.Version)/$file" "$licenses/WebView2-$file"}
$bootstrap='dist/MicrosoftEdgeWebview2Setup.exe'
curl.exe -fsSL --retry 2 'https://go.microsoft.com/fwlink/p/?LinkId=2124703' -o $bootstrap
if ($LASTEXITCODE) {throw 'Bootstrapper download failed'}
$sig=Get-AuthenticodeSignature $bootstrap
if ($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notlike 'CN=Microsoft Corporation,*') {throw 'Invalid bootstrapper signature'}
& $compiler.FullName /Qp "/DVersion=$Version" "/DPayload=$payload" setup.iss
if ($LASTEXITCODE) {throw 'Installer compilation failed'}
$base="dist/Pomidorka-$Version"
tar.exe -a -cf "$base-Portable-x64.zip" -C $stage Pomidorka
if ($LASTEXITCODE) {throw 'Archive failed'}
Get-FileHash "$base-Setup-x64.exe","$base-Portable-x64.zip" | ForEach-Object {"$($_.Hash.ToLower())  $(Split-Path $_.Path -Leaf)"} | Set-Content dist/SHA256SUMS.txt -Encoding ascii
