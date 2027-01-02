<#
.SYNOPSIS
Signs our own program files and installers, or prepares and checks them for a service that signs.

.DESCRIPTION
.github/actions/sign calls it; the documentation is in docs/CODE_SIGNING.md. The private key of a code signing certificate is never
a file: it stays in a cloud service, or in hardware that Windows shows as a certificate in its store.

Collect copies our files from Path into Staging, in the same folders. Files of others are never taken, not even unsigned ones.
Sign    signs the files in Staging with the certificate from the certificate store that has this Thumbprint.
Apply   checks that every file in Signed is the one from Path, now with a valid signature, and puts it there.
#>
param(
    [Parameter(Mandatory)] [ValidateSet('Collect', 'Sign', 'Apply')] [string] $Action,
    [string] $Path,
    [string] $Staging,
    [string] $Signed = $Staging,
    [string] $Thumbprint,
    # A signature without a time stamp is worthless after the certificate has expired, so 'none' is for tests only.
    [string] $TimestampUrl = 'http://time.certum.pl'
)

$ErrorActionPreference = 'Stop'

# The names of our projects, and of the installer. Everything else in a build was made by others: libraries, PuTTYNG, the runtime
# of .NET, and the Interop files that describe a library of Windows.
$own = '^(HuherkoRemote(\..+)?|ExternalConnectors(\.resources)?)\.(dll|exe)$|^HuherkoRemote-.+\.msi$'

function Get-File([string] $Root) {
    if (!(Test-Path $Root -PathType Container)) { throw "The folder '$Root' does not exist" }
    Get-ChildItem $Root -File -Recurse | Sort-Object FullName |
        ForEach-Object { [pscustomobject]@{ Relative = [System.IO.Path]::GetRelativePath((Resolve-Path $Root).Path, $_.FullName); Name = $_.Name; FullName = $_.FullName } }
}

# What the file is without its signature. Signing a program changes three things: the checksum, the entry for the signature, and
# the signature itself at the end, which starts at a multiple of 8 bytes.
function Get-ContentHash([string] $File) {
    $bytes = [System.IO.File]::ReadAllBytes($File)
    $header = [System.BitConverter]::ToInt32($bytes, 0x3c)
    if ([System.Text.Encoding]::ASCII.GetString($bytes, $header, 2) -ne 'PE') { throw "$File is no program file" }
    $options = $header + 24
    $directories = $options + ([System.BitConverter]::ToUInt16($bytes, $options) -eq 0x20b ? 112 : 96)
    $signature = $directories + 4 * 8
    $start = [System.BitConverter]::ToInt32($bytes, $signature)
    $length = $start -eq 0 ? $bytes.Length : $start
    [System.Array]::Clear($bytes, $options + 64, 4)
    [System.Array]::Clear($bytes, $signature, 8)
    $padded = [byte[]]::new([int] ([System.Math]::Ceiling($length / 8) * 8))
    [System.Array]::Copy($bytes, $padded, $length)
    [Convert]::ToHexString([System.Security.Cryptography.SHA256]::HashData($padded))
}

switch ($Action) {
    'Collect' {
        $files = @(Get-File $Path | Where-Object Name -match $own)
        if ($files.Count -eq 0) { throw "There is nothing of ours in '$Path'" }
        foreach ($file in $files) {
            if ((Get-AuthenticodeSignature $file.FullName).Status -ne 'NotSigned') { throw "$($file.Relative) is signed already" }
            $target = Join-Path $Staging $file.Relative
            New-Item (Split-Path $target) -ItemType Directory -Force | Out-Null
            Copy-Item $file.FullName $target
        }
        Write-Host "Ours, to be signed: $($files.Count)"
        $files | ForEach-Object { Write-Host "  $($_.Relative)" }
        $others = @(Get-File $Path | Where-Object { $_.Name -match '\.(dll|exe|msi)$' -and $_.Name -notmatch $own })
        Write-Host "Made by others, left as they are: $($others.Count)"
    }

    'Sign' {
        if ($Thumbprint -notmatch '^[0-9A-Fa-f]{40}$') { throw 'The thumbprint of the certificate has 40 hexadecimal digits' }
        $certificate = Get-Item "Cert:\CurrentUser\My\$Thumbprint", "Cert:\LocalMachine\My\$Thumbprint" -ErrorAction Ignore | Select-Object -First 1
        if (!$certificate) { throw 'The certificate is not in the certificate store. With SimplySign, connect SimplySign Desktop first' }
        $signtool = @(Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\10.*\x64\signtool.exe" -ErrorAction Ignore | Sort-Object { [version] $_.Directory.Parent.Name })[-1]
        if (!$signtool) { throw 'signtool.exe was not found. It is part of the Windows SDK' }
        $arguments = @('sign', '/sha1', $Thumbprint, '/fd', 'sha256', '/d', 'Huherko Remote')
        if ($certificate.PSParentPath -like '*LocalMachine*') { $arguments += '/sm' }
        if ($TimestampUrl -ne 'none') { $arguments += '/tr', $TimestampUrl, '/td', 'sha256' }
        & $signtool.FullName @arguments @((Get-File $Staging).FullName)
        if ($LASTEXITCODE -ne 0) { throw "signtool failed with exit code $LASTEXITCODE" }
    }

    'Apply' {
        $expected = @(Get-File $Path | Where-Object Name -match $own)
        $found = @(Get-File $Signed)
        $difference = @(Compare-Object @($expected.Relative) @($found.Relative))
        if ($difference.Count -gt 0) { throw "Other files came back than were sent: $($difference.InputObject -join ', ')" }

        $signers = @{}
        foreach ($file in $expected) {
            $new = Join-Path $Signed $file.Relative
            $signature = Get-AuthenticodeSignature $new
            if ($signature.Status -ne 'Valid') { throw "The signature of $($file.Relative) is not valid: $($signature.Status), $($signature.StatusMessage)" }
            if (!$signature.TimeStamperCertificate -and $TimestampUrl -ne 'none') { throw "The signature of $($file.Relative) has no time stamp" }
            if ($file.Name -notlike '*.msi' -and (Get-ContentHash $new) -ne (Get-ContentHash $file.FullName)) { throw "$($file.Relative) is not the file that was sent" }
            $signers[$signature.SignerCertificate.Thumbprint] = $signature.SignerCertificate.Subject
        }
        if ($signers.Count -ne 1) { throw "The files were signed with $($signers.Count) certificates: $($signers.Values -join '; ')" }
        foreach ($file in $expected) { Copy-Item (Join-Path $Signed $file.Relative) $file.FullName -Force }
        $text = "Signed: $($expected.Count) files by $($signers.Values -join ''), SHA-1 $($signers.Keys -join '')"
        Write-Host $text
        if ($env:GITHUB_STEP_SUMMARY) { Add-Content $env:GITHUB_STEP_SUMMARY "$text`n" }
    }
}
