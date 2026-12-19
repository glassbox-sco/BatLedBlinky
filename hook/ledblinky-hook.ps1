<#
  RetroBat / EmulationStation -> LEDBlinky bridge.

  Called by the tiny .bat files in RetroBat's script folders:
      ledblinky-hook.ps1 -EventName game-start <whatever EmulationStation passes>

  It works out the ROM name and system from those arguments, turns the system into the "emulator"
  name LEDBlinky knows, and runs LEDBlinky.exe with the documented command line:

      game start      LEDBlinky.exe "<rom>" "<emulator>"
      game stop       LEDBlinky.exe 4
      game selected   LEDBlinky.exe 9 "<rom>" "<emulator>"     (experimental event)
      list change     LEDBlinky.exe 8 "<emulator>"             (experimental event)
      front end start LEDBlinky.exe 1                          (experimental event)
      front end quit  LEDBlinky.exe 2                          (experimental event)

  Colours and fallback colours are NOT handled here: they are defined in LEDBlinky itself
  (Controls Editor). This script only tells LEDBlinky what is starting.

  It never blocks or fails a game launch: every error is logged and the script exits 0.
  Compatible with Windows PowerShell 5.1.
#>
param(
    [Parameter(Mandatory = $true)][string]$EventName,
    [switch]$DryRun,
    [Parameter(ValueFromRemainingArguments = $true)][string[]]$Rest
)

$ErrorActionPreference = 'Stop'
$here    = Split-Path -Parent $MyInvocation.MyCommand.Path
$cfgPath = Join-Path $here 'ledblinky-hook.json'
$logPath = Join-Path $here 'ledblinky-hook.log'
$script:LogEnabled = $true
$script:LogMaxKB   = 512

function Write-Log([string]$Message) {
    if ($DryRun) { Write-Host $Message }
    if (-not $script:LogEnabled) { return }
    try {
        if ((Test-Path $logPath) -and ((Get-Item $logPath).Length -gt ($script:LogMaxKB * 1KB))) {
            Move-Item -Path $logPath -Destination ($logPath + '.old') -Force
        }
        $line = '{0}  {1}' -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $Message
        Add-Content -Path $logPath -Value $line -Encoding UTF8
    } catch { }   # logging must never break anything
}

function Get-MapValue($Object, [string]$Key) {
    if ($null -eq $Object -or [string]::IsNullOrEmpty($Key)) { return $null }
    foreach ($p in $Object.PSObject.Properties) {
        if ($p.Name -ieq $Key) { return [string]$p.Value }
    }
    return $null
}

function Test-Executableish([string]$Path) {
    $ext = [System.IO.Path]::GetExtension($Path).ToLowerInvariant()
    return @('.exe', '.bat', '.cmd', '.dll', '.ini', '.cfg', '.xml', '.json', '.lnk', '.ps1') -contains $ext
}

# Finds the ROM path, ROM name and system in whatever arguments EmulationStation sent.
# It does not depend on argument positions, because RetroBat does not document them.
function Get-GameInfo([string[]]$Arguments, $Cfg) {
    $romsName = [string]$Cfg.RomsFolderName
    if ([string]::IsNullOrEmpty($romsName)) { $romsName = 'roms' }

    $candidates = @()
    foreach ($raw in $Arguments) {
        if ([string]::IsNullOrWhiteSpace($raw)) { continue }
        $t = $raw.Trim().Trim('"')
        if ($t -match '[\\/]' -and [System.IO.Path]::HasExtension($t) -and -not (Test-Executableish $t)) {
            $candidates += $t
        }
    }

    $path = $null
    foreach ($c in $candidates) {                       # prefer a path that sits under ...\roms\<system>\
        $parts = $c -split '[\\/]'
        for ($i = 0; $i -lt ($parts.Length - 2); $i++) {
            if ($parts[$i] -ieq $romsName) { $path = $c; break }
        }
        if ($path) { break }
    }
    if (-not $path -and $candidates.Count -gt 0) { $path = $candidates[$candidates.Count - 1] }

    $rom = $null
    $system = $null
    if ($path) {
        $rom = [System.IO.Path]::GetFileNameWithoutExtension($path)
        $parts = $path -split '[\\/]'
        for ($i = 0; $i -lt ($parts.Length - 2); $i++) {
            if ($parts[$i] -ieq $romsName) { $system = $parts[$i + 1]; break }
        }
        if (-not $system -and $parts.Length -ge 2) { $system = $parts[$parts.Length - 2] }
    }

    if (-not $system) {                                 # no usable path: look for an argument that is a known system
        foreach ($raw in $Arguments) {
            $t = ([string]$raw).Trim().Trim('"')
            if ($t -and (Get-MapValue $Cfg.SystemToEmulator $t)) { $system = $t; break }
        }
    }

    return [pscustomobject]@{ Path = $path; Rom = $rom; System = $system }
}

function Get-EmulatorName([string]$System, $Cfg) {
    $mapped = Get-MapValue $Cfg.SystemToEmulator $System
    if ($mapped) { return $mapped }
    if ($System -and $Cfg.PassSystemAsEmulator) { return $System }
    return [string]$Cfg.FallbackEmulator
}

function Quote-Arg([string]$Value) {
    return '"' + ($Value -replace '"', '') + '"'
}

function Invoke-LedBlinky([string]$Exe, [string[]]$Parts) {
    $argLine = ($Parts -join ' ')
    Write-Log ('  -> LEDBlinky.exe ' + $argLine)
    if ($DryRun) { return }
    Start-Process -FilePath $Exe -ArgumentList $argLine -WorkingDirectory (Split-Path -Parent $Exe) -WindowStyle Hidden
}

try {
    if (-not (Test-Path $cfgPath)) { throw "Config file not found: $cfgPath" }
    $cfg = Get-Content -Path $cfgPath -Raw | ConvertFrom-Json

    if ($null -ne $cfg.Log)       { $script:LogEnabled = [bool]$cfg.Log }
    if ($null -ne $cfg.LogMaxKB)  { $script:LogMaxKB   = [int]$cfg.LogMaxKB }

    # Always record exactly what RetroBat sent: this is how we learn its argument order.
    $shown = @($Rest | ForEach-Object { '[' + $_ + ']' }) -join ' '
    Write-Log ('EVENT ' + $EventName + '  args: ' + $shown)

    $exe = [string]$cfg.LEDBlinkyExe
    if (-not $DryRun -and -not (Test-Path $exe)) { throw "LEDBlinky.exe not found at: $exe (fix LEDBlinkyExe in $cfgPath)" }

    $enabled = Get-MapValue $cfg.Events $EventName
    if ($enabled -ne $null -and $enabled -ieq 'False') {
        Write-Log '  -> event disabled in config, ignored'
        exit 0
    }

    switch ($EventName) {
        'game-start' {
            $g = Get-GameInfo $Rest $cfg
            $emu = Get-EmulatorName $g.System $cfg
            Write-Log ("  parsed: system='{0}' rom='{1}' emulator='{2}' path='{3}'" -f $g.System, $g.Rom, $emu, $g.Path)
            $rom = $g.Rom
            if (-not $rom -and $cfg.FallbackRom) {
                $rom = [string]$cfg.FallbackRom
                Write-Log "  no ROM found in the arguments, using FallbackRom '$rom'"
            }
            if (-not $rom) { Write-Log '  no ROM found, nothing sent to LEDBlinky'; break }
            $parts = @((Quote-Arg $rom))
            if ($emu) { $parts += (Quote-Arg $emu) }
            Invoke-LedBlinky $exe $parts
        }
        'game-end' {
            Invoke-LedBlinky $exe @('4')
        }
        'game-selected' {
            $g = Get-GameInfo $Rest $cfg
            $emu = Get-EmulatorName $g.System $cfg
            Write-Log ("  parsed: system='{0}' rom='{1}' emulator='{2}'" -f $g.System, $g.Rom, $emu)
            if (-not $g.Rom) { Write-Log '  no ROM found, nothing sent to LEDBlinky'; break }
            $parts = @('9', (Quote-Arg $g.Rom))
            if ($emu) { $parts += (Quote-Arg $emu) }
            Invoke-LedBlinky $exe $parts
        }
        'system-selected' {
            $g = Get-GameInfo $Rest $cfg
            $emu = Get-EmulatorName $g.System $cfg
            Write-Log ("  parsed: system='{0}' emulator='{1}'" -f $g.System, $emu)
            if ($emu) { Invoke-LedBlinky $exe @('8', (Quote-Arg $emu)) } else { Invoke-LedBlinky $exe @('8') }
        }
        'startup' { Invoke-LedBlinky $exe @('1') }
        'quit'    { Invoke-LedBlinky $exe @('2') }
        default   { Write-Log '  -> unknown event, ignored' }
    }
}
catch {
    Write-Log ('ERROR: ' + $_.Exception.Message)
}
exit 0
