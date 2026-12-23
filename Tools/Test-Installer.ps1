<#
.SYNOPSIS
Installs, upgrades, starts and uninstalls the MSI on this computer.

.DESCRIPTION
For a disposable test machine only, such as a CI runner: it changes the installed programs.
OldMsi and NewMsi are two builds of the same version. In OldMsi, ChangedFile has other content
under the same file version, and ObsoleteFile is a file that NewMsi does not have.
#>
param(
    [Parameter(Mandatory)] [string] $OldMsi,
    [Parameter(Mandatory)] [string] $NewMsi,
    [Parameter(Mandatory)] [string] $BuildDir,
    [Parameter(Mandatory)] [string] $ChangedFile,
    [Parameter(Mandatory)] [string] $ObsoleteFile
)

$ErrorActionPreference = 'Stop'
$installDir = Join-Path $env:ProgramFiles 'mRemoteNG'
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

Write-Host '1. Install the older build'
Invoke-Msi '/i' $OldMsi
if (!(Test-Path (Join-Path $installDir $ObsoleteFile))) { throw "The older build did not install $ObsoleteFile" }
$pluginDir = Join-Path $installDir 'Plugins'
New-Item $pluginDir -ItemType Directory -Force | Out-Null
$userFile = Join-Path $pluginDir 'installed-by-the-user.txt'
Set-Content $userFile 'keep'

Write-Host '2. Install the newer build over it'
Invoke-Msi '/i' $NewMsi
$products = @(Get-InstalledProduct)
if ($products.Count -ne 1) { $problems.Add("$($products.Count) products are registered after the upgrade instead of 1") }
if (Test-Path (Join-Path $installDir $ObsoleteFile)) { $problems.Add("$ObsoleteFile of the older build is still installed") }
if (!(Test-Path $userFile)) { $problems.Add('The upgrade deleted a file from the Plugins folder of the user') }
$changed = Join-Path $installDir $ChangedFile
if ((Test-Path $changed) -and (Get-Hash $changed) -ne (Get-Hash (Join-Path $BuildDir $ChangedFile))) {
    $problems.Add("$ChangedFile is still the one of the older build")
}

$compared = 0
foreach ($file in Get-ChildItem $installDir -File -Recurse) {
    $relative = [System.IO.Path]::GetRelativePath($installDir, $file.FullName)
    $built = Join-Path $BuildDir $relative
    if ($relative -eq $ChangedFile -or !(Test-Path $built)) { continue }
    $compared++
    if ((Get-Hash $file.FullName) -ne (Get-Hash $built)) { $problems.Add("$relative differs from the build") }
}
Write-Host "Compared $compared installed files with the build"
foreach ($required in 'mRemoteNG.exe', 'mRemoteNG.dll', $ChangedFile, 'PuTTYNG.exe') {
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
