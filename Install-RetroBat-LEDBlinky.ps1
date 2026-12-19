<#
  Installs the RetroBat -> LEDBlinky hooks.

  What it does:
    * copies ledblinky-hook.ps1 and ledblinky-hook.json into  <RetroBat>\emulationstation\.emulationstation\scripts\_ledblinky\
    * creates a tiny  ledblinky-nowait.bat  in the  game-start  and  game-end  script folders
      (-Experimental also adds game-selected, system-selected, startup and quit)

  Run it with Install.bat (double-click), or:
    powershell -ExecutionPolicy Bypass -File .\Install-RetroBat-LEDBlinky.ps1 -RetroBatPath C:\RetroBat -LEDBlinkyPath C:\LEDBlinky
  Remove everything it added with  -Uninstall.
#>
param(
    [string]$RetroBatPath = '',
    [string]$LEDBlinkyPath = '',
    [switch]$Experimental,
    [switch]$Uninstall
)

$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot 'hook'

function Ask-Folder([string]$Question, [string]$Default) {
    $answer = Read-Host ("{0} [{1}]" -f $Question, $Default)
    if ([string]::IsNullOrWhiteSpace($answer)) { return $Default }
    return $answer.Trim().Trim('"')
}

if (-not $RetroBatPath) {
    $guess = 'C:\RetroBat'
    if (-not (Test-Path $guess)) { $guess = (Join-Path $env:USERPROFILE 'RetroBat') }
    $RetroBatPath = Ask-Folder 'Where is RetroBat installed?' $guess
}
$scripts = Join-Path $RetroBatPath 'emulationstation\.emulationstation\scripts'
$shared  = Join-Path $scripts '_ledblinky'

$events = @('game-start', 'game-end')
if ($Experimental) { $events += @('game-selected', 'system-selected', 'startup', 'quit') }
$allEvents = @('game-start', 'game-end', 'game-selected', 'system-selected', 'startup', 'quit')

if ($Uninstall) {
    foreach ($e in $allEvents) {
        $f = Join-Path (Join-Path $scripts $e) 'ledblinky-nowait.bat'
        if (Test-Path $f) { Remove-Item $f -Force; Write-Host "Removed $f" }
    }
    if (Test-Path $shared) {
        Write-Host "Left $shared in place (it holds your config and log). Delete it yourself if you want it gone."
    }
    return
}

if (-not (Test-Path $RetroBatPath)) { throw "RetroBat folder not found: $RetroBatPath" }
if (-not (Test-Path (Join-Path $RetroBatPath 'emulationstation'))) {
    throw "That does not look like a RetroBat folder (no 'emulationstation' folder inside): $RetroBatPath"
}

if (-not $LEDBlinkyPath) {
    $LEDBlinkyPath = Ask-Folder 'Where is LEDBlinky installed (folder or LEDBlinky.exe)?' 'C:\LEDBlinky'
}
$exe = $LEDBlinkyPath
if ((Test-Path $LEDBlinkyPath) -and (Get-Item $LEDBlinkyPath).PSIsContainer) { $exe = Join-Path $LEDBlinkyPath 'LEDBlinky.exe' }
if (-not (Test-Path $exe)) {
    Write-Warning "LEDBlinky.exe was not found at $exe. The hooks will be installed anyway; fix LEDBlinkyExe in the config afterwards."
}

New-Item -ItemType Directory -Force -Path $shared | Out-Null
Copy-Item -Path (Join-Path $src 'ledblinky-hook.ps1') -Destination $shared -Force

$cfgDest = Join-Path $shared 'ledblinky-hook.json'
if (Test-Path $cfgDest) {
    Write-Host "Keeping your existing config: $cfgDest"
}
else {
    $text = Get-Content -Path (Join-Path $src 'ledblinky-hook.json') -Raw
    $text = $text.Replace('C:\\LEDBlinky\\LEDBlinky.exe', ($exe -replace '\\', '\\'))
    Set-Content -Path $cfgDest -Value $text -Encoding UTF8
    Write-Host "Wrote config: $cfgDest"
}

foreach ($e in $events) {
    $dir = Join-Path $scripts $e
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    $bat = @(
        '@echo off',
        'rem Calls the shared LEDBlinky hook. Never blocks or fails the game launch.',
        ('powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "%~dp0..\_ledblinky\ledblinky-hook.ps1" -EventName ' + $e + ' %*'),
        'exit /b 0'
    ) -join "`r`n"
    Set-Content -Path (Join-Path $dir 'ledblinky-nowait.bat') -Value $bat -Encoding ASCII
    Write-Host "Installed hook: $e\ledblinky-nowait.bat"
}

Write-Host ''
Write-Host 'Done. Restart RetroBat, launch a game, then open:'
Write-Host "  $shared\ledblinky-hook.log"
