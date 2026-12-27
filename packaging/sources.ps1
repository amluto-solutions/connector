# Downloads the source code of the GPL parts of the OpenVPN installer in the full setup, at the versions of its own build recipe.
#   pwsh packaging/sources.ps1 -Out dist/release/<version>
param([Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'
# OpenVPN 2.7.10-I001. For a new version: the commit "Prepare release of ..." in OpenVPN/openvpn-build, its src folder and windows-msi/version.m4.
$parts = [ordered]@{
    'openvpn-build'    = 'OpenVPN/openvpn-build/archive/e212936879e7f25ae08c85ca839d60109c5bb963'
    'openvpn'          = 'OpenVPN/openvpn/archive/fa51f369c51806271a75be813169e368dc13885d'
    'openvpn-gui'      = 'OpenVPN/openvpn-gui/archive/d0a31b51ae2ab2d18d88c6e94cf6e38922ea1ba5'
    'ovpn-backports'   = 'OpenVPN/ovpn-backports/archive/9e1113759d6b3e8ecd2d1dfcc30abc50bee2a09d'
    'tap-windows6'     = 'OpenVPN/tap-windows6/archive/refs/tags/9.27.0'
    'ovpn-dco-win'     = 'OpenVPN/ovpn-dco-win/archive/refs/tags/2.8.15'
    'openvpnserv2'     = 'OpenVPN/openvpnserv2/archive/refs/tags/2.0.1.0'
    'easy-rsa'         = 'OpenVPN/easy-rsa/archive/refs/tags/v3.2.7'
}
$work = Join-Path ([IO.Path]::GetTempPath()) "ovpn-src-$([guid]::NewGuid().ToString('N'))"; New-Item -ItemType Directory $work | Out-Null
try {
    foreach ($p in $parts.GetEnumerator()) { Invoke-WebRequest "https://github.com/$($p.Value).tar.gz" -OutFile "$work\$($p.Key).tar.gz"; "$($p.Key): $([math]::Round((Get-Item "$work\$($p.Key).tar.gz").Length / 1MB, 1)) MB" }
    # LZO is also under the GPL.
    Invoke-WebRequest 'https://www.oberhumer.com/opensource/lzo/download/lzo-2.10.tar.gz' -OutFile "$work\lzo-2.10.tar.gz"
    if ((Get-FileHash "$work\lzo-2.10.tar.gz").Hash -ne 'C0F892943208266F9B6543B3AE308FAB6284C5C90E627931446FB49B4221A072') { throw 'LZO has a wrong checksum.' }
    Compress-Archive "$work\*" "$Out\OpenVPN-2.7.10-source.zip" -CompressionLevel NoCompression -Force
} finally { Remove-Item $work -Recurse -Force -Confirm:$false }
Get-ChildItem $Out -File | Where-Object Name -ne 'SHA256SUMS.txt' | ForEach-Object { "$((Get-FileHash $_.FullName).Hash.ToLower())  $($_.Name)" } | Set-Content "$Out\SHA256SUMS.txt"
