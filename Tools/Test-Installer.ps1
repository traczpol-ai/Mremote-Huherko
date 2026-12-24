<#
.SYNOPSIS
Installs, upgrades, starts and uninstalls the MSI on this computer.

.DESCRIPTION
For a disposable test machine only, such as a CI runner: it changes the installed programs.
OldMsi and NewMsi are builds of two versions. In OldMsi, the ChangedFiles have other content
under the same or a higher file version, and ObsoleteFile is a file that NewMsi does not have.
#>
param(
    [Parameter(Mandatory)] [string] $OldMsi,
    [Parameter(Mandatory)] [string] $NewMsi,
    [Parameter(Mandatory)] [string] $BuildDir,
    [Parameter(Mandatory)] [string[]] $ChangedFiles,
    [Parameter(Mandatory)] [string] $ObsoleteFile
)

$ErrorActionPreference = 'Stop'
$installDir = Join-Path $env:ProgramFiles 'mRemoteNG'
$plugins = 'mRp.ARD', 'mRp.AWS', 'mRp.MultiAddress', 'mRp.PortScan', 'mRp.SshTransfer'
$problems = [System.Collections.Generic.List[string]]::new()

function Invoke-Msi([string] $Action, [string] $Target) {
    $log = Join-Path ([System.IO.Path]::GetTempPath()) "msi-$([guid]::NewGuid()).log"
    $process = Start-Process msiexec.exe -ArgumentList "$Action `"$Target`" /qn /norestart /l*v `"$log`"" -Wait -PassThru
    if ($process.ExitCode -notin 0, 3010) {
        # What a failed action logs stands right above its 'Return value 3'.
        Get-Content $log | Select-String -Pattern 'Return value 3' -Context 40, 0 | Select-Object -First 1 | Out-String -Width 400 | Write-Host
        throw "msiexec $Action failed with exit code $($process.ExitCode)"
    }
}

function Get-InstalledProduct {
    Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*' |
        Where-Object { $_.PSObject.Properties['DisplayName'] -and $_.DisplayName -like 'mRemoteNG*' }
}

function Get-Hash([string] $Path) { (Get-FileHash $Path -Algorithm SHA256).Hash }

if (Get-InstalledProduct) { throw 'mRemoteNG is already installed on this computer' }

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

Write-Host '1. Install the older build'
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

Write-Host '2. Install the newer build over it'
Invoke-Msi '/i' $NewMsi
if (Test-Path $legacyCall) { $problems.Add('The uninstaller of a legacy version was run without one being installed') }
$products = @(Get-InstalledProduct)
if ($products.Count -ne 1) { $problems.Add("$($products.Count) products are registered after the upgrade instead of 1") }
if (Test-Path (Join-Path $installDir $ObsoleteFile)) { $problems.Add("$ObsoleteFile of the older build is still installed") }
if (!(Test-Path $userFile)) { $problems.Add('The upgrade deleted a file from the Plugins folder of the user') }
$compared = 0
foreach ($file in Get-ChildItem $installDir -File -Recurse) {
    $relative = [System.IO.Path]::GetRelativePath($installDir, $file.FullName)
    $built = Join-Path $BuildDir $relative
    if (!(Test-Path $built)) { continue }
    $compared++
    if ((Get-Hash $file.FullName) -ne (Get-Hash $built)) { $problems.Add("$relative differs from the build") }
}
Write-Host "Compared $compared installed files with the build"
foreach ($required in @('mRemoteNG.exe', 'mRemoteNG.dll', 'PuTTYNG.exe') + $ChangedFiles + $plugins.ForEach({ "Plugins\$_.dll" })) {
    if (!(Test-Path (Join-Path $installDir $required))) { $problems.Add("$required is missing after the upgrade") }
}

Write-Host '3. Start the installed application'
$started = Get-Date
$app = Start-Process (Join-Path $installDir 'mRemoteNG.exe') -PassThru
Start-Sleep -Seconds 25
$app.Refresh()
if ($app.HasExited) { $problems.Add("The application ended by itself with exit code $($app.ExitCode)") }
else { Write-Host "Running, window title: '$($app.MainWindowTitle)'"; $app.Kill($true); $app.WaitForExit() }
$crashes = @(Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = '.NET Runtime', 'Application Error'; StartTime = $started } -ErrorAction Ignore |
    Where-Object { $_.Message -like '*mRemoteNG*' })
if ($crashes.Count -gt 0) { $problems.Add("The application crashed: $($crashes[0].Message)") }

$log = Get-ChildItem $env:LOCALAPPDATA, $env:APPDATA, $installDir -Filter 'mRemoteNG*.log' -File -Recurse -ErrorAction Ignore |
    Where-Object LastWriteTime -ge $started | Select-Object -First 1
$logLines = if ($log) { @(Get-Content $log.FullName) } else { @() }
foreach ($plugin in $plugins) {
    if (!($logLines -match "Loaded plugin '$([regex]::Escape($plugin))'")) { $problems.Add("The application did not load the plugin $plugin") }
}
$logLines | Where-Object { $_ -match 'plugin' -or $_ -match 'ERROR' } | Write-Host

Write-Host '4. Uninstall'
foreach ($product in $products) { Invoke-Msi '/x' $product.PSChildName }
if (@(Get-InstalledProduct).Count -ne 0) { $problems.Add('A product is still registered after the uninstallation') }
$left = @(Get-ChildItem $installDir -File -Recurse -ErrorAction Ignore | Where-Object { $_.FullName -ne $userFile })
Write-Host "Files left in the installation folder: $($left.Count)"
$left | ForEach-Object { Write-Host "  $($_.FullName)" }
$leftFromBuild = @($left | Where-Object { Test-Path (Join-Path $BuildDir ([System.IO.Path]::GetRelativePath($installDir, $_.FullName))) })
if ($leftFromBuild.Count -gt 0) { $problems.Add("$($leftFromBuild.Count) application files are left after the uninstallation") }

if ($problems.Count -gt 0) {
    Write-Host "Installer problems: $($problems.Count)"
    $problems | ForEach-Object { Write-Host "::error title=Installer test::$_" }
    exit 1
}
Write-Host 'Installer test passed'
