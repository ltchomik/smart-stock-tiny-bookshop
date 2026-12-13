$ErrorActionPreference='Stop'
$tools=Split-Path $PSScriptRoot
$test=Join-Path $PSScriptRoot ([Guid]::NewGuid().ToString('N').Substring(0,12))
$game=Join-Path $test 'Mock Tiny Bookshop'
$core=Join-Path $game 'BepInEx\core'
$plugins=Join-Path $game 'BepInEx\plugins'
$backups=Join-Path $game 'BepInEx\SmartStock-backups'
$target=Join-Path $plugins 'SmartStock.dll'
$other=Join-Path $plugins 'Other.dll'
$source=Join-Path $test 'SmartStock.dll'
$optional=Join-Path $test 'optional'
$patchers=Join-Path $game 'BepInEx\patchers'
$fixSource=Join-Path $optional 'SmartStock.Windows.dll'
$fixTarget=Join-Path $patchers 'SmartStock.Windows.dll'
function Get-Process { param($Name,$ErrorAction) if ($mockRunning) { $true } }
function Write-TestData($file,$text){ [IO.File]::WriteAllText($file,$text) }
function Assert-TestResult($pass,$testName){ if (!$pass){throw "Failed $testName"} }
function Assert-Rejected([scriptblock]$run,$message){ try {& $run} catch { if($_.Exception.Message -like "*$message*"){return}; throw }; throw "Expected $message" }
$null=[IO.Directory]::CreateDirectory($core)
$null=[IO.Directory]::CreateDirectory($plugins)
$null=[IO.Directory]::CreateDirectory($optional)
$install=Join-Path $test 'Install-SmartStock.ps1'
$remove=Join-Path $test 'Uninstall-SmartStock.ps1'
Copy-Item -LiteralPath (Join-Path $tools 'Install-SmartStock.ps1'),(Join-Path $tools 'Uninstall-SmartStock.ps1') -Destination $test
Write-TestData $source 'test release'
Write-TestData $fixSource 'test fix'
Write-TestData $target 'test prior'
Write-TestData $other 'not the mod'
$fake=(Get-Content -LiteralPath (Join-Path $tools 'SmartStock-Tools.ps1') -Raw) -replace '(?m)(\$release = '')[\dA-F]{64}',('${1}'+(Get-FileHash $source).Hash)
$fake=$fake.Replace('3A62781382D5FA66D3DEECA1C998102708083638ECC86730E21AD541C6BEC107',(Get-FileHash $target).Hash)
$fake=$fake.Replace('AADE9B159187B8F746DC2160009E20EC48B61B3EA9CBD2670E2FEDD07212C799',(Get-FileHash $fixSource).Hash)
Write-TestData (Join-Path $test 'SmartStock-Tools.ps1') $fake
Assert-Rejected {& $install -Game $game} 'Tiny Bookshop.exe'
Write-TestData (Join-Path $game 'Tiny Bookshop.exe') 'mock'
Assert-Rejected {& $install -Game $game} 'Missing BepInEx'
Write-TestData (Join-Path $core 'BepInEx.Unity.IL2CPP.dll') 'mock'
Write-TestData (Join-Path $core 'Il2CppInterop.Runtime.dll') 'mock'
$script:mockRunning=$true
Assert-Rejected {& $install -Game $game} 'Close Tiny Bookshop'
$script:mockRunning=$false
& $install -Game $game -WhatIf
Assert-TestResult (!(Test-Path $backups)) 'install preview'
& $install -Game $game
Assert-TestResult ((Get-Content $target) -eq 'test release') 'upgrade'
Assert-TestResult ((Get-Content (Get-ChildItem $backups -File)[0].FullName) -eq 'test prior') 'upgrade backup'
& $install -Game $game
& $remove -Game $game -WhatIf
Assert-TestResult (Test-Path $target) 'uninstall preview'
& $remove -Game $game
& $remove -Game $game
Assert-TestResult (!(Test-Path $target)) 'uninstall'
Assert-TestResult (@(Get-ChildItem $backups -File).Count -eq 2) 'backup count'
Assert-TestResult (!(Test-Path $patchers)) 'fix opt-in default'
& $install -Game $game -WindowsFix -WhatIf
Assert-TestResult (!(Test-Path $patchers) -and !(Test-Path $target)) 'two-file install preview'
Write-TestData $fixSource 'bad fix'
Assert-Rejected {& $install -Game $game -WindowsFix} 'package DLL'
Assert-TestResult (!(Test-Path $target)) 'bad fix prevents any installation'
Write-TestData $fixSource 'test fix'
& $install -Game $game -WindowsFix
Assert-TestResult ((Get-Content $target) -eq 'test release' -and (Get-Content $fixTarget) -eq 'test fix') 'install both'
& $install -Game $game
Assert-TestResult ((Get-Content $fixTarget) -eq 'test fix') 'default preserves fix'
& $remove -Game $game -WhatIf
Assert-TestResult ((Test-Path $target) -and (Test-Path $fixTarget)) 'two-file uninstall preview'
Write-TestData $fixTarget 'unknown fix'
Write-TestData $target 'test prior'
Assert-Rejected {& $install -Game $game} 'Unrecognized'
Assert-Rejected {& $install -Game $game -WindowsFix} 'Unrecognized'
Assert-Rejected {& $remove -Game $game} 'Unrecognized'
Assert-TestResult ((Get-Content $target) -eq 'test prior' -and (Get-Content $fixTarget) -eq 'unknown fix') 'unknown fix prevents any change'
Write-TestData $fixTarget 'test fix'
& $remove -Game $game
Assert-TestResult (!(Test-Path $target) -and !(Test-Path $fixTarget)) 'both removed'
Assert-TestResult (@(Get-ChildItem $backups -File).Count -eq 4) 'two-file backup count'
Write-TestData $fixTarget 'test fix'
& $remove -Game $game
Assert-TestResult (!(Test-Path $fixTarget)) 'fix-only removal'
Assert-TestResult (@(Get-ChildItem $backups -File | Where-Object { (Get-Content $_.FullName) -eq 'test fix' }).Count -eq 2) 'fix backup contents'
& $install -Game $game
& $install -Game $game -WindowsFix
Assert-TestResult ((Get-Content $fixTarget) -eq 'test fix') 'adding fix to current release'
& $remove -Game $game
$savedPatchers=Join-Path $game 'BepInEx\saved-patchers'
Rename-Item -LiteralPath $patchers -NewName 'saved-patchers'
$null=New-Item -ItemType Junction -Path $patchers -Target $savedPatchers
Assert-Rejected {& $install -Game $game -WindowsFix} 'linked path'
Assert-Rejected {& $remove -Game $game} 'linked path'
Assert-TestResult (!(Test-Path $target)) 'linked patchers prevents install'
Rename-Item -LiteralPath $patchers -NewName 'linked-test'
Write-TestData $source 'modified'
Assert-Rejected {& $install -Game $game} 'package DLL'
Write-TestData $source 'test release'
& $install -Game $game
Assert-TestResult ((Get-Content $target) -eq 'test release') 'fresh install'
Write-TestData $target 'unknown'
Assert-Rejected {& $install -Game $game} 'Unrecognized'
Assert-Rejected {& $remove -Game $game} 'Unrecognized'
Assert-TestResult ((Get-Content $target) -eq 'unknown') 'unknown file kept'
Assert-TestResult ((Get-Content $other) -eq 'not the mod') 'unrelated plugin kept'
Write-Host "PASS $($PSVersionTable.PSVersion)"
