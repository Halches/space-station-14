[CmdletBinding()]
param(
    [ValidateSet('client', 'server')] [string] $Role = 'server',
    [int] $Port = 12215,
    [ValidateRange(1, 10000)] [int] $Tail = 100,
    [string] $Filter,
    [switch] $Errors
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
if (!$PSBoundParameters.ContainsKey('Port') -and (Test-Path -LiteralPath (Join-Path $repo 'local-profile.json'))) {
    $Port = (Get-Content -LiteralPath (Join-Path $repo 'local-profile.json') -Raw | ConvertFrom-Json).port
}
$checkRoot = (Resolve-Path -LiteralPath (Join-Path $repo '../events/chernobyl-prototype-repair')).Path
$log = Join-Path $checkRoot "client-check-$Role.log"
if ($Role -eq 'server' -and !$Errors) {
    $log = (Get-ChildItem -LiteralPath (Join-Path $repo 'bin/Content.Server/logs') -Filter '*.txt' |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
}
if ($Errors) { $log = Join-Path $checkRoot "client-check-$Role.err" }
$lines = Get-Content -LiteralPath $log -Tail $Tail
if ($Filter) { $lines | Select-String -SimpleMatch -Pattern $Filter | ForEach-Object Line }
else { $lines }
