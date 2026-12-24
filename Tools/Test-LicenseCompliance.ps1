<#
.SYNOPSIS
Checks that the licenses and notices are complete and lists the license of every distributed package.

.DESCRIPTION
Run it after the application and the plugins were built. It fails if a required file or an original
author is missing, if a package has a license that licenses\packages.json does not know, or if
THIRD_PARTY_NOTICES.md does not name a distributed package. It does not judge whether the licenses
are compatible with each other: LICENSE_COMPLIANCE.md lists the open questions.
#>
param(
    [Parameter(Mandatory)] [string] $BuildDir,
    [Parameter(Mandatory)] [string] $ReportPath
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$problems = [System.Collections.Generic.List[string]]::new()

# The notices
$copying = Get-Content (Join-Path $root 'COPYING.txt') -Raw
if ($copying -notmatch 'GNU GENERAL PUBLIC LICENSE\s+Version 2, June 1991') { $problems.Add('COPYING.txt is not the text of the GPL version 2') }
$required = @{
    'CREDITS.md'                          = 'Felix Deimel', 'Riley McArdle', 'David Sparer', 'Sean Kaim', 'Faryan Rezagholi', 'Dimitrij Gorodeckij', 'Phillip Piper', 'Simon Tatham'
    'README.md'                           = 'based on', 'mRemoteNG', 'COPYING.txt'
    'LICENSE_COMPLIANCE.md'               = 'mRemoteNG', 'GPL'
    'mRemoteNG\Properties\AssemblyInfo.tt' = 'Riley McArdle', 'Felix Deimel', 'mRemoteNG Dev Team'
}
foreach ($file in $required.Keys) {
    $path = Join-Path $root $file
    if (!(Test-Path $path)) { $problems.Add("$file is missing"); continue }
    $text = Get-Content $path -Raw
    foreach ($part in $required[$file]) { if (!$text.Contains($part)) { $problems.Add("$file does not contain '$part'") } }
}
foreach ($file in 'COPYING.txt', 'CREDITS.md', 'THIRD_PARTY_NOTICES.md', 'GPL-3.0.txt', 'Apache-2.0.txt') {
    if (!(Test-Path (Join-Path $BuildDir "Licenses\$file"))) { $problems.Add("The build output does not contain Licenses\$file") }
}

# The packages
$policy = Get-Content (Join-Path $root 'licenses\packages.json') -Raw | ConvertFrom-Json -AsHashtable
$notices = Get-Content (Join-Path $root 'THIRD_PARTY_NOTICES.md') -Raw
$packages = [ordered]@{}
$projects = @('mRemoteNG\mRemoteNG.csproj') + @(Get-ChildItem $root -Filter 'mRemoteNG.Plugins.*' -Directory | Where-Object Name -notlike '*.Tests' | ForEach-Object { "$($_.Name)\$($_.Name).csproj" })
foreach ($project in $projects) {
    $assetsFile = Join-Path $root (Split-Path $project) 'obj\project.assets.json'
    if (!(Test-Path $assetsFile)) { $problems.Add("$project was not restored"); continue }
    $assets = Get-Content $assetsFile -Raw | ConvertFrom-Json -AsHashtable
    foreach ($target in $assets.targets.Values) {
        foreach ($name in $target.Keys) {
            $library = $target[$name]
            if ($library.type -ne 'package') { continue }
            # A package without files for the output, such as an analyzer, is not distributed.
            $files = @(foreach ($kind in 'runtime', 'native', 'runtimeTargets', 'resource') { if ($library[$kind]) { $library[$kind].Keys } }) | Where-Object { $_ -notlike '*/_._' }
            if (!$files) { continue }
            $folder = $assets.packageFolders.Keys | ForEach-Object { Join-Path $_ $assets.libraries[$name].path } | Where-Object { Test-Path $_ } | Select-Object -First 1
            $packages[$name] = $folder
        }
    }
}

$licenseTexts = [System.Collections.Generic.List[string]]::new()
$rows = foreach ($name in $packages.Keys | Sort-Object) {
    $id, $version = $name -split '/'
    $nuspec = [xml](Get-Content (Get-ChildItem $packages[$name] -Filter *.nuspec -File)[0].FullName -Raw)
    $metadata = $nuspec.package.metadata
    $license = $metadata.SelectSingleNode("*[local-name()='license']")
    $declared = if ($license -and $license.GetAttribute('type') -eq 'expression') { $license.InnerText }
        elseif ($license) { "file: $($license.InnerText)" }
        elseif ($metadata.licenseUrl) { $metadata.licenseUrl }
        else { 'none' }
    if ($declared.StartsWith('file: ')) {
        $text = Get-Content (Join-Path $packages[$name] $license.InnerText)
        '', "## License of $id $version", '', '```text', $text, '```' | ForEach-Object { $_ } | ForEach-Object { $licenseTexts.Add($_) }
    }
    $reviewed = $policy.reviewed[$id]
    $result = if ($policy.known -contains $declared) { $declared }
        elseif ($reviewed -and $reviewed.declared -eq $declared) { $reviewed.license }
        else { $problems.Add("$id $version declares the license '$declared', which licenses\packages.json does not know"); 'UNKNOWN' }
    if ($notices -notmatch "(?m)^\| $([regex]::Escape($id)) \|") { $problems.Add("THIRD_PARTY_NOTICES.md does not name $id") }
    [pscustomobject]@{ Id = $id; Version = $version; License = $result; Declared = $declared; Copyright = "$($metadata.copyright)".Trim() -replace '\s+', ' '; Authors = "$($metadata.authors)".Trim(); Url = "$($metadata.projectUrl)" }
}

$report = @("# Packages distributed with Huherko Remote", '', '| Package | Version | License | Declared in the package | Copyright | Authors | Project |', '|-|-|-|-|-|-|-|')
$report += $rows | ForEach-Object { "| $($_.Id) | $($_.Version) | $($_.License) | $($_.Declared) | $($_.Copyright -replace '\|', '/') | $($_.Authors -replace '\|', '/') | $($_.Url) |" }
$report += '', "Problems: $($problems.Count)"
$report += $problems | ForEach-Object { "- $_" }
Set-Content $ReportPath ($report + $licenseTexts) -Encoding utf8
$report + $licenseTexts | Write-Host
if ($problems.Count -gt 0) {
    $problems | ForEach-Object { Write-Host "::error title=License compliance::$_" }
    exit 1
}
Write-Host "License check passed: $(@($rows).Count) packages"
