<#
.SYNOPSIS
Checks that the WiX packages come from Build-Wix.ps1 and that NuGet has no others.

.DESCRIPTION
Run it after the installer was built. NuGet unpacks every package it uses into its package folder, so a released WiX
package that any project took would be there. On a computer that built older versions of the installer, they still are.
#>
$ErrorActionPreference = 'Stop'
$source = Get-Content (Join-Path $PSScriptRoot 'source.json') -Raw | ConvertFrom-Json
$feed = Join-Path $PSScriptRoot 'packages'
$build = Get-Content (Join-Path $feed 'build.json') -Raw | ConvertFrom-Json -AsHashtable
if ($build.commit -ne $source.commit -or $build.version -ne $source.version) { throw "The packages were built from $($build.commit) as $($build.version)" }

$expected = @($source.packages | ForEach-Object { "$_.$($source.version).nupkg" })
foreach ($file in $expected) {
    if ((Get-FileHash (Join-Path $feed $file) -Algorithm SHA256).Hash -ne $build.packages[$file]) { throw "$file is not the one that was built" }
}
$others = @(Get-ChildItem $feed -Filter '*.nupkg' | Where-Object Name -NotIn $expected)
if ($others.Count -gt 0) { throw "Unexpected packages in ${feed}: $($others.Name)" }

$folder = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $HOME '.nuget\packages' }
$used = @(Get-ChildItem $folder -Directory -Filter 'wix*' | Get-ChildItem -Filter '*.nupkg' -File -Recurse)
foreach ($file in $used) {
    # NuGet writes the file names in lower case; the keys of the table are compared without case.
    $hash = $build.packages.GetEnumerator() | Where-Object Key -EQ $file.Name | ForEach-Object Value
    if (!$hash -or (Get-FileHash $file.FullName -Algorithm SHA256).Hash -ne $hash) { throw "$($file.FullName) was not built from source" }
    Write-Host "Built from $($build.commit): $($file.Name)"
}
if ($used.Count -ne $expected.Count) { throw "NuGet used $($used.Count) WiX packages instead of $($expected.Count)" }
