[CmdletBinding()]
param([ValidateSet('Debug', 'Release')] [string] $Configuration = 'Release')

. "$PSScriptRoot\sdk.ps1"
& $DotNet test $Solution --configuration $Configuration --logger 'console;verbosity=minimal'
if ($LASTEXITCODE -ne 0) { throw 'Beast Hub tests failed.' }
