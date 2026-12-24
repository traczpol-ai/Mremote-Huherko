<#
.SYNOPSIS
Upgrades mRemoteNG to Huherko Remote on this computer, starts both and uninstalls.

.DESCRIPTION
For a disposable test machine only, such as a CI runner: it changes the installed programs.
OldMsi is the last build under the name mRemoteNG, NewMsi the build to test. In OldMsi, the
ChangedFiles have other content under the same or a higher file version, and ObsoleteFile is a file
that NewMsi does not have. ConnectionsFile is a connections file without a password.
#>
param(
    [Parameter(Mandatory)] [string] $OldMsi,
    [Parameter(Mandatory)] [string] $NewMsi,
    [Parameter(Mandatory)] [string] $BuildDir,
    [Parameter(Mandatory)] [string[]] $ChangedFiles,
    [Parameter(Mandatory)] [string] $ObsoleteFile,
    [Parameter(Mandatory)] [string] $ConnectionsFile
)

$ErrorActionPreference = 'Stop'
$installDir = Join-Path $env:ProgramFiles 'mRemoteNG'
$newInstallDir = Join-Path $env:ProgramFiles 'Huherko Remote'
$plugins = 'mRp.ARD', 'mRp.AWS', 'mRp.MultiAddress', 'mRp.PortScan', 'mRp.SshTransfer'
$problems = [System.Collections.Generic.List[string]]::new()

function Invoke-Msi([string] $Action, [string] $Target) {
    $log = Join-Path ([System.IO.Path]::GetTempPath()) "msi-$([guid]::NewGuid()).log"
    Write-Host "msiexec $Action $Target"
    $process = Start-Process msiexec.exe -ArgumentList "$Action `"$Target`" /qn /norestart /l*v `"$log`"" -PassThru
    $process.Handle | Out-Null # Without it the exit code gets lost.
    if (!$process.WaitForExit(300000)) {
        Get-Content $log -Tail 60 | Write-Host
        Get-Process | Where-Object { $_.Path -like '*mRemoteNG*' -or $_.Name -eq 'msiexec' } | Out-String | Write-Host
        throw "msiexec $Action has not finished after 5 minutes"
    }
    if ($process.ExitCode -notin 0, 3010) {
        # What a failed action logs stands right above its 'Return value 3'.
        Get-Content $log | Select-String -Pattern 'Return value 3' -Context 40, 0 | Select-Object -First 1 | Out-String -Width 400 | Write-Host
        throw "msiexec $Action failed with exit code $($process.ExitCode)"
    }
}

function Get-InstalledProduct {
    Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*' |
        Where-Object { $_.PSObject.Properties['DisplayName'] -and ($_.DisplayName -like 'mRemoteNG*' -or $_.DisplayName -like 'Huherko Remote*') }
}

function Get-Hash([string] $Path) { (Get-FileHash $Path -Algorithm SHA256).Hash }

# Starts the application, stops it after a while and returns the lines it logged.
function Test-Start([string] $Folder, [string] $Name) {
    $started = Get-Date
    $app = Start-Process (Join-Path $Folder 'mRemoteNG.exe') -PassThru
    Start-Sleep -Seconds 25
    $app.Refresh()
    if ($app.HasExited) { $problems.Add("$Name ended by itself with exit code $($app.ExitCode)") }
    else {
        $title = $app.MainWindowTitle
        Write-Host "Running, window title: '$title'"
        if ($title -notlike "$Name - confCons.xml*") { $problems.Add("The window of $Name has the title '$title'") }
        $app.Kill($true)
        if (!$app.WaitForExit(60000)) { throw "$Name could not be stopped" }
    }
    $crashes = @(Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = '.NET Runtime', 'Application Error'; StartTime = $started } -ErrorAction Ignore |
        Where-Object { $_.Message -like '*mRemoteNG*' })
    Write-Host "Crashes: $($crashes.Count)"
    if ($crashes.Count -gt 0) { $problems.Add("$Name crashed: $($crashes[0].Message)") }

    $log = Join-Path $env:LOCALAPPDATA 'mRemoteNG Connection Manager\mRemoteNG Connection Manager.log'
    if (!(Test-Path $log)) { $problems.Add("$Name did not write $log"); return @() }
    Get-Content $log | Where-Object { $_ -match '^(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d),' -and [datetime] $Matches[1] -ge $started.AddSeconds(-1) }
}

function Get-Shortcut([string] $Name) {
    foreach ($folder in 'CommonDesktopDirectory', 'CommonPrograms', 'DesktopDirectory', 'Programs') {
        Get-ChildItem ([Environment]::GetFolderPath($folder)) -Filter "$Name.lnk" -File -Recurse -ErrorAction Ignore
    }
}

if (Get-InstalledProduct) { throw 'mRemoteNG or Huherko Remote is already installed on this computer' }

# Stands for a version that came with the NSIS installer: it only records how it was called.
$legacyDir = Join-Path ${env:ProgramFiles(x86)} 'mRemoteNG'
$legacyKey = 'HKLM:\SOFTWARE\WOW6432Node\mRemoteNG'
$legacyCall = Join-Path $env:windir 'Temp\mRemoteNG-legacy-uninstall.txt'
New-Item $legacyDir -ItemType Directory -Force | Out-Null
$source = "class P { static void Main() { System.IO.File.WriteAllText(@`"$legacyCall`", System.Environment.UserName + `"|`" + System.Environment.CommandLine); } }"
powershell.exe -NoProfile -Command "Add-Type -TypeDefinition '$source' -OutputAssembly '$legacyDir\Uninstall.exe' -OutputType ConsoleApplication"
if (!(Test-Path "$legacyDir\Uninstall.exe")) { throw 'The stand-in for the legacy uninstaller was not built' }
New-Item $legacyKey -Force | Out-Null
Set-ItemProperty $legacyKey -Name InstallPath -Value $legacyDir

Write-Host '1. Install and start mRemoteNG'
Invoke-Msi '/i' $OldMsi
$call = if (Test-Path $legacyCall) { (Get-Content $legacyCall -Raw).Trim() } else { '' }
Write-Host "Legacy uninstaller: $call"
if (!$call.EndsWith("/S _?=$legacyDir")) { $problems.Add("The uninstaller of a legacy version was not run as expected: '$call'") }
Remove-Item $legacyDir -Recurse -Force
Remove-Item $legacyKey -Recurse -Force
Remove-Item $legacyCall -ErrorAction Ignore
if (!(Test-Path (Join-Path $installDir $ObsoleteFile))) { throw "The older build did not install $ObsoleteFile" }
$pluginDir = Join-Path $installDir 'Plugins'
New-Item $pluginDir -ItemType Directory -Force | Out-Null
$userFile = Join-Path $pluginDir 'installed-by-the-user.txt'
Set-Content $userFile 'keep'

$connections = Join-Path $env:APPDATA 'mRemoteNG Connection Manager\confCons.xml'
New-Item (Split-Path $connections) -ItemType Directory -Force | Out-Null
Copy-Item $ConnectionsFile $connections
$connectionsHash = Get-Hash $connections
Test-Start $installDir 'mRemoteNG Connection Manager' | Out-Null
$oldConfig = @(Get-ChildItem (Join-Path $env:LOCALAPPDATA 'Profi-KOM_Ltd\mRemoteNG_*\*\user.config') -ErrorAction Ignore)
if ($oldConfig.Count -ne 1) { throw "mRemoteNG left $($oldConfig.Count) user.config files instead of 1" }
Write-Host "Options of mRemoteNG: $($oldConfig[0].FullName)"
# An option with another value than the default, which the new version has to take over.
$xml = [xml](Get-Content $oldConfig[0].FullName -Raw)
$options = $xml.configuration.userSettings.'mRemoteNG.Properties.App'
$option = $options.SelectSingleNode("setting[@name='DoUpgrade']").CloneNode($true)
$option.SetAttribute('name', 'StartOnScreen')
$option.SelectSingleNode('value').InnerText = '3'
$options.AppendChild($option) | Out-Null
$xml.Save($oldConfig[0].FullName)
$oldConfigHash = Get-Hash $oldConfig[0].FullName

Write-Host '2. Install Huherko Remote over it'
Invoke-Msi '/i' $NewMsi
if (Test-Path $legacyCall) { $problems.Add('The uninstaller of a legacy version was run without one being installed') }
$products = @(Get-InstalledProduct)
if ($products.Count -ne 1) { $problems.Add("$($products.Count) products are registered after the upgrade instead of 1") }
$products | ForEach-Object { Write-Host "Registered: $($_.DisplayName) $($_.DisplayVersion), $($_.Publisher)" }
if ($products.DisplayName -notlike 'Huherko Remote*') { $problems.Add('Huherko Remote is not registered after the upgrade') }
foreach ($file in $ObsoleteFile, 'License', 'Readme', 'Changelog') {
    if (Test-Path (Join-Path $installDir $file)) { $problems.Add("$file of the older build is still installed") }
}
if (!(Test-Path $userFile)) { $problems.Add('The upgrade deleted a file from the Plugins folder of the user') }
if (Get-Shortcut 'mRemoteNG') { $problems.Add('A shortcut with the name mRemoteNG is left after the upgrade') }
foreach ($shortcut in 'Huherko Remote', 'License', 'Credits', 'Readme') {
    $links = @(Get-Shortcut $shortcut)
    if ($links.Count -eq 0) { $problems.Add("The shortcut $shortcut is missing") }
    foreach ($link in $links) {
        $target = (New-Object -ComObject WScript.Shell).CreateShortcut($link.FullName).TargetPath
        if (!(Test-Path $target)) { $problems.Add("The shortcut $shortcut leads to '$target', which does not exist") }
    }
}
$compared = 0
foreach ($file in Get-ChildItem $installDir -File -Recurse) {
    $relative = [System.IO.Path]::GetRelativePath($installDir, $file.FullName)
    $built = Join-Path $BuildDir $relative
    if (!(Test-Path $built)) { continue }
    $compared++
    if ((Get-Hash $file.FullName) -ne (Get-Hash $built)) { $problems.Add("$relative differs from the build") }
}
Write-Host "Compared $compared installed files with the build"
# The build output has native files of other platforms and symbols, which are not installed.
if ($compared -lt 100) { throw "Only $compared files are left of the application after the upgrade" }
$notices = 'License.txt', 'Credits.txt', 'Licenses\COPYING.txt', 'Licenses\CREDITS.md', 'Licenses\THIRD_PARTY_NOTICES.md'
foreach ($required in @('mRemoteNG.exe', 'mRemoteNG.dll', 'PuTTYNG.exe') + $notices + $ChangedFiles + $plugins.ForEach({ "Plugins\$_.dll" })) {
    if (!(Test-Path (Join-Path $installDir $required))) { $problems.Add("$required is missing after the upgrade") }
}
$version = (Get-Item (Join-Path $installDir 'mRemoteNG.exe')).VersionInfo
Write-Host "mRemoteNG.exe: $($version.FileDescription), $($version.ProductName), $($version.CompanyName), $($version.LegalCopyright), $($version.FileVersion)"
if ($version.FileDescription -ne 'Huherko Remote' -or $version.ProductName -ne 'Huherko Remote') { $problems.Add('The executable does not name Huherko Remote') }
if ($version.LegalCopyright -notlike '*Riley McArdle*Felix Deimel*') { $problems.Add('The executable does not name the original authors') }

Write-Host '3. Start Huherko Remote with the data of mRemoteNG'
$logLines = @(Test-Start $installDir 'Huherko Remote')
foreach ($plugin in $plugins) {
    if (!($logLines -match "Loaded plugin '$([regex]::Escape($plugin))'")) { $problems.Add("The application did not load the plugin $plugin") }
}
if (!($logLines -match 'Copied the options of mRemoteNG')) { $problems.Add('The options of mRemoteNG were not copied') }
$logLines | Where-Object { $_ -match "Loaded plugin '|Copied|Connections loaded| ERROR " } | Write-Host
$newConfig = @(Get-ChildItem (Join-Path $env:LOCALAPPDATA 'Huherko\mRemoteNG_*\*\user.config') -ErrorAction Ignore | Sort-Object { [version] $_.Directory.Name })
$newConfig | ForEach-Object { Write-Host "Options of Huherko Remote: $($_.FullName)" }
$current = $newConfig | Where-Object { $_.Directory.Name -eq $version.FileVersion }
if (!$current) { $problems.Add("There are no saved options of version $($version.FileVersion)") }
else {
    $xml = [xml](Get-Content $current.FullName -Raw)
    if ($xml.SelectSingleNode("//setting[@name='StartOnScreen']/value").InnerText -ne '3') { $problems.Add('An option changed in mRemoteNG has another value') }
}
if ((Get-Hash $oldConfig[0].FullName) -ne $oldConfigHash) { $problems.Add('The options of mRemoteNG were changed, so going back would not find them') }
if ((Get-Hash $connections) -ne $connectionsHash) { $problems.Add('The connections file was changed by starting the application') }

function Test-Uninstall([string] $Folder) {
    foreach ($product in Get-InstalledProduct) { Invoke-Msi '/x' $product.PSChildName }
    if (@(Get-InstalledProduct).Count -ne 0) { $problems.Add('A product is still registered after the uninstallation') }
    $left = @(Get-ChildItem $Folder -File -Recurse -ErrorAction Ignore | Where-Object { $_.FullName -ne $userFile })
    Write-Host "Files left in the installation folder: $($left.Count)"
    $left | ForEach-Object { Write-Host "  $($_.FullName)" }
    $leftFromBuild = @($left | Where-Object { Test-Path (Join-Path $BuildDir ([System.IO.Path]::GetRelativePath($Folder, $_.FullName))) })
    if ($leftFromBuild.Count -gt 0) { $problems.Add("$($leftFromBuild.Count) application files are left after the uninstallation") }
    if (Get-Shortcut 'Huherko Remote') { $problems.Add('A shortcut is left after the uninstallation') }
    if ((Get-Hash $connections) -ne $connectionsHash) { $problems.Add('The connections file was changed or deleted by the uninstallation') }
}

Write-Host '4. Uninstall'
Test-Uninstall $installDir

Write-Host '5. Install Huherko Remote on its own'
Invoke-Msi '/i' $NewMsi
if (Test-Path (Join-Path $newInstallDir 'mRemoteNG.exe')) {
    Test-Start $newInstallDir 'Huherko Remote' | Out-Null
}
else { $problems.Add("The application was not installed in $newInstallDir") }
Test-Uninstall $newInstallDir

if ($problems.Count -gt 0) {
    Write-Host "Installer problems: $($problems.Count)"
    $problems | ForEach-Object { Write-Host "::error title=Installer test::$_" }
    exit 1
}
Write-Host 'Installer test passed'
