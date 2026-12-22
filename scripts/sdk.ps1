$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
$DotNet = Join-Path $Root '.tools\dotnet\dotnet.exe'
if (-not (Test-Path -LiteralPath $DotNet -PathType Leaf)) {
    $DotNet = (Get-Command dotnet.exe -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source
}
$Solution = Join-Path $Root 'BeastHub.sln'
