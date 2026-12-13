# Download pinned official releases to a standalone staging folder. Run with PowerShell 7.
[CmdletBinding()]
param([string]$Directory = (Join-Path $PSScriptRoot 'loader-files'))
$ErrorActionPreference = 'Stop'
if (Test-Path -LiteralPath $Directory) {
    throw 'Use a new staging directory. This script never replaces an existing installation.'
}
$base = (New-Item -ItemType Directory -Path $Directory).FullName
function Get-CheckedArchive([string]$Uri, [string]$Digest, [string]$Name) {
    $archive = Join-Path $base "$Name.zip"
    Invoke-WebRequest -Uri $Uri -OutFile $archive
    if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $Digest) {
        throw "Digest mismatch for $Name from $Uri"
    }
    Expand-Archive -LiteralPath $archive -DestinationPath (Join-Path $base $Name)
}
Get-CheckedArchive 'https://builds.bepinex.dev/projects/bepinex_be/793/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793%2Bdbc82f0.zip' '5B63D7D0E92A2448CCD13B738FF95FF1CC1026C6D718555D4DF8E6C824953AC4' 'stage'
Get-CheckedArchive 'https://nuget.bepinex.dev/v3/package/il2cppinterop.runtime/1.5.3-ci.1181/il2cppinterop.runtime.1.5.3-ci.1181.nupkg' '62A53876C248A66A18461C766C8611027D3EF0B680D7358A69A715EED8145891' 'rt'
Get-CheckedArchive 'https://nuget.bepinex.dev/v3/package/il2cppinterop.common/1.5.3-ci.1181/il2cppinterop.common.1.5.3-ci.1181.nupkg' 'C69CE0DBDE7E073A59FA3A97C90AABAA4C3DC2FA701DB0162207486823DB54DF' 'cm'
Get-CheckedArchive 'https://api.nuget.org/v3-flatcontainer/terrafx.interop.windows/10.0.22621.2/terrafx.interop.windows.10.0.22621.2.nupkg' '34BD80810E9EA4728830D0565C9603AC62912C97F4401B9CA6945233974CFE9B' 'tf'
$core = Join-Path $base 'stage/BepInEx/core'
foreach ($path in 'rt/lib/net6.0/Il2CppInterop.Runtime.dll','cm/lib/netstandard2.0/Il2CppInterop.Common.dll','tf/lib/net6.0/TerraFX.Interop.Windows.dll') {
    Copy-Item -LiteralPath (Join-Path $base $path) -Destination $core -Force
}
Write-Host "Windows x64 IL2CPP loader staged at $base\stage"
