param(
    [Parameter(Mandatory=$true)][string]$Stage,
    [Parameter(Mandatory=$true)][string]$Output,
    [Parameter(Mandatory=$true)][string]$Version,
    [Parameter(Mandatory=$true)][string]$Smoke
)
$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid installer version' }
$compiler = Get-Command ISCC.exe -ErrorAction SilentlyContinue
$iscc = if ($compiler) { $compiler.Source } else { Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe' }
if (!(Test-Path $iscc -PathType Leaf)) { throw 'Inno Setup 6 compiler required' }
& $iscc "/DAppVersion=$Version" "/DStageDir=$Stage" "/DOutputDir=$Output" (Join-Path $PSScriptRoot 'GameLingo.iss')
if ($LASTEXITCODE -ne 0) { throw 'Installer compilation failed' }
$setup = Join-Path $Output 'GameLingo-Windows-x64-Setup.exe'
if (!(Test-Path $setup -PathType Leaf)) { throw 'Missing Setup.exe' }
# Only test installation/uninstallation in disposable CI, never on a developer PC.
if ($env:GITHUB_ACTIONS -eq 'true') {
    $target = Join-Path $Smoke 'Installed GameLingo'
    $key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\CaseyCZ.GameLingo.Windows_is1'
    $shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'GameLingo.lnk'
    if ((Test-Path $target) -or (Test-Path $key) -or (Test-Path $shortcut)) { throw 'Installer smoke requires clean runner' }
    $data = Join-Path $env:LOCALAPPDATA 'GameLingo\Windows'
    New-Item -ItemType Directory -Force $data | Out-Null
    $marker = Join-Path $data ("installer-smoke-" + [Guid]::NewGuid().ToString('N') + '.txt')
    Set-Content $marker 'preserve user settings' -Encoding ascii
    $markerHash = (Get-FileHash $marker).Hash
    function Invoke-Setup {
        param([string]$File,[string[]]$Arguments)
        $proc = Start-Process $File -ArgumentList $Arguments -PassThru
        if (!$proc.WaitForExit(180000)) { $proc.Kill(); throw "Installer process timeout: $File" }
        if ($proc.ExitCode -ne 0) { throw "Installer exit $($proc.ExitCode): $File" }
    }
    function Assert-Installed {
        $exe = Join-Path $target 'GameLingo.Windows.exe'
        foreach ($file in (Get-ChildItem $Stage -File -Recurse)) {
            $relative = [IO.Path]::GetRelativePath($Stage,$file.FullName)
            $installed = Join-Path $target $relative
            if (!(Test-Path $installed -PathType Leaf) -or (Get-FileHash $installed).Hash -ne (Get-FileHash $file.FullName).Hash) {
                throw "Installed payload mismatch: $relative"
            }
        }
        if (!(Test-Path $key) -or !(Test-Path $shortcut)) { throw 'Missing uninstall registration or Start menu shortcut' }
        $entry = Get-ItemProperty $key
        if ($entry.DisplayVersion -ne $Version) { throw 'Wrong installed version' }
        $shell = New-Object -ComObject WScript.Shell
        if ($shell.CreateShortcut($shortcut).TargetPath -ne $exe) { throw 'Invalid Start menu target' }
        if ((Get-FileHash $marker).Hash -ne $markerHash) { throw 'User data changed' }
    }
    try {
        $args = @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/NOCLOSEAPPLICATIONS','/TASKS=""',('/DIR="' + $target + '"'))
        Invoke-Setup $setup $args
        Assert-Installed
        $exe = Join-Path $target 'GameLingo.Windows.exe'
        $proc = Start-Process $exe -ArgumentList '--ui-smoke-test' -WorkingDirectory $target -PassThru
        if (!$proc.WaitForExit(90000)) { $proc.Kill(); throw 'Installed app smoke timeout' }
        if ($proc.ExitCode -ne 0) {
            $log = Join-Path $target 'GameLingo-UI-error.txt'
            if (Test-Path $log) { Get-Content $log }
            throw 'Installed app smoke failed'
        }
        # Reinstall exact candidate and verify payload + settings survive.
        Invoke-Setup $setup $args
        Assert-Installed
        $uninstaller = (Get-ItemProperty $key).UninstallString.Trim('"')
        if (!(Test-Path $uninstaller -PathType Leaf) -or !([IO.Path]::GetFullPath($uninstaller).StartsWith($target+'\',[StringComparison]::OrdinalIgnoreCase))) { throw 'Invalid uninstaller path' }
        Invoke-Setup $uninstaller @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART')
        if ((Test-Path $key) -or (Test-Path $shortcut) -or (Test-Path $exe)) { throw 'Uninstall incomplete' }
        if ((Get-FileHash $marker).Hash -ne $markerHash) { throw 'Uninstall changed user settings' }
    } finally { Remove-Item $marker -ErrorAction SilentlyContinue }
}
$hash = (Get-FileHash $setup -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content ($setup+'.sha256') "$hash  GameLingo-Windows-x64-Setup.exe" -Encoding ascii
Write-Host "Installer: $setup"
