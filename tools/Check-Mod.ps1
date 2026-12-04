<#
.SYNOPSIS
    Checks Project Alexander for script, GUI and localization errors without launching EU5.

.DESCRIPTION
    Reports unbalanced braces, malformed or duplicate localization, and references to
    modifiers, scripted effects/triggers, scripted GUIs, events, variables, localization
    keys and images that neither the mod nor the base game defines. Vanilla definitions
    are cached in tools/.cache and rebuilt automatically when the game updates.

.PARAMETER ChangedOnly
    Report only findings in files changed since the last commit (plus new files).
    Definitions are still read from the whole mod and the game.

.PARAMETER GamePath
    EU5 install folder. Defaults to $env:EU5_GAME_PATH, then the default Steam folder.

.PARAMETER ModPath
    Mod folder to check. Defaults to the folder above this script.

.PARAMETER NoCache
    Rebuild the vanilla index without reading or writing the cache.

.PARAMETER NoWarnings
    Show errors only.

.EXAMPLE
    .\tools\Check-Mod.ps1 -ChangedOnly
#>
[CmdletBinding()]
param(
    [switch]$ChangedOnly,
    [string]$GamePath,
    [string]$ModPath,
    [switch]$NoCache,
    [switch]$NoWarnings
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$DefaultGamePath = 'C:\Program Files (x86)\Steam\steamapps\common\Europa Universalis V'
$CacheFileName = 'vanilla-index.txt'
$ExitClean = 0
$ExitErrorsFound = 1
$ExitSetupFailed = 2

function Resolve-GamePath {
    param([string]$Requested)
    foreach ($candidate in @($Requested, $env:EU5_GAME_PATH, $DefaultGamePath)) {
        if ($candidate -and (Test-Path -LiteralPath (Join-Path $candidate 'game'))) { return (Resolve-Path -LiteralPath $candidate).Path }
    }
    throw "EU5 install not found. Pass -GamePath or set EU5_GAME_PATH to the folder that contains 'game'."
}

function Get-VanillaRoots {
    param([string]$Game)
    $roots = @((Join-Path $Game 'game'), (Join-Path $Game 'jomini'), (Join-Path $Game 'clausewitz'))
    $dlcFolder = Join-Path $Game 'game\dlc'
    if (Test-Path -LiteralPath $dlcFolder) {
        $roots += @(Get-ChildItem -LiteralPath $dlcFolder -Directory | ForEach-Object { $_.FullName })
    }
    return $roots
}

function Get-ChangedFiles {
    param([string]$Repository)
    $changed = @(& git -C $Repository diff --name-only HEAD)
    if ($LASTEXITCODE -ne 0) { throw 'git diff failed; is the mod folder a git repository?' }
    $untracked = @(& git -C $Repository ls-files --others --exclude-standard)
    if ($LASTEXITCODE -ne 0) { throw 'git ls-files failed.' }
    return @($changed + $untracked | Where-Object { $_ })
}

function Import-Checker {
    if ('PaModCheck.Checker' -as [type]) { return }
    $source = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ModChecker.cs'))
    Add-Type -TypeDefinition $source -Language CSharp -ReferencedAssemblies 'System.Core'
}

function Write-Findings {
    param($Findings)
    foreach ($group in ($Findings | Group-Object File)) {
        Write-Host ''
        Write-Host $group.Name -ForegroundColor Cyan
        foreach ($finding in $group.Group) {
            $color = if ($finding.Severity -eq 'ERROR') { 'Red' } else { 'Yellow' }
            $location = ('{0,6}' -f $finding.Line)
            Write-Host ("  line{0}  {1,-7} {2,-22} {3}" -f $location, $finding.Severity, $finding.Code, $finding.Message) -ForegroundColor $color
        }
    }
}

try {
    if (-not $ModPath) { $ModPath = Split-Path -Parent $PSScriptRoot }
    $ModPath = (Resolve-Path -LiteralPath $ModPath).Path
    $game = Resolve-GamePath $GamePath
    Import-Checker

    $options = New-Object PaModCheck.CheckOptions
    $options.ModRoot = $ModPath
    $options.VanillaRoots = [string[]](Get-VanillaRoots $game)
    $options.CacheFile = Join-Path $PSScriptRoot (Join-Path '.cache' $CacheFileName)
    $options.UseCache = -not $NoCache
    if ($ChangedOnly) { $options.OnlyFiles = [string[]](Get-ChangedFiles $ModPath) }
}
catch {
    Write-Host "Check-Mod setup failed: $($_.Exception.Message)" -ForegroundColor Red
    exit $ExitSetupFailed
}

$timer = [Diagnostics.Stopwatch]::StartNew()
$result = [PaModCheck.Checker]::Run($options)
$findings = @($result.Findings | Where-Object { -not $NoWarnings -or $_.Severity -eq 'ERROR' })
Write-Findings $findings

$errorCount = @($findings | Where-Object Severity -eq 'ERROR').Count
$warningCount = $findings.Count - $errorCount
$scope = if ($ChangedOnly) { "$($options.OnlyFiles.Count) changed files" } else { 'whole mod' }
$vanillaSource = if ($result.VanillaFromCache) { 'cached' } else { 'indexed' }
Write-Host ''
Write-Host ("Checked {0} ({1} mod files; {2} game files {3}) in {4:N1}s: {5} errors, {6} warnings." -f `
    $scope, $result.ModFilesScanned, $result.VanillaFilesIndexed, $vanillaSource, $timer.Elapsed.TotalSeconds, $errorCount, $warningCount)
if ($errorCount -gt 0) { exit $ExitErrorsFound }
exit $ExitClean
