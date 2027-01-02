<#
.SYNOPSIS
Writes the file that the program reads to find an update: update.txt for the installer, update-portable.txt for the portable edition.

.DESCRIPTION
AppUpdater compares Version with its own, checks the SHA-512 of the download and, for the installer, the thumbprint of the certificate.
Without a signature there is no thumbprint. The installed program then shows the new version and opens the page with the downloads.
Nothing reads these files unless an address for updates is set in HuherkoRemote.dll.config.
#>
param(
    [Parameter(Mandatory)] [string] $Package,
    # The HuherkoRemote.exe in the package. It has the version with the number of the build.
    [Parameter(Mandatory)] [string] $Program,
    [Parameter(Mandatory)] [string] $Tag,
    [Parameter(Mandatory)] [string] $OutputPath
)

$ErrorActionPreference = 'Stop'
$repository = 'https://github.com/traczpol-ai/Mremote-Huherko'
$version = (Get-Item $Program).VersionInfo.FileVersion
if ($version -notmatch '^\d+\.\d+\.\d+\.\d+$') { throw "$Program has the version '$version'" }

$lines = @(
    "Version: $version"
    "dURL: $repository/releases/download/$Tag/$(Split-Path $Package -Leaf)"
    "clURL: $repository/raw/$Tag/CHANGELOG.md"
)
if ($Package -like '*.msi') {
    $signature = Get-AuthenticodeSignature $Package
    if ($signature.Status -eq 'Valid') { $lines += "CertificateThumbprint: $($signature.SignerCertificate.Thumbprint)" }
    elseif ($signature.Status -ne 'NotSigned') { throw "The signature of $Package is not valid: $($signature.Status)" }
}
$lines += "Checksum: $((Get-FileHash $Package -Algorithm SHA512).Hash)"
Set-Content $OutputPath $lines -Encoding utf8
$lines | Write-Host
