# Native WPF development artifact: per-user Setup.exe.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$project = Join-Path $PSScriptRoot 'GameLingo.Windows/GameLingo.Windows.csproj'
$dist = Join-Path $root 'native-test-dist'
$stage = Join-Path $dist 'GameLingo'
$smoke = Join-Path $root 'native-test-smoke'
$version = (Get-Content (Join-Path $root 'shared/version.json') -Raw | ConvertFrom-Json).version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid version' }
foreach ($dir in @($dist,$smoke)) {
    if (Test-Path $dir) { Remove-Item $dir -Recurse -Force }
    New-Item -ItemType Directory $dir | Out-Null
}
# The existing fetch script pins upstream revision and verifies each Git blob hash.
& (Join-Path $PSScriptRoot 'fetch-models.ps1')
dotnet publish $project -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -p:PublishTrimmed=false -p:NuGetAudit=true -p:NuGetAuditMode=all "-p:Version=$version" -o $stage
if ($LASTEXITCODE -ne 0) { throw 'Native publish failed' }
# Record exact restored NuGet package identities, including transitive packages.
# Do not copy project.assets.json itself (it can contain machine-local paths).
$assets = Get-Content (Join-Path $PSScriptRoot 'GameLingo.Windows/obj/project.assets.json') -Raw | ConvertFrom-Json
$packages = @($assets.libraries.PSObject.Properties | Where-Object { $_.Value.type -eq 'package' } |
    Sort-Object Name | ForEach-Object {
        $identity = $_.Name -split '/', 2
        [ordered]@{ id = $identity[0]; version = $identity[1]; sha512 = $_.Value.sha512 }
    })
if ($packages.Count -eq 0) { throw 'Missing resolved NuGet package inventory' }
[ordered]@{ scope = 'Resolved NuGet packages; not a complete native/runtime SBOM'; packages = $packages } |
    ConvertTo-Json -Depth 5 | Set-Content (Join-Path $stage 'WindowsNuGetPackages.json') -Encoding utf8
$exe = Join-Path $stage 'GameLingo.Windows.exe'
$required = @('GameLingo.ico','GameLingo.Windows.exe','GameLingo.Windows.dll','GameLingo.Core.dll','coreclr.dll','PresentationFramework.dll','GameLingoReleaseNotes.json','WindowsNuGetPackages.json','LICENSE','ATTRIBUTION.md','licenses/Translumo-Apache-2.0.txt','licenses/Vortice-MIT.txt','tessdata/LICENSE')
$required += @('eng','deu','fra','spa','ita','por') | ForEach-Object { "tessdata/$_.traineddata" }
foreach ($item in $required) {
    if (!(Test-Path (Join-Path $stage $item) -PathType Leaf)) { throw "Missing published file: $item" }
}
# Test real OCR initialization and fallback with synthetic pixels in the final package.
$ocrProcess = Start-Process $exe -ArgumentList '--ocr-startup-smoke-test' -WorkingDirectory $smoke -PassThru
if (!$ocrProcess.WaitForExit(90000)) { $ocrProcess.Kill(); throw 'Packaged OCR startup smoke timeout' }
if ($ocrProcess.ExitCode -ne 0) {
    $ocrError = Join-Path $smoke 'GameLingo-OCR-error.txt'
    if (Test-Path $ocrError) { Get-Content $ocrError }
    throw 'Packaged OCR startup smoke failed'
}
# The staged candidate, not the build-tree executable, must start and render.
$process = Start-Process $exe -ArgumentList '--ui-smoke-test' -WorkingDirectory $smoke -PassThru
if (!$process.WaitForExit(90000)) { $process.Kill(); throw 'Published app smoke timeout' }
if ($process.ExitCode -ne 0) {
    $errorFile = Join-Path $smoke 'GameLingo-UI-error.txt'
    if (Test-Path $errorFile) { Get-Content $errorFile }
    throw 'Published app smoke failed'
}
foreach ($image in @('GameLingo-UI.png','GameLingo-UI-en.png','GameLingo-UI-sk.png')) {
    if (!(Test-Path (Join-Path $smoke $image))) { throw "Missing published app screenshot: $image" }
}
$commit = (& git -C $root rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0) { throw 'Cannot identify source commit' }
$readme = @"
GameLingo Windows $version — TEST / x64
Commit: $commit

Spusťte GameLingo-Windows-x64-Setup.exe a po instalaci otevřete GameLingo z nabídky Start.
Instalátor obsahuje všechny knihovny a .NET runtime.
V Nastavení vyberte zdroj snímání a povolte online překlad.
Pro automatický režim je nutný GPU a jazykový balíček Windows OCR.
Standardní režim má záložní modely Tesseract. Výchozí zkratka zastavení: Ctrl+Alt+F8 (změna v Nastavení).
Testujte v okně nebo borderless fullscreen.
Profily: %LOCALAPPDATA%\GameLingo\Windows\profiles.json.
Toto je nepodepsaný vývojový balíček, nikoliv schválené veřejné vydání.
SHA-256 ověřuje integritu, nikoliv podpis vydavatele.
Skutečný výkon, překryv, OCR a překlad ve hře musí projít fyzickým testem.
Nezobrazujte citlivý obsah při OCR celé obrazovky.
Zdroj: https://github.com/CaseyCZ/GameLingo/tree/$commit
"@
Set-Content (Join-Path $stage 'START-HERE.txt') $readme -Encoding utf8
# Package inventory including runtime and native files. No captured user data.
$files = @(Get-ChildItem $stage -File -Recurse | Sort-Object FullName | ForEach-Object {
    [ordered]@{ path = [IO.Path]::GetRelativePath($stage,$_.FullName).Replace('\','/'); bytes=$_.Length; sha256=(Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant() }
})
[ordered]@{ version=$version; commit=$commit; run=$env:GITHUB_RUN_ID; architecture='win-x64'; selfContained=$true; developmentOnly=$true; files=$files } |
    ConvertTo-Json -Depth 5 | Set-Content (Join-Path $stage 'WindowsNativeProvenance.json') -Encoding utf8
# Compile and exercise the installer using the exact verified publish stage.
& (Join-Path $PSScriptRoot 'build-installer.ps1') -Stage $stage -Output $dist -Version $version -Smoke $smoke
$setup = Join-Path $dist 'GameLingo-Windows-x64-Setup.exe'
# Sidecar for CI only: bind the tested installer bytes to source, run and payload.
[ordered]@{
    version=$version; commit=$commit; run=$env:GITHUB_RUN_ID; architecture='win-x64'
    selfContained=$true; developmentOnly=$true; installer='GameLingo-Windows-x64-Setup.exe'
    bytes=(Get-Item $setup).Length; sha256=(Get-FileHash $setup -Algorithm SHA256).Hash.ToLowerInvariant()
    payloadInventorySha256=(Get-FileHash (Join-Path $stage 'WindowsNativeProvenance.json') -Algorithm SHA256).Hash.ToLowerInvariant()
} | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $dist 'WindowsInstallerProvenance.json') -Encoding utf8
