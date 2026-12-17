$ErrorActionPreference = 'Stop'

$path = Join-Path $PSScriptRoot '../src/LumaToolKit/Defaults/Win10Tweaker.cmd'
$bytes = [IO.File]::ReadAllBytes($path)
$source = [Text.UTF8Encoding]::new($false, $true).GetString($bytes)
if (-not $source.StartsWith("<# : batch`r`n") -or $source -match '(?<!\r)\n' -or $source.Contains([char]11)) {
    throw 'The bundled script must remain BOM-free UTF-8 with CRLF.'
}
$tokens = $errors = $null
$ast = [System.Management.Automation.Language.Parser]::ParseInput($source, [ref]$tokens, [ref]$errors)
if ($errors.Count -ne 0) { throw ($errors | Out-String) }
function Assert([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
}
# Import only functions and the static catalog; never run interactive initialization or mutate Windows.
foreach ($statement in $ast.EndBlock.Statements) {
    if ($statement -is [System.Management.Automation.Language.FunctionDefinitionAst] -or
        $statement.Extent.Text.StartsWith('$Tweaks = @(')) {
        . ([ScriptBlock]::Create($statement.Extent.Text))
    }
}
Assert ($Tweaks.Count -eq 98) 'The ordinary catalog layout changed.'
$state = Get-Plan 43
Assert ($state.Desired.Value -ceq '-1') 'Unsigned DWORD bits must round trip.'
$state = Get-Plan 57
Assert ($state.Name -ceq '') 'Default registry value was not planned.'
# Fakes track individual mutation calls; on-disk journal operations are real.
$script:BackupDir = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString())
[IO.Directory]::CreateDirectory($script:BackupDir) | Out-Null
$script:BackupPath = Join-Path $script:BackupDir 'journal-v1.json'
$script:Machine = 'test-machine'
$script:UserSid = 'test-sid'
$script:Entries = @{}
$script:JournalUsable = $true
$script:Writes = 0
$script:FailAt = 2
function Get-Original($Item) { return @{Exists=$true; Kind='DWord'; Value='42'; MissingKeys=0} }
function Write-TweakState($Item, $State, [switch]$Restore) {
    Assert ([IO.File]::Exists($script:BackupPath)) 'Mutation occurred before journal persistence.'
    $journal = [IO.File]::ReadAllText($script:BackupPath) | ConvertFrom-Json
    Assert ($journal.Entries.'0'.Count -eq 8) 'The complete multi-value tweak was not snapshotted before mutation.'
    $script:Writes++
    if ($script:Writes -eq $script:FailAt) { throw 'Injected write failure.' }
    if ($Restore) { Assert ($State.Value -ceq '42') 'A guessed default replaced the original value.' }
}
function Expect-Failure([scriptblock]$Action, [string]$Message) {
    $caught = $false
    try { & $Action } catch { $caught=$true }
    Assert $caught $Message
}
try {
    Expect-Failure { Restore-Tweak 0 } 'Restore without a snapshot must fail closed.'
    Assert ($script:Writes -eq 0) 'Restore without a snapshot mutated a fake setting.'
    Expect-Failure { Apply-Tweak 0 } 'Partial failure should be surfaced.'
    Assert ($script:Writes -eq 2 -and $script:Entries.ContainsKey('0')) 'Partial failure cleared the snapshot.'
    $script:FailAt = 3
    Expect-Failure { Restore-Tweak 0 } 'Failed restoration should be surfaced.'
    Assert ($script:Entries.ContainsKey('0')) 'Failed restoration cleared the snapshot.'
    Restore-Tweak 0
    Assert ($script:Entries.Count -eq 0) 'Verified restoration did not retire the snapshot.'
    Assert ($script:Writes -eq 11) 'Restoration did not replay all eight exact values.'
    # Make the journal destination impossible without relying on process permissions.
    [IO.File]::Delete($script:BackupPath)
    [IO.Directory]::CreateDirectory($script:BackupPath) | Out-Null
    Expect-Failure { Apply-Tweak 0 } 'An unavailable journal should block apply.'
    Assert ($script:Writes -eq 11 -and -not $script:JournalUsable) 'An unavailable journal allowed a mutation.'
    Write-Output 'Fallback Tweaker isolated tests passed.'
} finally {
    [IO.Directory]::Delete($script:BackupDir, $true)
}
