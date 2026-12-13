#Requires -Version 5.1
[CmdletBinding(SupportsShouldProcess)]
param([string]$Game, [switch]$WindowsFix)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'SmartStock-Tools.ps1')
Invoke-SmartStockChange -Action Install -Game $Game -WindowsFix:$WindowsFix
