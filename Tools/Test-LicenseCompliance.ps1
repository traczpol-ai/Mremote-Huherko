<#
.SYNOPSIS
Checks that the licenses and notices are complete and lists the license of every distributed package.

.DESCRIPTION
Run it after the application and the plugins were built. It fails if a required file or an original
author is missing, if a package has a license that licenses\packages.json does not know, if the output
lacks the text of the license of a package or a notice that the package contains, or if the list in
THIRD_PARTY_NOTICES.md differs from the distributed packages. It also fails if a package has a license
that does not fit the GPL 2, such as Apache 2.0 or GPL 3, if the output contains the Windows SDK projection for .NET, or if its texts mention one of these licenses
and licenses\packages.json does not explain why. LICENSE_COMPLIANCE.md has the open questions.
#>
param(
    [Parameter(Mandatory)] [string] $BuildDir,
    [Parameter(Mandatory)] [string] $ReportPath,
    # Writes the packages as JSON for Tools\New-Sbom.ps1
    [string] $DataPath
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$problems = [System.Collections.Generic.List[string]]::new()

# What the text of each license contains. MIT and BSD ask for the copyright notice next to it.
$licenseTexts = @{
    'MIT'                              = 'Permission is hereby granted, free of charge', 'copyright'
    'BSD-3-Clause'                     = 'Redistributions? of source code must retain|Redistribution and use in source and binary forms', 'copyright'
    'BSD-2-Clause'                     = 'Redistribution and use in source and binary forms', 'copyright'
    'GPL-2.0-only'                     = 'GNU GENERAL PUBLIC LICENSE', 'Version 2, June 1991', 'END OF TERMS AND CONDITIONS'
    'GPL-2.0-only WITH Universal-FOSS-exception-1.0' = 'GNU GENERAL PUBLIC LICENSE', 'Version 2, June 1991', 'Universal FOSS Exception'
    'Public domain'                    = 'public domain'
    'Microsoft Software License Terms' = 'MICROSOFT SOFTWARE LICENSE TERMS'
}

# The program is distributed under the GPL 2. This list stands here and not in licenses\packages.json, so that
# a new entry there does not let in a license that nobody compared with the GPL 2.
$fitsGpl2 = 'MIT', 'BSD-2-Clause', 'BSD-3-Clause', 'Public domain', 'GPL-2.0-only', 'GPL-2.0-or-later', 'GPL-2.0-only WITH Universal-FOSS-exception-1.0'
$doesNotFit = 'Apache License|Apache-2\.0|GNU (Lesser |Affero )?General Public License,? \(?v(ersion )?3|\b[AL]?GPL[ -]?v?3'
foreach ($text in 'Apache License, Version 2.0', 'GPL-3.0-or-later', 'GPLv3', 'GNU General Public License, version 3') { if ($text -notmatch $doesNotFit) { throw "The check does not recognize '$text'" } }
foreach ($text in 'GPL-2.0-only', 'GNU General Public License, version 2', 'BSD 3-Clause') { if ($text -match $doesNotFit) { throw "The check mistakes '$text'" } }

# The notices
$copying = Get-Content (Join-Path $root 'COPYING.txt') -Raw
if ($copying -notmatch 'GNU GENERAL PUBLIC LICENSE\s+Version 2, June 1991') { $problems.Add('COPYING.txt is not the text of the GPL version 2') }
$required = @{
    'CREDITS.md'                          = 'Felix Deimel', 'Riley McArdle', 'David Sparer', 'Sean Kaim', 'Faryan Rezagholi', 'Dimitrij Gorodeckij', 'Phillip Piper', 'Simon Tatham'
    'README.md'                           = 'based on', 'mRemoteNG', 'COPYING.txt'
    'LICENSE_COMPLIANCE.md'               = 'mRemoteNG', 'GPL'
    'HuherkoRemote\HuherkoRemote.csproj'  = 'Riley McArdle', 'Felix Deimel', 'mRemoteNG Dev Team'
}
foreach ($file in $required.Keys) {
    $path = Join-Path $root $file
    if (!(Test-Path $path)) { $problems.Add("$file is missing"); continue }
    $text = Get-Content $path -Raw
    foreach ($part in $required[$file]) { if (!$text.Contains($part)) { $problems.Add("$file does not contain '$part'") } }
}

$delivered = Join-Path $BuildDir 'Licenses'
$components = Get-ChildItem (Join-Path $root 'licenses\components') -File | ForEach-Object { "components\$($_.Name)" }
foreach ($file in @('README.txt', 'COPYING.txt', 'CREDITS.md', 'THIRD_PARTY_NOTICES.md', 'MS-RL.txt') + $components) {
    if (!(Test-Path (Join-Path $delivered $file))) { $problems.Add("The build output does not contain Licenses\$file") }
}

# The packages
$policy = Get-Content (Join-Path $root 'licenses\packages.json') -Raw | ConvertFrom-Json -AsHashtable
$packages = [ordered]@{}
$contents = @{}
$projects = @('HuherkoRemote\HuherkoRemote.csproj') + @(Get-ChildItem $root -Filter 'HuherkoRemote.Plugins.*' -Directory | Where-Object Name -notlike '*.Tests' | ForEach-Object { "$($_.Name)\$($_.Name).csproj" })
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
            # All programs of the package: some packages, such as WebView2, copy their files with a build target.
            $contents[$name] = @{ FileNames = @(Get-ChildItem $folder -Recurse -File -Include *.dll, *.exe | ForEach-Object Name | Sort-Object -Unique); DependsOn = @($library.dependencies.Keys | Where-Object { $_ }) }
        }
    }
}

$rows = foreach ($name in $packages.Keys | Sort-Object) {
    $id, $version = $name -split '/'
    $nuspec = [xml](Get-Content (Get-ChildItem $packages[$name] -Filter *.nuspec -File)[0].FullName -Raw)
    $metadata = $nuspec.package.metadata
    $license = $metadata.SelectSingleNode("*[local-name()='license']")
    $declared = if ($license -and $license.GetAttribute('type') -eq 'expression') { $license.InnerText }
        elseif ($license) { "file: $($license.InnerText)" }
        elseif ($metadata.licenseUrl) { $metadata.licenseUrl }
        else { 'none' }
    $reviewed = $policy.reviewed[$id]
    $result = if ($policy.known -contains $declared) { $declared }
        elseif ($reviewed -and $reviewed.declared -eq $declared) { $reviewed.license }
        else { $problems.Add("$id $version declares the license '$declared', which licenses\packages.json does not know"); 'UNKNOWN' }

    if ($result -ne 'UNKNOWN' -and $result -notin $fitsGpl2) { $problems.Add("$id $version has the license '$result', which does not fit the GPL 2 of the program") }

    # Everything about the license that the package contains has to be delivered as it is.
    $target = Join-Path $delivered "Packages\$id"
    $own = @(Get-ChildItem $packages[$name] -File -Recurse | Where-Object { $_.Name -match '^(.*licen[cs]e.*|.*notice.*|copying.*)$' -and $_.Extension -notin '.dll', '.xml' } |
        ForEach-Object { [System.IO.Path]::GetRelativePath($packages[$name], $_.FullName) } | Where-Object { $_ -notlike 'contentFiles\*' })
    foreach ($file in $own) {
        $copy = Join-Path $target $file
        if (!(Test-Path $copy)) { $problems.Add("The build output lacks $file of $id") }
        elseif ((Get-FileHash $copy).Hash -ne (Get-FileHash (Join-Path $packages[$name] $file)).Hash) { $problems.Add("$file of $id was changed in the build output") }
    }
    $texts = @(if (Test-Path $target) { Get-ChildItem $target -File -Recurse })
    # The notices about parts of a package have licenses too, but not the one of the package.
    $complete = $texts | Where-Object Name -NotLike '*notice*' | Where-Object { $text = Get-Content $_.FullName -Raw; !($licenseTexts[$result] | Where-Object { $text -notmatch $_ }) }
    if (!$licenseTexts[$result]) { $problems.Add("The check does not know the text of the license '$result' of $id") }
    elseif (!$complete) { $problems.Add("The build output has no complete text of the license $result for $id") }
    [pscustomobject]@{ Id = $id; Version = $version; License = $result; Declared = $declared; Files = ($texts | ForEach-Object { [System.IO.Path]::GetRelativePath($target, $_.FullName) }) -join ', '; FromPackage = $own.Count; Url = "$($metadata.projectUrl)" }
}

# The list for people has to name the same packages with the same licenses.
$listed = @{}
$section = (Get-Content (Join-Path $root 'THIRD_PARTY_NOTICES.md') -Raw) -replace '(?s)^.*?\n## Packages', '' -replace '(?s)\n## .*$', ''
foreach ($row in [regex]::Matches($section, '(?m)^\| ([^|]+) \| ([^|]+) \|')) { $listed[$row.Groups[1].Value] = $row.Groups[2].Value }
foreach ($row in $rows) {
    if (!$listed.ContainsKey($row.Id)) { $problems.Add("THIRD_PARTY_NOTICES.md does not name $($row.Id)") }
    elseif ($listed[$row.Id] -ne $row.License) { $problems.Add("THIRD_PARTY_NOTICES.md has the license '$($listed[$row.Id])' for $($row.Id) instead of '$($row.License)'") }
}
foreach ($id in $listed.Keys | Where-Object { $_ -ne 'Package' -and $_ -notin $rows.Id }) { $problems.Add("THIRD_PARTY_NOTICES.md names $id, which is not distributed") }

# The Windows SDK projection for .NET (Windows SDK License Terms) came from the .NET SDK, which the packages above do not show.
$windowsSdk = @(Get-ChildItem $BuildDir -File -Recurse | Where-Object Name -Match '^(Microsoft\.Windows\.SDK\.|WinRT\.)')
Write-Host "Files of the Windows SDK projection: $($windowsSdk.Count)"
if ($windowsSdk) { $problems.Add("The build output contains files under the Windows SDK License Terms, which do not fit the GPL 2: $($windowsSdk.Name -join ', ')") }

# The .NET runtime is only part of a self-contained build.
$hasRuntime = Test-Path (Join-Path $BuildDir 'coreclr.dll')
if ($hasRuntime) {
    # Licenses.targets leaves out its notices, so none of its files may be delivered either.
    $aspNet = @(Get-ChildItem $BuildDir -File -Recurse | Where-Object Name -Match '^(Microsoft\.AspNetCore|aspnetcorev2)')
    Write-Host "Files of the ASP.NET Core runtime: $($aspNet.Count)"
    if ($aspNet) { $problems.Add("The build output contains the ASP.NET Core runtime without its notices: $(($aspNet.Name | Select-Object -First 5) -join ', ')") }
    foreach ($pack in 'Microsoft.NETCore.App.Runtime', 'Microsoft.WindowsDesktop.App.Runtime') {
        $folder = @(Get-ChildItem (Join-Path $delivered 'Packages') -Directory -Filter "$pack.*")
        if ($folder.Count -ne 1) { $problems.Add("The build output has $($folder.Count) folders with notices of $pack instead of 1"); continue }
        $files = @(Get-ChildItem $folder[0] -File -Recurse)
        Write-Host "Notices of $($folder[0].Name): $(($files | ForEach-Object { "$($_.Name) ($($_.Length) bytes)" }) -join ', ')"
        $license = $files | Where-Object Name -NotLike '*notice*' | Where-Object { $text = Get-Content $_.FullName -Raw; !($licenseTexts['MIT'] | Where-Object { $text -notmatch $_ }) }
        if (!$license) { $problems.Add("The build output lacks the license of $pack") }
        if (!($files | Where-Object Name -Like '*notice*')) { $problems.Add("The build output lacks the notices of other projects in $pack") }
    }
}

# The own license of a component can fit although parts of it are under another one.
$mentions = @(foreach ($folder in Get-ChildItem (Join-Path $delivered 'Packages') -Directory) {
    $files = @(Get-ChildItem $folder -File -Recurse | Where-Object { (Get-Content $_.FullName -Raw) -match $doesNotFit })
    if (!$files) { continue }
    if (!$policy.mentions[$folder.Name]) { $problems.Add("The texts of $($folder.Name) mention a license that does not fit the GPL 2: $($files.Name -join ', ')") }
    "$($folder.Name): $($policy.mentions[$folder.Name])"
})

# The offer of the source code has to lead to this commit and to the versions that are distributed.
$readmeFile = Join-Path $delivered 'README.txt'
if (Test-Path $readmeFile) {
    $readme = Get-Content $readmeFile -Raw
    $commit = git -C $root rev-parse HEAD
    if ($LASTEXITCODE -ne 0) { throw "Reading the commit failed with exit code $LASTEXITCODE" }
    $expected = @("/Mremote-Huherko/tree/$commit") + @($rows | Where-Object License -like 'GPL-*' | ForEach-Object { "$($_.Id) $($_.Version)" })
    foreach ($part in $expected) { if (!$readme.Contains($part)) { $problems.Add("Licenses\README.txt does not lead to the source code of '$part'") } }
}

if ($DataPath) {
    $data = foreach ($row in $rows) {
        $name = "$($row.Id)/$($row.Version)"
        $hash = Get-ChildItem $packages[$name] -Filter *.nupkg.sha512 -File | Select-Object -First 1
        $sha512 = if ($hash) { [Convert]::ToHexString([Convert]::FromBase64String((Get-Content $hash.FullName -Raw).Trim())).ToLowerInvariant() } else { '' }
        [ordered]@{ Id = $row.Id; Version = $row.Version; License = $row.License; Url = $row.Url; Sha512 = $sha512; FileNames = $contents[$name].FileNames; DependsOn = $contents[$name].DependsOn }
    }
    ConvertTo-Json @($data) -Depth 4 | Set-Content $DataPath -Encoding utf8
}

$report = @("# Packages distributed with Huherko Remote", '', "Contains the .NET runtime: $hasRuntime", '', '| Package | Version | License | Declared in the package | License files in the output | Of them from the package | Project |', '|-|-|-|-|-|-|-|')
$report += $rows | ForEach-Object { "| $($_.Id) | $($_.Version) | $($_.License) | $($_.Declared) | $($_.Files) | $($_.FromPackage) | $($_.Url) |" }
$report += '', 'Texts that mention Apache 2.0 or GPL 3:', '' + @($mentions | ForEach-Object { "- $_" })
$report += '', "Problems: $($problems.Count)"
$report += $problems | ForEach-Object { "- $_" }
Set-Content $ReportPath $report -Encoding utf8
$report | Write-Host
if ($problems.Count -gt 0) {
    $problems | ForEach-Object { Write-Host "::error title=License compliance::$_" }
    exit 1
}
Write-Host "License check passed: $(@($rows).Count) packages"
