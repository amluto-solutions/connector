# Drives the real app like a user (UI Automation) against the Docker test server and saves pictures.
param([string]$Work, [string]$Theme = 'light', [string]$Exe)
$ErrorActionPreference = 'Stop'; $root = Split-Path $PSScriptRoot
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type -TypeDefinition @"
using System; using System.Runtime.InteropServices;
public static class Shot { [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f); [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out R r); public struct R { public int L, T, X, B; } }
"@
# What a screen reader hears: Windows calls this from another process, the same way as for Narrator.
Add-Type -ReferencedAssemblies ([Windows.Automation.AutomationElement].Assembly.Location), ([Windows.Automation.AutomationElementIdentifiers].Assembly.Location), 'System.Collections.Concurrent', 'System.Runtime' -TypeDefinition @"
using System.Windows.Automation;
public static class Ear { public static readonly System.Collections.Concurrent.ConcurrentQueue<string> Heard = new();
  public static void Listen(AutomationElement w) { Automation.AddAutomationEventHandler(AutomationElementIdentifiers.LiveRegionChangedEvent, w, TreeScope.Subtree, (s, e) => { try { Heard.Enqueue(((AutomationElement)s).Current.Name); } catch (ElementNotAvailableException) { } });
    Automation.AddAutomationEventHandler(AutomationElementIdentifiers.NotificationEvent, w, TreeScope.Subtree, (s, e) => Heard.Enqueue(((NotificationEventArgs)e).DisplayString)); } }
"@
function Save-Window($h, $file) { $r = [Shot+R]::new(); [Shot]::GetWindowRect($h, [ref]$r) | Out-Null; $b = [Drawing.Bitmap]::new($r.X - $r.L, $r.B - $r.T); $g = [Drawing.Graphics]::FromImage($b); $dc = $g.GetHdc(); [Shot]::PrintWindow($h, $dc, 2) | Out-Null; $g.ReleaseHdc($dc); $b.Save($file); $g.Dispose(); $b.Dispose() }
Remove-Item "$Work\data", "$Work\profiles" -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force "$Work\data", "$Work\profiles", "$Work\shots" | Out-Null
Copy-Item "$root\spike\out\test-concat.ovpn" "$Work\profiles\Home.ovpn"; Copy-Item "$root\spike\out\test-scrv1.ovpn" "$Work\profiles\Office.ovpn"
"{`"SetupDone`":true,`"Language`":`"en`",`"CheckForUpdates`":false,`"OnTop`":true,`"MessageSeconds`":0,`"Theme`":`"$Theme`"}" | Set-Content "$Work\data\settings.json"
$env:AMLUTO_CONNECTOR_DATA = "$Work\data"; $env:AMLUTO_CONNECTOR_PROFILES = "$Work\profiles"
if (-not $Exe) { $Exe = "$root\src\AmlutoConnector\bin\Release\net10.0-windows\AmlutoConnector.exe" }
# Other VPN connections on this PC are not part of the test.
$others = @(Get-Process openvpn -ErrorAction SilentlyContinue | ForEach-Object Id); function Vpn { Get-Process openvpn -ErrorAction SilentlyContinue | Where-Object Id -notin $others }
$A = [Windows.Automation.AutomationElement]; $T = [Windows.Automation.TreeScope]; $bad = 0
function Check($what, $ok) { if (-not $ok) { $script:bad++ }; "$($ok ? 'pass' : 'FAIL')  $what" }
function Wait-For([scriptblock]$b, $s = 8) { $e = (Get-Date).AddSeconds($s); do { $r = & $b; if ($r) { return $r }; Start-Sleep -Milliseconds 30 } while ((Get-Date) -lt $e); $null }
function Find($name, $type) { foreach ($x in $script:win.FindAll($T::Descendants, [Windows.Automation.PropertyCondition]::new($A::NameProperty, $name))) { if (-not $x.Current.IsOffscreen -and (-not $type -or $x.Current.ControlType.ProgrammaticName -eq "ControlType.$type")) { return $x } } }
function Press($n) { (Find $n 'Button').GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() }
function Toggle($n) { (Find $n 'CheckBox').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle() }
function Fill($n, $v) { (Find $n 'Edit').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($v) }
function Has($re) { foreach ($x in $script:win.FindAll($T::Descendants, [Windows.Automation.PropertyCondition]::new($A::ControlTypeProperty, [Windows.Automation.ControlType]::Text))) { if (-not $x.Current.IsOffscreen -and $x.Current.Name -match $re) { return $true } }; $false }
# The colour of the icon in the title bar. Windows shows the same icon on the taskbar.
function Icon-Tone($n) { $b = [Drawing.Bitmap]::new("$Work\shots\$Theme-$n.png"); $r = $g = $u = $k = 0; for ($y = 8; $y -lt 23; $y++) { for ($x = 17; $x -lt 31; $x++) { $p = $b.GetPixel($x, $y); if ([math]::Max($p.R, $p.G) -gt 130) { $r += $p.R; $g += $p.G; $u += $p.B; $k++ } } }; $b.Dispose(); if (-not $k) { 'none' } elseif ([math]::Abs($r - $g) -lt $k * 25 -and [math]::Abs($g - $u) -lt $k * 25) { 'white' } elseif ($r -gt $g -and $u -gt $g * .9) { 'red' } elseif ($g -gt $r) { 'green' } else { 'amber' } }
function Shoot($n) { Start-Sleep -Milliseconds 350; Save-Window $script:proc.MainWindowHandle "$Work\shots\$Theme-$n.png" }
# A look before the window is complete stays empty for ever, so look again until Windows reports a WPF window.
function Get-Win { Wait-For { $proc.Refresh(); if ($proc.MainWindowHandle -ne 0) { $e = $A::FromHandle($proc.MainWindowHandle); if ($e.Current.FrameworkId -eq "WPF") { $e } } } }
$sw = [Diagnostics.Stopwatch]::StartNew(); $proc = Start-Process $exe -PassThru
try {
    Wait-For { $proc.Refresh(); $proc.MainWindowHandle -ne 0 } | Out-Null; $cold = $sw.ElapsedMilliseconds
    $win = Get-Win; Check "window opens (first start $cold ms)" ($cold -lt 1500)
    [Ear]::Listen($win); Check 'both profiles show' (Wait-For { (Find 'Connect Home' 'CheckBox') -and (Find 'Connect Office' 'CheckBox') }); Start-Sleep -Milliseconds 1500; Shoot '1-list'; Check 'the window icon is white at the start' ((Icon-Tone '1-list') -eq 'white')
    function On-Top { $win.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Current.IsTopmost }; Check 'the window stays on top before the connection' (On-Top)
    $sw.Restart(); Toggle 'Connect Home'; $f = Wait-For { Find 'User name' 'Edit' }; Check "sign-in fields show ($($sw.ElapsedMilliseconds) ms with the test tool)" $f; Shoot '2-signin'
    Fill 'User name' 'test'; Fill 'Password' 'test-pass'; Toggle 'Save password on this PC'; Fill 'Code' '000000'; Press 'Connect'
    Check 'wrong code gives a message' (Wait-For { Has 'Not accepted' }); Check 'a screen reader hears the refusal' (Wait-For { [Ear]::Heard -match 'Not accepted' }); Check 'a refused password is not saved' (-not (Test-Path "$Work\data\passwords.json")); Shoot '3-error'; Check 'the window icon is red after a refusal' ((Icon-Tone '3-error') -eq 'red')
    function Colours { $b = [Drawing.Bitmap]::new("$Work\shots\$Theme-3-error.png"); $n = @{}; for ($y = 0; $y -lt [math]::Min(260, $b.Height); $y++) { for ($x = 0; $x -lt 160; $x++) { $n[$b.GetPixel($x, $y).ToArgb() -band 0xffffff]++ } }; $b.Dispose(); $n }
    $n = Colours; $red, $amber = if ($Theme -eq 'dark') { 0xFF929A, 0xF5B841 } else { 0xB3262F, 0xD99A16 }; Check "a refused sign-in makes the logo red ($([int]$n[$red]) red, $([int]$n[$amber]) amber pixels)" ($n[$red] -gt 100 -and -not $n[$amber])
    Fill 'Code' '123456'; Press 'Connect'
    Check 'correct code connects' (Wait-For { Has '^Connected 0' }); Check 'a screen reader hears the connection' (Wait-For { [Ear]::Heard -match '^Home: Connected' }); Check 'password is saved after success' (Wait-For { Test-Path "$Work\data\passwords.json" })
    1..3 | ForEach-Object { docker exec amluto-vpn-test ping -c 3 -i 0.2 -s 9000 10.99.99.2 | Out-Null; Start-Sleep -Milliseconds 900 }; Check 'connected: not on top any more' (-not (On-Top)); Shoot '4-connected'; Check 'the window icon is green when connected' ((Icon-Tone '4-connected') -eq 'green')
    Press 'Open Home'; Check 'large view shows' (Wait-For { Find 'Disconnect' 'Button' }); Shoot '5-large'
    (Find 'Connection info' 'Button').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle(); Check 'connection info shows the address, server and encryption' (Wait-For { (Has '^10\.\d+\.\d+\.\d+$') -and (Has '^127\.0\.0\.1, port 11940$') -and (Has 'GCM.*TLS 1') -and (Has 'Does not go through') }); Shoot '5b-info'
    Press 'Disconnect'; Check 'disconnects' (Wait-For { Has '^Not connected$' }); Check 'no openvpn.exe left' (Wait-For { -not (Vpn) }); Check 'on top again after the end' (Wait-For { On-Top }); Shoot '6-large-off'
    Press 'Connect'; Check 'second time asks only for the code' ((Wait-For { Find 'Code' 'Edit' }) -and -not (Find 'Password' 'Edit')); Shoot '7-code-only'
    Fill 'Code' '123456'; (Find 'Connect' 'Button').GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Check 'connects with the saved password' (Wait-For { Has '^Connected$' })
    $win.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Close(); Start-Sleep -Milliseconds 500
    Check 'X hides the window, VPN stays on' (-not $proc.HasExited -and (Vpn))
    $second = Start-Process $exe -PassThru; $second.WaitForExit(5000) | Out-Null; Check 'a second start opens the same app' ($second.HasExited -and (Wait-For { $proc.Refresh(); $proc.MainWindowHandle -ne 0 }))
    $c0 = $proc.TotalProcessorTime; Start-Sleep 5; $proc.Refresh(); $cpu = ($proc.TotalProcessorTime - $c0).TotalMilliseconds / 50; Check "processor use while connected: $([math]::Round($cpu,1)) % of one core; memory $([int]($proc.WorkingSet64/1MB)) MB" ($cpu -lt 5)
    $p = Vpn; $proc.Kill(); $proc.WaitForExit(); Start-Sleep -Milliseconds 300
    $left = [bool](Get-Process -Id $p.Id -ErrorAction SilentlyContinue); $proc = Start-Process $exe -ArgumentList '--hidden' -PassThru
    Check "after a crash the old openvpn.exe is ended (was left: $left)" (Wait-For { -not (Get-Process -Id $p.Id -ErrorAction SilentlyContinue) }); $text = (Get-Content "$Work\data\*.json" -Raw) -join ''; Check 'no password or code in the app files' ($text -notmatch 'test-pass|123456')
    $proc.Kill(); $proc.WaitForExit(); $j = Get-Content "$Work\data\settings.json" -Raw | ConvertFrom-Json; $j.OnTop = $false; $j.MessageSeconds = 3; $j.AutoConnectId = "$Work\profiles\Home.ovpn".ToLowerInvariant(); $j | ConvertTo-Json -Depth 5 | Set-Content "$Work\data\settings.json"
    $proc = Start-Process $exe -ArgumentList '--hidden' -PassThru
    $win = Wait-For { foreach ($w in $A::RootElement.FindAll($T::Children, [Windows.Automation.PropertyCondition]::new($A::ProcessIdProperty, $proc.Id))) { $script:win = $w; try { if ($w.Current.BoundingRectangle.X -gt -20000 -and (Find 'Code' 'Edit')) { return $w } } catch { } } }
    Check 'automatic connection opens the code field in the small window' ($win -and (Wait-For { Find 'Code' 'Edit' })); Start-Sleep -Milliseconds 400; Save-Window $win.Current.NativeWindowHandle "$Work\shots\$Theme-8-tray.png"
    Fill 'Code' '123456'; Press 'Connect'; Check 'connects from the small window' (Wait-For { Has '^Connected 0' }); Start-Sleep -Milliseconds 1300; Save-Window $win.Current.NativeWindowHandle "$Work\shots\$Theme-9-tray-on.png"
    Press 'Info'; Check 'the small window shows the info' (Wait-For { Has '^127\.0\.0\.1, port 11940$' }); Start-Sleep -Milliseconds 300; Save-Window $win.Current.NativeWindowHandle "$Work\shots\$Theme-9b-tray-info.png"; Start-Sleep 3; Check 'it stays while the info is open' (Has '^Connected 0'); Press 'Info'
    Check 'the message goes away after its time' (Wait-For { try { $win.Current.IsOffscreen } catch { $true } } 6); Check 'the VPN is still on' (Vpn)
    Start-Process $exe | Out-Null; $small = $win; $win = Wait-For { foreach ($w in $A::RootElement.FindAll($T::Children, [Windows.Automation.PropertyCondition]::new($A::ProcessIdProperty, $proc.Id))) { $script:win = $w; if (Find 'Settings' 'Button') { return $w } } }; $script:win = $win
    Toggle 'Connect Home'; Check 'disconnects from the main window' (Wait-For { -not (Vpn) })
} finally { if (-not $proc.HasExited) { $proc.Kill() } }
# First start, and the settings page. Nothing is accepted here, so nothing on the PC changes.
'{"SetupDone":false,"Language":"en","CheckForUpdates":false,"Theme":"' + $Theme + '"}' | Set-Content "$Work\data\settings.json"
$proc = Start-Process $Exe -PassThru
try {
    Wait-For { $proc.Refresh(); $proc.MainWindowHandle -ne 0 } | Out-Null; $win = Get-Win; Shoot '10-first-start'
} finally { if (-not $proc.HasExited) { $proc.Kill(); $proc.WaitForExit() } }
'{"SetupDone":true,"Language":"en","CheckForUpdates":false,"Theme":"' + $Theme + '"}' | Set-Content "$Work\data\settings.json"
$proc = Start-Process $Exe -PassThru
try {
    Wait-For { $proc.Refresh(); $proc.MainWindowHandle -ne 0 } | Out-Null; $win = Get-Win
    Check 'settings button works' (Wait-For { Find 'Settings' 'Button' }); Press 'Settings'; Shoot '11-settings'
} finally { if (-not $proc.HasExited) { $proc.Kill() } }
$bad -eq 0 ? 'ALL PASSED' : "$bad FAILED"
