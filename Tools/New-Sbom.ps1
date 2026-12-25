<#
.SYNOPSIS
Writes the software bill of materials of one distribution as CycloneDX 1.6.

.DESCRIPTION
The packages come from Tools\Test-LicenseCompliance.ps1 -DataPath, which reads them from the build and checks their
licenses. The components that no package manager knows, such as PuTTYNG or WiX, are in licenses\sbom.json. It fails if that file and
THIRD_PARTY_NOTICES.md name different components, or if the build output contains a library that belongs to none of them.
#>
param(
    [Parameter(Mandatory)] [string] $BuildDir,
    [Parameter(Mandatory)] [string] $PackageData,
    [Parameter(Mandatory)] [string] $OutputPath,
    # For the MSI, which also contains parts of WiX
    [switch] $Installer
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$problems = [System.Collections.Generic.List[string]]::new()
$packages = @(Get-Content $PackageData -Raw | ConvertFrom-Json -AsHashtable)
$extra = Get-Content (Join-Path $root 'licenses\sbom.json') -Raw | ConvertFrom-Json -AsHashtable
$commit = git -C $root rev-parse HEAD
if ($LASTEXITCODE -ne 0) { throw "Reading the commit failed with exit code $LASTEXITCODE" }

function Get-License([string] $license) {
    if ($license -match ' WITH | OR | AND ') { return , @([ordered]@{ expression = $license }) }
    if ($license -eq 'Public domain') { return , @([ordered]@{ license = [ordered]@{ name = $license } }) }
    , @([ordered]@{ license = [ordered]@{ id = $license } })
}

# Both lists have to name the same components.
$section = (Get-Content (Join-Path $root 'THIRD_PARTY_NOTICES.md') -Raw) -replace '(?s)^.*?\n## Source code and files in this repository', '' -replace '(?s)\n## .*$', ''
$notices = @([regex]::Matches($section, '(?m)^\| ([^|]+) \|') | ForEach-Object { $_.Groups[1].Value } | Where-Object { $_ -ne 'Component' })
foreach ($notice in $notices) { if (!($extra.components | Where-Object { $notice.StartsWith($_.notice) })) { $problems.Add("licenses\sbom.json has no entry for '$notice'") } }
foreach ($entry in $extra.components) { if (!($notices | Where-Object { $_.StartsWith($entry.notice) })) { $problems.Add("THIRD_PARTY_NOTICES.md does not name '$($entry.notice)'") } }

$components = [System.Collections.Generic.List[object]]::new()
$dependencies = [System.Collections.Generic.List[object]]::new()
$refs = @{}
foreach ($package in $packages) { $refs[$package.Id] = "pkg:nuget/$($package.Id)@$($package.Version)" }
foreach ($package in $packages) {
    $component = [ordered]@{ type = 'library'; 'bom-ref' = $refs[$package.Id]; name = $package.Id; version = $package.Version }
    if ($package.Sha512) { $component.hashes = @([ordered]@{ alg = 'SHA-512'; content = $package.Sha512 }) }
    $component.licenses = Get-License $package.License
    $cpe = $extra.packages[$package.Id].cpe
    if ($cpe) { $component.cpe = $cpe.Replace('{version}', $package.Version) }
    $component.purl = $refs[$package.Id]
    if ($package.Url) { $component.externalReferences = @([ordered]@{ type = 'website'; url = $package.Url }) }
    $components.Add($component)
    $dependencies.Add([ordered]@{ ref = $refs[$package.Id]; dependsOn = @($package.DependsOn | Where-Object { $refs[$_] } | ForEach-Object { $refs[$_] } | Sort-Object -Unique) })
}

$places = @('application') + @(if ($Installer) { 'installer' })
foreach ($entry in $extra.components | Where-Object { $_.in -in $places }) {
    $component = [ordered]@{ type = $entry.type ?? 'library'; 'bom-ref' = "component:$($entry.name)"; name = $entry.name }
    if ($entry.version) { $component.version = $entry.version }
    if ($entry.package) {
        # The SDK downloads this package itself, so it is not among the packages of the project.
        $assets = Get-Content (Join-Path $root 'HuherkoRemote\obj\project.assets.json') -Raw | ConvertFrom-Json -AsHashtable
        $download = @($assets.project.frameworks.Values | ForEach-Object { $_.downloadDependencies } | Where-Object { $_.name -eq $entry.package })
        if ($download.Count -ne 1) { $problems.Add("The build uses $($download.Count) versions of $($entry.package) instead of 1"); continue }
        $component.version = $download[0].version.Trim('[').Split(',')[0]
        $component.purl = "pkg:nuget/$($entry.package)@$($component.version)"
        Write-Host "TEMPORARY license of $($entry.package) $($component.version)"
        $folder = Join-Path @($assets.packageFolders.Keys)[0] "$($entry.package.ToLowerInvariant())\$($component.version)"
        Get-ChildItem $folder -File | ForEach-Object { Write-Host "TEMPORARY $($_.Name)" }
        Get-Content (Get-ChildItem $folder -Filter *.nuspec)[0].FullName | ForEach-Object { Write-Host "TEMPORARY $_" }
        Get-ChildItem $folder -Recurse -File | Where-Object Name -Match 'licen|notice' | ForEach-Object { Write-Host "TEMPORARY $($_.FullName)"; Get-Content $_.FullName -TotalCount 12 | ForEach-Object { Write-Host "TEMPORARY $_" } }
    }
    if ($entry.description) { $component.description = $entry.description }
    if ($entry.file) {
        $file = Join-Path $BuildDir $entry.file
        if (Test-Path $file) { $component.hashes = @([ordered]@{ alg = 'SHA-256'; content = (Get-FileHash $file).Hash.ToLowerInvariant() }) }
        else { $problems.Add("The build output does not contain $($entry.file)") }
    }
    $component.licenses = @([ordered]@{ license = $entry.license })
    if ($entry.cpe) { $component.cpe = $entry.cpe }
    if ($entry.source) { $component.externalReferences = @([ordered]@{ type = 'vcs'; url = $entry.source }) }
    $components.Add($component)
}

# Only a self-contained build includes the runtime. ASP.NET Core is resolved with it but not delivered.
$runtimeConfig = Get-Content (Join-Path $BuildDir 'HuherkoRemote.runtimeconfig.json') -Raw | ConvertFrom-Json
$frameworks = @($runtimeConfig.runtimeOptions.includedFrameworks | Where-Object { $_ })
foreach ($framework in $frameworks) {
    $purl = "pkg:nuget/$($framework.name).Runtime.win-x64@$($framework.version)"
    $components.Add([ordered]@{ type = 'framework'; 'bom-ref' = $purl; name = $framework.name; version = $framework.version; licenses = Get-License 'MIT'; purl = $purl })
}
if (($frameworks.Count -gt 0) -ne (Test-Path (Join-Path $BuildDir 'coreclr.dll'))) { $problems.Add('HuherkoRemote.runtimeconfig.json and the files of the .NET runtime do not fit together') }

# The runtime has hundreds of files, but the rest of the self-contained build is the same.
if ($frameworks.Count -eq 0) {
    $known = @($packages.FileNames) + @($extra.components.file | Where-Object { $_ }) + @($extra.components.files | Where-Object { $_ })
    $unknown = @(Get-ChildItem $BuildDir -File -Recurse -Include *.dll, *.exe |
        Where-Object { $_.Name -notin $known -and $_.Name -notmatch '^(HuherkoRemote(\..+)?|ExternalConnectors(\.resources)?|(Ax)?Interop\..+)\.(dll|exe)$' })
    foreach ($file in $unknown) { $problems.Add("The SBOM does not cover $([System.IO.Path]::GetRelativePath($BuildDir, $file.FullName))") }
}

$version = (Get-Item (Join-Path $BuildDir 'HuherkoRemote.dll')).VersionInfo.FileVersion
$repository = 'https://github.com/traczpol-ai/Mremote-Huherko'
$origin = $extra.components | Where-Object { $_.in -eq 'origin' } | Select-Object -First 1
$main = [ordered]@{
    type = 'application'; 'bom-ref' = "HuherkoRemote@$version"; name = 'Huherko Remote'; version = $version
    licenses = Get-License 'GPL-2.0-only'
    externalReferences = @([ordered]@{ type = 'vcs'; url = "$repository/tree/$commit" })
    pedigree = [ordered]@{ ancestors = @([ordered]@{ type = 'application'; name = $origin.name; licenses = @([ordered]@{ license = $origin.license }); externalReferences = @([ordered]@{ type = 'vcs'; url = $origin.source }) }) }
}
$dependencies.Insert(0, [ordered]@{ ref = $main.'bom-ref'; dependsOn = @($components | ForEach-Object { $_.'bom-ref' }) })

$sbom = [ordered]@{
    '$schema' = 'http://cyclonedx.org/schema/bom-1.6.schema.json'
    bomFormat = 'CycloneDX'; specVersion = '1.6'; serialNumber = "urn:uuid:$([guid]::NewGuid())"; version = 1
    metadata = [ordered]@{
        timestamp = [DateTime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ')
        tools = [ordered]@{ components = @([ordered]@{ type = 'application'; name = 'Tools/New-Sbom.ps1'; version = $commit }) }
        component = $main
    }
    components = @($components); dependencies = @($dependencies)
}
$text = ConvertTo-Json $sbom -Depth 20
$null = New-Item (Split-Path $OutputPath) -ItemType Directory -Force
Set-Content $OutputPath $text -Encoding utf8

# Read it again: PowerShell turns a list of one into a single value unless it is told otherwise.
$check = ConvertFrom-Json $text -AsHashtable
$names = @($check.components | ForEach-Object { $_.'bom-ref' })
if (@($names | Sort-Object -Unique).Count -ne $names.Count) { $problems.Add('Two components have the same bom-ref') }
foreach ($component in $check.components) { if ($component.licenses -isnot [array] -or !($component.licenses[0].expression ?? $component.licenses[0].license)) { $problems.Add("$($component.name) has no license") } }
foreach ($entry in $check.dependencies) {
    if ($entry.dependsOn -isnot [array]) { $problems.Add("The dependencies of $($entry.ref) are not a list") }
    foreach ($ref in $entry.dependsOn) { if ($ref -notin $names) { $problems.Add("$($entry.ref) depends on $ref, which is not a component") } }
}

if ($problems.Count -gt 0) {
    $problems | ForEach-Object { Write-Host "::error title=SBOM::$_" }
    exit 1
}
Write-Host "$OutputPath`: $($names.Count) components, $($packages.Count) of them NuGet packages, $($frameworks.Count) of the .NET runtime"
