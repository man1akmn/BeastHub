[CmdletBinding()]
param([switch] $SkipTests, [switch] $SkipInstaller, [switch] $Versioned)

. "$PSScriptRoot\sdk.ps1"
if (-not $SkipTests) { & "$PSScriptRoot\test.ps1" -Configuration Release }

# Build in a unique directory. A failed publish cannot contaminate the last release.
$stage = Join-Path $Root ('.tools\packages\' + [Guid]::NewGuid().ToString('N'))
$payload = Join-Path $stage 'BeastHub'
$project = Join-Path $Root 'src\BeastHub.App\BeastHub.App.csproj'
$version = ([xml](Get-Content -LiteralPath $project -Raw)).Project.PropertyGroup.Version
New-Item -ItemType Directory -Path $payload | Out-Null
& $DotNet publish $project -c Release -r win-x64 --self-contained true -p:PublishTrimmed=false -p:DebugType=None -p:DebugSymbols=false -o $payload
if ($LASTEXITCODE -ne 0) { throw 'Beast Hub publish failed.' }
foreach ($required in 'BeastHub.exe', 'coreclr.dll', 'PresentationFramework.dll') {
    if (-not (Test-Path -LiteralPath (Join-Path $payload $required) -PathType Leaf)) {
        throw "Self-contained publish is missing $required"
    }
}
foreach ($name in 'LICENSE', 'THIRD_PARTY_NOTICES.md', 'README.md', 'README.ru.md', 'CHANGELOG.md') {
    $file = Join-Path $Root $name
    if (Test-Path -LiteralPath $file -PathType Leaf) { Copy-Item -LiteralPath $file -Destination $payload }
}
Copy-Item -LiteralPath (Join-Path $Root 'assets') -Destination (Join-Path $payload 'assets') -Recurse
Copy-Item -LiteralPath (Join-Path $Root 'docs') -Destination (Join-Path $payload 'docs') -Recurse

Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = Join-Path $stage 'BeastHub-win-x64.zip'
[System.IO.Compression.ZipFile]::CreateFromDirectory($payload, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $true)
if (-not $SkipInstaller) {
    & "$PSScriptRoot\installer.ps1" -Payload $payload -Version $version -Output (Join-Path $stage 'BeastHub-Setup.msi')
}

$dist = Join-Path $Root 'dist'
if ($Versioned) { $dist = Join-Path $dist $version }
if (-not (Test-Path -LiteralPath $dist)) { New-Item -ItemType Directory -Path $dist | Out-Null }
$archive = Join-Path $stage 'previous'
foreach ($directory in $dist, $stage) {
    $folder = Get-Item -LiteralPath $directory -Force
    if (-not $folder.PSIsContainer -or $folder.Attributes.HasFlag([System.IO.FileAttributes]::ReparsePoint)) {
        throw "Expected a normal directory: $directory"
    }
}
$checksums = foreach ($file in 'BeastHub/BeastHub.exe', 'BeastHub-win-x64.zip', 'BeastHub-Setup.msi') {
    $item = Join-Path $stage $file
    if (Test-Path -LiteralPath $item -PathType Leaf) {
        (Get-FileHash -LiteralPath $item -Algorithm SHA256).Hash.ToLowerInvariant() + '  ' + $file
    }
}
Set-Content -LiteralPath (Join-Path $stage 'SHA256SUMS.txt') -Value $checksums -Encoding ascii
foreach ($name in 'BeastHub', 'BeastHub-win-x64.zip', 'BeastHub-Setup.msi', 'SHA256SUMS.txt') {
    $source = Join-Path $stage $name
    $target = Join-Path $dist $name
    if (-not (Test-Path -LiteralPath $source)) { continue }
    if (Test-Path -LiteralPath $target) {
        if ((Get-Item -LiteralPath $target -Force).Attributes.HasFlag([System.IO.FileAttributes]::ReparsePoint)) {
            throw "Refusing to replace a reparse point: $target"
        }
        # Preserve all earlier files, including anything added to the portable folder.
        if (-not (Test-Path -LiteralPath $archive)) {
            New-Item -ItemType Directory -Path $archive | Out-Null
            Write-Host "Preserving previous build in $archive"
        }
        Move-Item -LiteralPath $target -Destination $archive
    }
    Move-Item -LiteralPath $source -Destination $dist
    Write-Host "Created $target"
}
