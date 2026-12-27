# Makes every release file in dist/release/<version>:  pwsh packaging/build.ps1
# -Dotnet: the .NET 10 SDK.  -Nsis: makensis.exe (NSIS 3).  -SkipStore: no Store package.
param([string]$Dotnet = 'dotnet', [string]$Nsis = 'makensis', [switch]$SkipStore)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot; $app = "$root\src\AmlutoConnector"
$version = ([xml](Get-Content "$app\AmlutoConnector.csproj")).SelectSingleNode('//Version').InnerText
$out = "$root\dist\release\$version"; $work = "$root\dist\work"
foreach ($d in $out, $work) { if (Test-Path $d) { Remove-Item $d -Recurse -Force -Confirm:$false }; New-Item -ItemType Directory $d | Out-Null }

# The official OpenVPN installer inside the full setup. For a new version, change these three lines.
$ovpn = '2.7.10'; $ovpnFile = "OpenVPN-$ovpn-I001-amd64.msi"
$ovpnHash = '77B20C83628280422CA04D8979FF61E5871592283231B258EEC63AFD1E8F3BC3'

function Invoke-Tool { param([string]$Exe, [string[]]$Arguments) & $Exe @Arguments | Select-Object -Last 12 | Out-Host; if ($LASTEXITCODE) { throw "$Exe stopped with code $LASTEXITCODE" } }
function Publish-App { param([string]$To, [string[]]$More) Invoke-Tool $Dotnet (@('publish', $app, '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true', '-p:PublishReadyToRun=true', '-p:DebugType=none', '-o', $To, '-v', 'q', '--nologo') + $More) }

"Amluto Connector $version"
Publish-App "$work\app"
Publish-App "$work\portable" '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:EnableCompressionInSingleFile=true'

# Licences of what the files include: the app, .NET, and OpenVPN in the full setup.
$net = Split-Path (Get-Command $Dotnet).Source
$notices = "$work\app\THIRD-PARTY-NOTICES.txt"
@("Amluto Connector includes the .NET runtime and the Windows Desktop runtime of Microsoft (MIT licence).", "The full setup also contains the unchanged installer of OpenVPN $ovpn from OpenVPN Inc. (GPL version 2). Its source code: see the release page.", '', ('=' * 80), '') + (Get-Content "$net\LICENSE.txt") + @('', ('=' * 80), '') + (Get-Content "$net\ThirdPartyNotices.txt") | Set-Content $notices -Encoding utf8
Copy-Item "$root\LICENSE" "$work\app\LICENSE.txt"

# File lists for the installer, so that the removal deletes only what setup installed.
$files = Get-ChildItem "$work\app" -Recurse -File; $folders = Get-ChildItem "$work\app" -Recurse -Directory | Sort-Object { $_.FullName.Length } -Descending
$cut = "$work\app".Length + 1; $in = @(); $last = $null
foreach ($f in $files) { $d = Split-Path $f.FullName.Substring($cut); if ($d -ne $last) { $in += "SetOutPath `"`$INSTDIR$(if ($d) { "\$d" })`""; $last = $d }; $in += "File `"$($f.FullName)`"" }
$in | Set-Content "$work\install.nsh" -Encoding utf8BOM
@($files | ForEach-Object { "Delete `"`$INSTDIR\$($_.FullName.Substring($cut))`"" }) + @($folders | ForEach-Object { "RMDir `"`$INSTDIR\$($_.FullName.Substring($cut))`"" }) | Set-Content "$work\remove.nsh" -Encoding utf8BOM

$msi = "$root\dist\openvpn\$ovpnFile"
if (-not (Test-Path $msi)) { New-Item -ItemType Directory -Force (Split-Path $msi) | Out-Null; Invoke-WebRequest "https://swupdate.openvpn.org/community/releases/$ovpnFile" -OutFile $msi }
if ((Get-FileHash $msi).Hash -ne $ovpnHash) { throw 'The OpenVPN installer has a wrong checksum.' }
$sign = Get-AuthenticodeSignature $msi
if ($sign.Status -ne 'Valid' -or $sign.SignerCertificate.Subject -notmatch '^CN=OpenVPN Inc\.') { throw 'The OpenVPN installer has no valid signature of OpenVPN Inc.' }

$same = @('/V2', '/INPUTCHARSET', 'UTF8', "/DVERSION=$version", "/DLISTS=$work")
Invoke-Tool python @('-X', 'utf8', "$PSScriptRoot\languages.py")
Push-Location $PSScriptRoot
try {
    Invoke-Tool $Nsis ($same + "/DOUT=$out\AmlutoConnector-$version-setup.exe" + 'installer.nsi')
    Invoke-Tool $Nsis ($same + "/DOUT=$out\AmlutoConnector-$version-full-setup.exe" + '/DFULL' + "/DOVPN_MSI=$msi" + "/DOVPN_VERSION=$ovpn" + "/DOVPN_HASH=$ovpnHash" + 'installer.nsi')
} finally { Pop-Location }
Copy-Item "$work\portable\AmlutoConnector.exe" "$out\AmlutoConnector-$version-portable.exe"
Copy-Item $notices $out

if (-not $SkipStore) { & "$PSScriptRoot\store.ps1" -Dotnet $Dotnet -Version $version -Out $work }

$scan = "$env:ProgramFiles\Windows Defender\MpCmdRun.exe"
foreach ($f in Get-ChildItem $out -Filter *.exe) { & $scan -Scan -ScanType 3 -File $f.FullName -DisableRemediation | Out-Null; if ($LASTEXITCODE) { throw "Defender found a problem in $($f.Name)" }; "Defender: $($f.Name) is clean" }
Get-ChildItem $out -File | Where-Object Name -ne 'SHA256SUMS.txt' | ForEach-Object { "$((Get-FileHash $_.FullName).Hash.ToLower())  $($_.Name)" } | Set-Content "$out\SHA256SUMS.txt"
Get-ChildItem $out | Format-Table Name, @{ n = 'MB'; e = { [math]::Round($_.Length / 1MB, 1) } } -AutoSize
