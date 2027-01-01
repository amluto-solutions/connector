# Installs, updates and removes the app with the real setup:  pwsh tests/setup-check.ps1 -Setup <setup.exe> -Work <empty folder>
# It changes the OpenVPN GUI start switch of this user for a moment, and puts it back.
# -Name: the TEST_NAME of a setup made with makensis /DTEST_NAME=..., for a PC that already has the app.
param([Parameter(Mandatory)][string]$Setup, [Parameter(Mandatory)][string]$Work, [string]$Name = 'Amluto Connector')
$ErrorActionPreference = 'Stop'; $script:bad = 0; $Work = [IO.Path]::GetFullPath($Work)
function Check { param([string]$What, $Ok, [string]$More = '') if (-not $Ok) { $script:bad++ }; "$(if ($Ok) { 'pass' } else { 'FAIL' })  $What $More" }
$un = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\AmlutoConnector' + $(if ($Name -ne 'Amluto Connector') { 'Test' }); $run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$approved = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run'
if (Test-Path $un) { throw 'The app is already installed for this user. Remove it first.' }
$dir = "$Work\Amluto Connector"; $exe = "$dir\AmlutoConnector.exe"; $link = [Environment]::GetFolderPath('Programs') + "\$Name.lnk"
$env:AMLUTO_CONNECTOR_DATA = "$Work\data"; $env:AMLUTO_CONNECTOR_PROFILES = "$Work\profiles"; New-Item -ItemType Directory -Force "$Work\profiles", "$Work\data" | Out-Null; '{"MessageSeconds":7,"CheckForUpdates":false}' | Set-Content "$Work\data\settings.json"
function Install { param([string]$More = '') $p = Start-Process $Setup -ArgumentList "/S $More /D=$dir" -PassThru; $p.WaitForExit(90000) | Out-Null; $p.ExitCode }
$had = (Get-ItemProperty $approved -ErrorAction SilentlyContinue).'OPENVPN-GUI'; $mine = (Get-ItemProperty $run -ErrorAction SilentlyContinue).AmlutoConnector; $gui = [bool](Get-ItemProperty $run -ErrorAction SilentlyContinue).'OPENVPN-GUI'
try {
    if ($gui) { Set-ItemProperty $approved 'OPENVPN-GUI' ([byte[]](2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0)) }
    $sw = [Diagnostics.Stopwatch]::StartNew(); Check 'setup ends without an error' ((Install) -eq 0) "($([int]$sw.Elapsed.TotalSeconds) s)"
    Check 'the app and its removal program are there' ((Test-Path $exe) -and (Test-Path "$dir\Uninstall.exe"))
    $k = Get-ItemProperty $un; Check 'Windows lists the app' ($k.DisplayName -eq $Name -and $k.DisplayVersion -eq (Get-Item $exe).VersionInfo.FileVersion.Substring(0, $k.DisplayVersion.Length)) "($($k.DisplayVersion), $([int]($k.EstimatedSize / 1024)) MB)"
    Check 'the Start menu has the app' (Test-Path $link)
    if ($gui) { Check 'a silent setup does not change OpenVPN GUI' ((Get-ItemProperty $approved).'OPENVPN-GUI'[0] -eq 2) }
    $sw.Restart(); $p = Start-Process $exe -PassThru; while ($sw.Elapsed.TotalSeconds -lt 30 -and -not $p.HasExited -and $p.MainWindowHandle -eq 0) { Start-Sleep -Milliseconds 100; $p.Refresh() }
    Check 'the installed app starts' (-not $p.HasExited -and $p.MainWindowHandle -ne 0) "(window after $([math]::Round($sw.Elapsed.TotalSeconds, 1)) s)"
    Set-ItemProperty $run 'AmlutoConnector' "`"$exe`" --hidden"
    Check 'setup updates a running app' ((Install '/STOPGUI') -eq 0 -and $p.WaitForExit(1000))
    if ($gui) { Check 'the switch stops OpenVPN GUI, and its entry stays' ((Get-ItemProperty $approved).'OPENVPN-GUI'[0] -eq 3 -and (Get-ItemProperty $run).'OPENVPN-GUI') }
    $sw.Restart(); $q = Start-Process $exe '--quit' -PassThru; $q.WaitForExit(20000) | Out-Null; Check 'the quit command without a running app ends at once' ($q.HasExited -and $sw.Elapsed.TotalSeconds -lt 5) "($([int]$sw.ElapsedMilliseconds) ms)"
    # A copy in another folder, such as the portable version, runs and starts with Windows.
    Copy-Item $dir "$Work\other" -Recurse; $other = "$Work\other\AmlutoConnector.exe"; $p = Start-Process $other '--hidden' -PassThru; Start-Sleep 3
    Set-ItemProperty $run 'AmlutoConnector' "`"$other`" --hidden"
    Check 'setup closes a copy from another folder' (-not $p.HasExited -and (Install) -eq 0 -and $p.WaitForExit(1000))
    Check 'the start entry now starts the installed app' ((Get-ItemProperty $run).AmlutoConnector -eq "`"$exe`" --hidden")
    'mine' | Set-Content "$dir\my-file.txt"; $p = Start-Process $exe '--hidden' -PassThru; Start-Sleep 3
    # Without _?= the removal program copies itself to a temporary folder and returns too early.
    $r = Start-Process "$dir\Uninstall.exe" "/S _?=$dir" -PassThru; $r.WaitForExit(60000) | Out-Null
    Check 'the removal closes the app' $p.WaitForExit(1000)
    $left = @(Get-ChildItem $dir -Recurse -File | Where-Object Name -notin 'my-file.txt', 'Uninstall.exe'); Check 'the removal deletes each file of the app' ($left.Count -eq 0) "($($left.Count) left)"
    Check 'the removal keeps a file that is not from the app' (Test-Path "$dir\my-file.txt")
    Check 'the lists, the Start menu and the start entry are clean' (-not (Test-Path $un) -and -not (Test-Path $link) -and -not (Get-ItemProperty $run).AmlutoConnector)
    Check 'settings stay' ((Get-Content "$Work\data\settings.json" -Raw | ConvertFrom-Json).MessageSeconds -eq 7)
} finally {
    if ($mine) { Set-ItemProperty $run 'AmlutoConnector' $mine }
    if ($gui -and $had) { Set-ItemProperty $approved 'OPENVPN-GUI' ([byte[]]$had) } elseif ($gui) { Remove-ItemProperty $approved 'OPENVPN-GUI' -ErrorAction SilentlyContinue }
}
if ($script:bad) { "$script:bad FAILED"; exit 1 } else { 'ALL PASSED' }
