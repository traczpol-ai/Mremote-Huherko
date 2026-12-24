<#
.SYNOPSIS
Builds the WiX Toolset packages that the installer needs from the source code of WiX.

.DESCRIPTION
Fetches the commit in source.json, builds the WiX SDK and the extensions UI and Util without changing the source,
and puts the packages into the folder packages, which NuGet.Config names as the only source of WixToolset.*.

Needs Visual Studio 2022 or 2026 with the C++ tools v143 for x86, x64 and ARM64 including ATL, the .NET Framework 4.7.2
targeting pack, the .NET SDK 9.0.3xx or a later 9.0 one, the .NET SDK 10 or later, Git, and nuget.exe in the path.
#>
param(
    # Replaced on every run. The build makes long paths, so keep it short.
    [string] $WorkDir = (Join-Path ([System.IO.Path]::GetTempPath()) 'wix-src'),
    [string] $OutputDir = (Join-Path $PSScriptRoot 'packages')
)

$ErrorActionPreference = 'Stop'
$source = Get-Content (Join-Path $PSScriptRoot 'source.json') -Raw | ConvertFrom-Json
$started = Get-Date

function Invoke-Tool([string] $Tool, [string[]] $Arguments) {
    Write-Host "> $Tool $Arguments"
    & $Tool @Arguments | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "$Tool failed with exit code $LASTEXITCODE" }
}

# The source, exactly the commit that source.json names
$marker = Join-Path $WorkDir '.wix-build'
if (Test-Path $WorkDir) {
    if (!(Test-Path $marker)) { throw "$WorkDir was not made by this script. Delete it or choose another folder." }
    Remove-Item $WorkDir -Recurse -Force
}
New-Item $WorkDir -ItemType Directory | Out-Null
$WorkDir = (Resolve-Path $WorkDir).Path
New-Item (Join-Path $WorkDir '.wix-build') -ItemType File | Out-Null
$root = Join-Path $WorkDir 'wix'
Invoke-Tool git @('init', '--quiet', $root)
Invoke-Tool git @('-C', $root, 'remote', 'add', 'origin', $source.repository)
Invoke-Tool git @('-C', $root, 'fetch', '--quiet', '--no-tags', '--depth=1', 'origin', $source.commit)
Invoke-Tool git @('-C', $root, '-c', 'advice.detachedHead=false', 'checkout', '--quiet', $source.commit)
$head = git -C $root rev-parse HEAD
if ($head -ne $source.commit) { throw "Got commit $head instead of $($source.commit)" }
# WiX takes its version from the Git tag. This one exists in the local copy only and tells these packages from the released ones.
Invoke-Tool git @('-C', $root, 'tag', "v$($source.version)")

# The global.json of WiX selects the .NET SDK.
Set-Location $root

# The environment of the Visual Studio developer prompt, as in src\build_all.cmd of WiX
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$vsPath = & $vswhere -version '[17,19)' -property installationPath -latest
if (!$vsPath) { throw 'Visual Studio 2022 or 2026 was not found' }
cmd.exe /d /c "`"$vsPath\Common7\Tools\VsDevCmd.bat`" -no_logo && set" | ForEach-Object {
    if ($_ -match '^([^=]+)=(.*)$') { Set-Item "env:$($Matches[1])" $Matches[2] }
}
if (!$env:VCToolsVersion) { throw "$vsPath has no C++ tools" }
Remove-Item env:Platform, env:MSBuildSDKsPath, env:DOTNET_MSBUILD_SDK_RESOLVER_CLI_DIR -ErrorAction Ignore

# Empty package folders of its own: whatever is in them afterwards was used by this build.
$env:NUGET_PACKAGES = Join-Path $WorkDir 'nuget'
$env:NUGET_HTTP_CACHE_PATH = Join-Path $WorkDir 'http'

# Warnings are errors, as in the build of WiX. Only a vulnerability that becomes known later in a library of WiX stays a warning.
function Invoke-Build([string] $Project, [string[]] $Options) {
    Invoke-Tool msbuild (@((Join-Path $root "src\$Project"), '-p:Configuration=Release', '-nologo', '-m', '-warnaserror',
        '-warnnotaserror:NU1901;NU1902;NU1903;NU1904', '-verbosity:minimal') + $Options)
}
function Invoke-Pack([string] $Project) { Invoke-Build $Project '-restore', '-t:Pack' }
function Invoke-NativeBuild([string] $Project, [string] $PackageTarget) {
    Invoke-Build $Project '-t:Restore'
    foreach ($platform in 'x86', 'x64', 'ARM64') { Invoke-Build $Project "-p:Platform=$platform" }
    if ($PackageTarget) { Invoke-Build $Project "-t:$PackageTarget" }
}

# The order of src\build_all.cmd, with only the projects that the three packages depend on. Left out are the tests, the
# other extensions, the setup of WiX and WixToolset.Converters.Symbolizer, which contains a ready-made wix.dll of WiX 3.
$artifacts = Join-Path $root 'build\artifacts'
New-Item $artifacts -ItemType Directory -Force | Out-Null
Invoke-Build 'internal\SetBuildNumber\SomeVerInit.verproj' '-restore'

foreach ($name in 'Compression', 'Compression.Cab', 'Resources', 'WindowsInstaller') {
    Invoke-Pack "dtf\WixToolset.Dtf.$name\WixToolset.Dtf.$name.csproj"
}
Invoke-Pack 'internal\WixInternal.BaseBuildTasks.Sources\WixInternal.BaseBuildTasks.Sources.csproj'
Invoke-NativeBuild 'libs\dutil\WixToolset.DUtil\dutil.vcxproj' 'PackNative'
Invoke-NativeBuild 'libs\wcautil\WixToolset.WcaUtil\wcautil.vcxproj' 'PackNative'
Invoke-Pack 'libs\WixToolset.Versioning\WixToolset.Versioning.csproj'
Invoke-Pack 'api\wix\WixToolset.Data\WixToolset.Data.csproj'
Invoke-Pack 'api\wix\WixToolset.Extensibility\WixToolset.Extensibility.csproj'
Invoke-NativeBuild 'api\burn\bextutil\bextutil.vcxproj' 'PackNative'
Invoke-Build 'burn\engine\engine.vcxproj' '-t:Restore'
Invoke-NativeBuild 'burn\stub\stub.vcxproj' 'PackNative'

Invoke-NativeBuild 'wix\wixnative\wixnative.vcxproj'
foreach ($project in 'WixToolset.BuildTasks', 'wix', 'WixToolset.Sdk') { Invoke-Build "wix\$project\$project.csproj" '-t:Restore' }
Invoke-Build 'wix\publish_t.proj' '-m:1'
Invoke-Build 'wix\WixToolset.Sdk\WixToolset.Sdk.csproj' '-t:Publish'
Invoke-Build 'wix\WixToolset.Sdk\WixToolset.Sdk.csproj' '-t:Pack', '-p:NoBuild=true'

# From here on WiX builds itself: the extensions use the SDK that was just packed.
foreach ($project in 'Util\ca\utilca.vcxproj', 'Util\be\utilbe.vcxproj', 'Util\wixlib\util.wixproj', 'UI\ca\uica.vcxproj', 'UI\wixlib\ui.wixproj') {
    Invoke-Build "ext\$project" '-t:Restore'
}
foreach ($name in 'Util', 'UI') { Invoke-Pack "ext\$name\wixext\WixToolset.$name.wixext.csproj" }

# No released package of WiX may have been used, directly or by the build of WiX itself.
$used = foreach ($file in Get-ChildItem $env:NUGET_PACKAGES -Filter '.nupkg.metadata' -Recurse -Force -File) {
    [pscustomobject]@{
        id      = $file.Directory.Parent.Name
        version = $file.Directory.Name
        source  = (Get-Content $file.FullName -Raw | ConvertFrom-Json).source
    }
}
$wix = @($used | Where-Object id -Like 'wix*')
$foreign = @($wix | Where-Object { $_.source -ne $artifacts -or $_.version -ne $source.version })
if ($wix.Count -eq 0 -or $foreign.Count -gt 0) { throw "WiX packages from elsewhere were used: $($foreign | Out-String)" }
$changes = git -C $root status --porcelain --untracked-files=no
if ($changes) { throw "The build changed the source: $changes" }

# The result
New-Item $OutputDir -ItemType Directory -Force | Out-Null
Get-ChildItem $OutputDir -Filter 'WixToolset.*.nupkg' | Remove-Item
$packages = [ordered]@{}
foreach ($id in $source.packages) {
    $file = "$id.$($source.version).nupkg"
    Copy-Item (Join-Path $artifacts $file) $OutputDir
    $packages[$file] = (Get-FileHash (Join-Path $OutputDir $file) -Algorithm SHA256).Hash
}
Copy-Item (Join-Path $root 'LICENSE.TXT') (Join-Path $OutputDir 'LICENSE.TXT')
[ordered]@{
    repository        = $source.repository
    commit            = $head
    version           = $source.version
    msbuild           = (msbuild -version -nologo | Select-Object -Last 1)
    cppTools          = $env:VCToolsVersion
    windowsSdk        = $env:WindowsSDKVersion.TrimEnd('\')
    dotnetSdk         = (dotnet --version)
    minutes           = [math]::Round(((Get-Date) - $started).TotalMinutes, 1)
    packages          = $packages
    builtHere         = @($wix | ForEach-Object { "$($_.id) $($_.version)" })
    usedFromNuGetOrg  = @($used | Where-Object id -NotLike 'wix*' | ForEach-Object { "$($_.id) $($_.version)" })
} | ConvertTo-Json | Set-Content (Join-Path $OutputDir 'build.json')
Get-Content (Join-Path $OutputDir 'build.json') | Out-Host
