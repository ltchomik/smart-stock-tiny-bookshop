#Requires -Version 5.1
[CmdletBinding(SupportsShouldProcess)]
param([string]$Game)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'SmartStock-Tools.ps1')
Invoke-SmartStockChange -Action Uninstall -Game $Game
