<#
.SYNOPSIS
    Regression tests for tools/Check-Mod.ps1 and tools/ModChecker.cs.

.DESCRIPTION
    Runs the checker against small fixture mods under tests/fixtures, using a fake game
    install, and compares the findings with the expected list. Needs no EU5 install.
    Exits 0 when every test passes, 1 otherwise.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$ToolsFolder = Split-Path -Parent $PSScriptRoot
$Fixtures = Join-Path $PSScriptRoot 'fixtures'
$FakeGame = Join-Path $Fixtures 'game'
$CheckScript = Join-Path $ToolsFolder 'Check-Mod.ps1'
$ExpectedCleanExit = 0
$ExpectedErrorExit = 1

# Every finding the broken fixture must produce, as "file|line|code". Nothing else may appear.
$ExpectedBrokenFindings = @(
    'in_game/common/scripted_effects/pa_fixture_effects.txt|6|undefined-modifier'
    'in_game/common/scripted_effects/pa_fixture_effects.txt|9|undefined-script'
    'in_game/common/scripted_effects/pa_fixture_effects.txt|11|variable-never-set'
    'in_game/common/scripted_effects/pa_fixture_effects.txt|13|undefined-event'
    'in_game/common/scripted_effects/pa_fixture_effects.txt|15|missing-loc'
    'in_game/common/scripted_effects/pa_fixture_extra_brace.txt|2|syntax'
    'in_game/common/scripted_effects/pa_fixture_unclosed.txt|1|syntax'
    'in_game/gui/pa_fixture.gui|4|missing-gfx'
    'in_game/gui/pa_fixture.gui|5|undefined-scripted-gui'
    'main_menu/common/static_modifiers/pa_fixture_modifiers.txt|2|missing-loc'
    'main_menu/localization/english/pa_fixture_l_english.yml|6|loc-duplicate'
    'main_menu/localization/english/pa_fixture_l_english.yml|7|loc-format'
    'main_menu/localization/english/pa_fixture_no_bom_l_english.yml|1|loc-format'
)

$script:Failures = 0

function Assert-True {
    param([bool]$Condition, [string]$Description)
    if ($Condition) {
        Write-Host "  PASS  $Description" -ForegroundColor Green
    }
    else {
        Write-Host "  FAIL  $Description" -ForegroundColor Red
        $script:Failures++
    }
}

function Invoke-Checker {
    <# Runs the checker API directly on a fixture mod and returns its findings. #>
    param([string]$ModFolder, [string[]]$OnlyFiles)
    $options = New-Object PaModCheck.CheckOptions
    $options.ModRoot = $ModFolder
    $options.VanillaRoots = [string[]]@((Join-Path $FakeGame 'game'))
    $options.UseCache = $false
    if ($OnlyFiles) { $options.OnlyFiles = $OnlyFiles }
    # Callers wrap the result in @() because PowerShell unrolls an empty list to $null.
    return [PaModCheck.Checker]::Run($options).Findings
}

function Invoke-CheckScript {
    <# Runs Check-Mod.ps1 in a child process, as a user would, and returns its exit code. #>
    param([string]$ModFolder)
    & powershell -NoProfile -ExecutionPolicy Bypass -File $CheckScript -ModPath $ModFolder -GamePath $FakeGame -NoCache *> $null
    return $LASTEXITCODE
}

if (-not ('PaModCheck.Checker' -as [type])) {
    Add-Type -TypeDefinition ([IO.File]::ReadAllText((Join-Path $ToolsFolder 'ModChecker.cs'))) -Language CSharp -ReferencedAssemblies 'System.Core'
}

Write-Host 'Broken fixture reports exactly the expected findings'
$brokenFindings = @(Invoke-Checker (Join-Path $Fixtures 'broken_mod'))
$actual = @($brokenFindings | ForEach-Object { '{0}|{1}|{2}' -f $_.File, $_.Line, $_.Code })
foreach ($expected in $ExpectedBrokenFindings) {
    Assert-True ($actual -contains $expected) "reports $expected"
}
foreach ($unexpected in ($actual | Where-Object { $ExpectedBrokenFindings -notcontains $_ })) {
    Assert-True $false "does not report $unexpected"
}

Write-Host 'Clean fixture reports nothing'
$cleanFindings = @(Invoke-Checker (Join-Path $Fixtures 'clean_mod'))
Assert-True ($cleanFindings.Count -eq 0) "no findings (got $($cleanFindings.Count))"

Write-Host 'OnlyFiles limits findings but not definitions'
$onlyGui = @(Invoke-Checker (Join-Path $Fixtures 'broken_mod') @('in_game/gui/pa_fixture.gui'))
Assert-True (@($onlyGui | Where-Object File -ne 'in_game/gui/pa_fixture.gui').Count -eq 0) 'only the named file is reported'
Assert-True ($onlyGui.Count -eq 2) "the named file keeps its 2 findings (got $($onlyGui.Count))"

Write-Host 'Check-Mod.ps1 exit codes'
Assert-True ((Invoke-CheckScript (Join-Path $Fixtures 'clean_mod')) -eq $ExpectedCleanExit) 'clean mod exits 0'
Assert-True ((Invoke-CheckScript (Join-Path $Fixtures 'broken_mod')) -eq $ExpectedErrorExit) 'mod with errors exits 1'

Write-Host ''
if ($script:Failures -gt 0) {
    Write-Host "$script:Failures test(s) failed." -ForegroundColor Red
    exit 1
}
Write-Host 'All tests passed.' -ForegroundColor Green
exit 0
