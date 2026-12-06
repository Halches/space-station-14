[CmdletBinding()]
param(
    [Parameter(Mandatory)] [object] $Request,
    [ValidateSet('client', 'server')] [string] $Role = 'client',
    [ValidateRange(1024, 65535)] [int] $Port = 12215,
    [ValidateRange(100, 30000)] [int] $ConnectTimeoutMs = 3000
)

$ErrorActionPreference = 'Stop'
if (!$PSBoundParameters.ContainsKey('Port')) {
    $profilePath = Join-Path $PSScriptRoot '../../local-profile.json'
    if (Test-Path -LiteralPath $profilePath) { $Port = (Get-Content -LiteralPath $profilePath -Raw | ConvertFrom-Json).port }
}
$pipeName = "SS14.GoobStation.$Port.$($Role.ToLowerInvariant())"
$pipe = [IO.Pipes.NamedPipeClientStream]::new('.', $pipeName, [IO.Pipes.PipeDirection]::InOut)
try {
    $pipe.Connect($ConnectTimeoutMs)
    $utf8 = [Text.UTF8Encoding]::new($false)
    $reader = [IO.StreamReader]::new($pipe, $utf8, $false, 1024, $true)
    $writer = [IO.StreamWriter]::new($pipe, $utf8, 1024, $true)
    try {
        $json = if ($Request -is [string]) { $Request } else { ConvertTo-Json -InputObject $Request -Compress -Depth 20 }
        $writer.WriteLine($json)
        $writer.Flush()
        $read = $reader.ReadLineAsync()
        if (!$read.Wait(12000)) { throw "The $Role did not answer '$pipeName'." }
        if (!$read.Result) { throw "The $Role closed '$pipeName' before responding." }
        $response = ConvertFrom-Json -InputObject $read.Result
        if (!$response.ok) { throw $response.error }
        return $response.result
    }
    finally {
        $writer.Dispose()
        $reader.Dispose()
    }
}
finally {
    $pipe.Dispose()
}
