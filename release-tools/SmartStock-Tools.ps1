# Shared implementation for the two Smart Stock scripts. No loader or save changes.
function Invoke-SmartStockChange {
    [CmdletBinding(SupportsShouldProcess)]
    param(
        [Parameter(Mandatory)][ValidateSet('Install','Uninstall')][string]$Action,
        [string]$Game,
        [switch]$WindowsFix
    )
    $ErrorActionPreference = 'Stop'
    $release = 'BDBEFAD8CFD2F0B3402B2DB3C72BE1F70B7E468A9CF3397ED6F4EEA97EC9634F'
    $fixRelease = 'AADE9B159187B8F746DC2160009E20EC48B61B3EA9CBD2670E2FEDD07212C799'
    $known = @(
        $release
        '3A62781382D5FA66D3DEECA1C998102708083638ECC86730E21AD541C6BEC107' # 1.2
        '12D637CF5F190F9594667242A939C4B64C256BBABBE04B2E4E14C819F928DD75' # 1.1
        'F5D5D79943511A7217125D96DCC53834971DC2E4C40922476C81224FB2ADF900' # 1.0
    )
    if ([string]::IsNullOrWhiteSpace($Game)) {
        $default = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Steam\steamapps\common\Tiny Bookshop'
        if (Test-Path -LiteralPath (Join-Path $default 'Tiny Bookshop.exe') -PathType Leaf) {
            Write-Host "Found $default"
            $Game = Read-Host 'Press Enter to use this folder or paste your Tiny Bookshop folder'
            if ([string]::IsNullOrWhiteSpace($Game)) { $Game = $default }
        } else {
            $Game = Read-Host 'Paste your Tiny Bookshop folder from Steam > Manage > Browse local files'
        }
    }
    $Game = $Game.Trim().Trim('"')
    if (!$Game) { throw 'No game folder selected.' }
    $folder = Get-Item -LiteralPath $Game -Force
    if ($folder.PSProvider.Name -ne 'FileSystem' -or !$folder.PSIsContainer) { throw 'Select a local game directory.' }
    $root = $folder.FullName
    $loader = Join-Path $root 'BepInEx'
    $archive = Join-Path $loader 'SmartStock-backups'
    $installing = $Action -eq 'Install'
    $items = @(
        @{ Name = 'SmartStock.dll'; Dir = 'plugins'; Source = $PSScriptRoot
           Hash = $release; Known = $known; Include = $true }
        @{ Name = 'SmartStock.Windows.dll'; Dir = 'patchers'; Source = Join-Path $PSScriptRoot 'optional'
           Hash = $fixRelease; Known = @($fixRelease); Include = $WindowsFix }
    )

    function Assert-LocalPath([string]$Path) {
        $entry = Get-Item -LiteralPath $Path -Force -ErrorAction SilentlyContinue
        if ($entry -and ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Cannot modify a linked path. Check $Path"
        }
    }
    foreach ($dir in @($root,$loader,$archive)) { Assert-LocalPath $dir }
    if (!(Test-Path -LiteralPath (Join-Path $root 'Tiny Bookshop.exe') -PathType Leaf)) { throw 'Tiny Bookshop.exe was not found in that folder.' }
    if (Get-Process -Name 'Tiny Bookshop' -ErrorAction SilentlyContinue) { throw 'Close Tiny Bookshop before changing the plugin.' }
    if ($installing) {
        foreach ($file in @('core\BepInEx.Unity.IL2CPP.dll','core\Il2CppInterop.Runtime.dll')) {
            if (!(Test-Path -LiteralPath (Join-Path $loader $file) -PathType Leaf)) { throw "Missing BepInEx\$file. Install compatible BepInEx for Windows x64 IL2CPP first." }
        }
    }

    # Preflight both destinations even when preserving an existing Windows fix.
    $changes = @()
    foreach ($item in $items) {
        $dir = Join-Path $loader $item.Dir
        Assert-LocalPath $dir
        if ((Test-Path -LiteralPath $dir) -and !(Test-Path -LiteralPath $dir -PathType Container)) { throw "Expected a directory at $dir" }
        $item.Target = Join-Path $dir $item.Name
        Assert-LocalPath $item.Target
        if (Test-Path -LiteralPath $item.Target) {
            $item.Prior = (Get-FileHash -LiteralPath $item.Target -Algorithm SHA256).Hash
            if ($item.Known -notcontains $item.Prior) { throw "Unrecognized $($item.Name). Inspect it manually at $($item.Target)" }
        }
        if ($installing) {
            if (!$item.Include) { continue }
            Assert-LocalPath $item.Source
            $item.Source = Join-Path $item.Source $item.Name
            Assert-LocalPath $item.Source
            if (!(Test-Path -LiteralPath $item.Source -PathType Leaf) -or
                (Get-FileHash -LiteralPath $item.Source -Algorithm SHA256).Hash -ne $item.Hash) {
                throw "Missing or incorrect package DLL. Extract $($item.Name) from the same release as this installer."
            }
            if ($item.Prior -eq $item.Hash) { continue }
        } elseif (!$item.Prior) { continue }
        $id = [Guid]::NewGuid().ToString('N')
        $item.Stage = Join-Path $dir "SmartStock-$id.tmp"
        $item.Backup = Join-Path $archive ("{0}-{1}-{2}.bak" -f $item.Name,(Get-Date -Format 'yyyyMMdd-HHmmss'),$id)
        $changes += $item
    }
    if (!$changes.Count) { Write-Host 'No changes needed.'; return }
    if (!$PSCmdlet.ShouldProcess(($changes.Target -join ', '),"$Action Smart Stock")) { return }

    try {
        # Finish staging both payloads before changing either installed file.
        foreach ($item in $changes) {
            if ($item.Prior) { $null = [IO.Directory]::CreateDirectory($archive) }
            if (!$installing) { continue }
            $null = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($item.Target))
            [IO.File]::Copy($item.Source,$item.Stage,$false)
            $item.Staged = $true
            if ((Get-FileHash -LiteralPath $item.Stage -Algorithm SHA256).Hash -ne $item.Hash) { throw 'Staging failed verification.' }
        }
        foreach ($item in $changes) {
            Assert-LocalPath $item.Target
            if ($item.Prior) {
                if ((Get-FileHash -LiteralPath $item.Target -Algorithm SHA256).Hash -ne $item.Prior) { throw 'Installed file changed. Retry with the game closed.' }
                if ($installing) { [IO.File]::Replace($item.Stage,$item.Target,$item.Backup) }
                else { [IO.File]::Move($item.Target,$item.Backup) }
                Write-Host "Previous copy saved to $($item.Backup)"
                if ((Get-FileHash -LiteralPath $item.Backup -Algorithm SHA256).Hash -ne $item.Prior) { throw 'Backup mismatch. Inspect the previous copy before continuing.' }
            } else {
                [IO.File]::Move($item.Stage,$item.Target)
            }
            if ($installing) {
                $item.Staged = $false
                if ((Get-FileHash -LiteralPath $item.Target -Algorithm SHA256).Hash -ne $item.Hash) { throw 'Installed file failed verification.' }
                Write-Host "Installed $($item.Target)"
            }
        }
        if (!$installing) { Write-Host 'Smart Stock removed. The loader, settings and learning data are unchanged.' }
    } finally {
        foreach ($item in $changes) {
            if ($item.Staged -and [IO.File]::Exists($item.Stage)) { [IO.File]::Delete($item.Stage) }
        }
    }
}
