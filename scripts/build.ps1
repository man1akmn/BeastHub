[CmdletBinding()]
param([ValidateSet('Debug', 'Release')] [string] $Configuration = 'Release')

. "$PSScriptRoot\sdk.ps1"
& $DotNet build $Solution --configuration $Configuration
if ($LASTEXITCODE -ne 0) { throw 'Beast Hub build failed.' }
