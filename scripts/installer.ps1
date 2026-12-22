[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Payload,
    [Parameter(Mandatory)] [string] $Version,
    [Parameter(Mandatory)] [string] $Output
)

. "$PSScriptRoot\sdk.ps1"
$Wix = Join-Path $Root '.tools\wix\wix.exe'
if (-not (Test-Path -LiteralPath $Wix -PathType Leaf)) {
    $systemWix = Get-Command wix.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($systemWix) {
        $Wix = $systemWix.Source
    } else {
        & $DotNet tool install wix --version 5.0.2 --tool-path (Split-Path -Parent $Wix)
        if ($LASTEXITCODE -ne 0) { throw 'WiX CLI installation failed.' }
    }
}

# WiX Files harvesting uses file key paths. Per-user MSI components require HKCU
# key paths (ICE38). Group private runtime files by directory, with a stable ID.
$Payload = (Resolve-Path -LiteralPath $Payload).Path
if (-not (Test-Path -LiteralPath (Join-Path $Payload 'BeastHub.exe') -PathType Leaf)) {
    throw 'Missing BeastHub.exe in the publish directory.'
}
$entries = [System.Collections.Generic.List[string]]::new()
$refs = [System.Collections.Generic.List[string]]::new()
function Add-BeastHubFolder([System.IO.DirectoryInfo] $Folder) {
    $relative = $Folder.FullName.Substring($Payload.Length).ToLowerInvariant()
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try { $hash = $sha.ComputeHash([System.Text.Encoding]::UTF8.GetBytes("BeastHub:$relative")) }
    finally { $sha.Dispose() }
    $guid = [Guid]::new([byte[]]$hash[0..15])
    $id = $guid.ToString('N')
    if ($relative) {
        $name = [System.Security.SecurityElement]::Escape($Folder.Name)
        $entries.Add(('<Directory Id="D{0}" Name="{1}">' -f $id, $name))
    }
    $entries.Add(('<Component Id="C{0}" Guid="{1}">' -f $id, $guid))
    $entries.Add(('<RegistryValue Root="HKCU" Key="Software\BeastHub\Installer" Name="C{0}" Type="integer" Value="1" KeyPath="yes" />' -f $id))
    $entries.Add(('<RemoveFolder Id="R{0}" On="uninstall" />' -f $id))
    foreach ($child in ($Folder.GetFiles() | Sort-Object Name)) {
        $source = [System.Security.SecurityElement]::Escape($child.FullName.Substring($Payload.Length + 1))
        $entries.Add(('<File Source="$(var.Payload)\{0}" />' -f $source))
    }
    $entries.Add('</Component>')
    $refs.Add(('<ComponentRef Id="C{0}" />' -f $id))
    foreach ($child in ($Folder.GetDirectories() | Sort-Object Name)) {
        Add-BeastHubFolder $child
    }
    if ($relative) { $entries.Add('</Directory>') }
}
Add-BeastHubFolder (Get-Item -LiteralPath $Payload)
$fragment = Join-Path (Split-Path -Parent $Output) 'Payload.wxs'
@(
    '<Wix xmlns="http://wixtoolset.org/schemas/v4/wxs"><Fragment><DirectoryRef Id="INSTALLFOLDER">'
    $entries
    '</DirectoryRef><ComponentGroup Id="Payload">'
    $refs
    '</ComponentGroup></Fragment></Wix>'
) | Set-Content -LiteralPath $fragment -Encoding UTF8

$icon = Join-Path $Root 'assets\BeastHub.ico'
& $Wix build "$PSScriptRoot\Installer.wxs" $fragment -arch x64 -d "Icon=$icon" -d "Version=$Version" -d "Payload=$Payload" -pdbtype none -o $Output
if ($LASTEXITCODE -ne 0) { throw 'Beast Hub MSI build failed.' }
