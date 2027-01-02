<#
.SYNOPSIS
Installs Huherko Remote beside mRemoteNG on this computer, upgrades it, starts both programs and uninstalls them.

.DESCRIPTION
For a disposable test machine only, such as a CI runner: it changes the installed programs and the data of the user.
OriginalMsi is a build of mRemoteNG. NewMsi is the build to test, EarlierMsi an earlier one of the same version, in which the
ChangedFiles have other content and ObsoleteFile is a file that NewMsi does not have. ConnectionsFile is a connections
file with encrypted passwords and without a master password. The windows of the program are answered through UI Automation, as a screen reader would. LaterMsi is NewMsi with the version 1.0.1. DevelopmentMsi
is a build with the version 1.78.3, from before the versions started again at 1.0.0. TestProject has the test that decrypts the copy.
#>
param(
    [Parameter(Mandatory)] [string] $OriginalMsi,
    [Parameter(Mandatory)] [string] $EarlierMsi,
    [Parameter(Mandatory)] [string] $NewMsi,
    [Parameter(Mandatory)] [string] $LaterMsi,
    [Parameter(Mandatory)] [string] $DevelopmentMsi,
    [Parameter(Mandatory)] [string] $BuildDir,
    [Parameter(Mandatory)] [string[]] $ChangedFiles,
    [Parameter(Mandatory)] [string] $ObsoleteFile,
    [Parameter(Mandatory)] [string] $ConnectionsFile,
    [Parameter(Mandatory)] [string] $TestProject
)

$ErrorActionPreference = 'Stop'
$plugins = 'ARD', 'AWS', 'MultiAddress', 'PortScan', 'SshTransfer'
$problems = [System.Collections.Generic.List[string]]::new()
$newVersion = (Get-Item (Join-Path $BuildDir 'HuherkoRemote.exe')).VersionInfo.FileVersion
if ($newVersion -notmatch '^1\.0\.0\.[1-9]\d*$') { throw "The build has the version '$newVersion'" }
$laterVersion = $newVersion -replace '^1\.0\.0', '1.0.1'
$masterPassword = "made-up $([guid]::NewGuid())"
. (Join-Path $PSScriptRoot 'MasterPasswordDialog.ps1')

# What each program has on this computer. Neither may touch anything of the other one.
$original = @{
    Name = 'mRemoteNG'; Title = 'mRemoteNG Connection Manager'; Exe = 'mRemoteNG.exe'
    Dir  = Join-Path $env:ProgramFiles 'mRemoteNG'
    Data = Join-Path $env:APPDATA 'mRemoteNG Connection Manager'
    Log  = Join-Path $env:LOCALAPPDATA 'mRemoteNG Connection Manager\mRemoteNG Connection Manager.log'
    Key  = 'HKLM:\SOFTWARE\mRemoteNG'
}
$huherko = @{
    Name = 'Huherko Remote'; Title = 'Huherko Remote'; Exe = 'HuherkoRemote.exe'
    Dir  = Join-Path $env:ProgramFiles 'Huherko Remote'
    Data = Join-Path $env:APPDATA 'Huherko Remote'
    Log  = Join-Path $env:LOCALAPPDATA 'Huherko Remote\Huherko Remote.log'
    Key  = 'HKLM:\SOFTWARE\HuherkoRemote'
}

function Invoke-Msi([string] $Action, [string] $Target) {
    $log = Join-Path ([System.IO.Path]::GetTempPath()) "msi-$([guid]::NewGuid()).log"
    Write-Host "msiexec $Action $Target"
    $process = Start-Process msiexec.exe -ArgumentList "$Action `"$Target`" /qn /norestart /l*v `"$log`"" -PassThru
    $process.Handle | Out-Null # Without it the exit code gets lost.
    if (!$process.WaitForExit(300000)) {
        Get-Content $log -Tail 60 | Write-Host
        throw "msiexec $Action has not finished after 5 minutes"
    }
    if ($process.ExitCode -notin 0, 3010) {
        # What a failed action logs stands right above its 'Return value 3'.
        Get-Content $log | Select-String -Pattern 'Return value 3' -Context 40, 0 | Select-Object -First 1 | Out-String -Width 400 | Write-Host
        throw "msiexec $Action failed with exit code $($process.ExitCode)"
    }
}

function Get-InstalledProduct([hashtable] $Program) {
    Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*' |
        Where-Object { $_.PSObject.Properties['DisplayName'] -and $_.DisplayName -like "$($Program.Name)*" }
}

# Compares the registered products with the expected ones: a version, or $null for a program that is not installed.
function Test-Registered([string] $Step, [bool] $OriginalInstalled, [string] $HuherkoVersion) {
    $found = @(Get-InstalledProduct $original) + @(Get-InstalledProduct $huherko)
    $found | ForEach-Object { Write-Host "Registered: $($_.DisplayName) $($_.DisplayVersion), $($_.Publisher)" }
    if (@(Get-InstalledProduct $original).Count -ne [int] $OriginalInstalled) { $problems.Add("$($Step): mRemoteNG is registered $(@(Get-InstalledProduct $original).Count) times") }
    $versions = @(Get-InstalledProduct $huherko | ForEach-Object DisplayVersion) -join ', '
    if ($versions -ne $HuherkoVersion) { $problems.Add("$($Step): Huherko Remote is registered with version '$versions' instead of '$HuherkoVersion'") }
}

function Get-Hash([string] $Path) { (Get-FileHash $Path -Algorithm SHA256).Hash }

# The names and contents of all files in the folder, logs aside.
function Get-Files([string] $Folder) {
    $files = @{}
    Get-ChildItem $Folder -File -Recurse -Force -ErrorAction Ignore | Where-Object Name -notmatch '\.log(\.\d+)?$' |
        ForEach-Object { $files[$_.FullName] = Get-Hash $_.FullName }
    return $files
}

function Compare-Files([string] $Step, [hashtable] $Before, [hashtable] $After) {
    if ($Before.Count -eq 0) { throw "$($Step): there is nothing to compare" }
    foreach ($file in $Before.Keys) {
        if (!$After.ContainsKey($file)) { $problems.Add("$($Step): $file was deleted") }
        elseif ($After[$file] -ne $Before[$file]) { $problems.Add("$($Step): $file was changed") }
    }
    foreach ($file in $After.Keys) { if (!$Before.ContainsKey($file)) { $problems.Add("$($Step): $file is new") } }
    Write-Host "$($Step): compared $($Before.Count) files"
}

# Everything of mRemoteNG that Huherko Remote must leave alone.
function Get-OriginalState {
    $state = Get-Files $original.Dir
    foreach ($folder in $original.Data, (Join-Path $env:LOCALAPPDATA 'Profi-KOM_Ltd'), (Join-Path $env:APPDATA 'Profi-KOM_Ltd')) {
        (Get-Files $folder).GetEnumerator() | ForEach-Object { $state[$_.Key] = $_.Value }
    }
    $state['InstallDir'] = "$((Get-ItemProperty $original.Key -ErrorAction Ignore).InstallDir)"
    foreach ($link in Get-Shortcut 'mRemoteNG') { $state[$link.FullName] = Get-Hash $link.FullName }
    return $state
}

# Starts the program, stops it after a while and returns the lines it logged. Answer gets the process ID and answers the windows of the
# program, as a user does. $Title is the one of the main window at the end.
function Test-Start([hashtable] $Program, [scriptblock] $Answer, [string] $Title = "$($Program.Title) - confCons.xml*") {
    $started = Get-Date
    $app = Start-Process (Join-Path $Program.Dir $Program.Exe) -PassThru
    if ($Answer) {
        try { & $Answer $app.Id | Write-Host } catch { $problems.Add("The windows of $($Program.Name) could not be answered: $_") }
    }
    Start-Sleep -Seconds 25
    $app.Refresh()
    if ($app.HasExited) { $problems.Add("$($Program.Name) ended by itself with exit code $($app.ExitCode)") }
    else {
        $found = $app.MainWindowTitle
        Write-Host "Running, window title: '$found'"
        if ($found -notlike $Title) { $problems.Add("The window of $($Program.Name) has the title '$found'") }
        $app.Kill($true)
        if (!$app.WaitForExit(60000)) { throw "$($Program.Name) could not be stopped" }
    }
    $crashes = @(Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = '.NET Runtime', 'Application Error'; StartTime = $started } -ErrorAction Ignore |
        Where-Object { $_.Message -like "*$($Program.Exe)*" })
    Write-Host "Crashes: $($crashes.Count)"
    if ($crashes.Count -gt 0) { $problems.Add("$($Program.Name) crashed: $($crashes[0].Message)") }

    if (!(Test-Path $Program.Log)) { $problems.Add("$($Program.Name) did not write $($Program.Log)"); return @() }
    Get-Content $Program.Log | Where-Object { $_ -match '^(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d),' -and [datetime] $Matches[1] -ge $started.AddSeconds(-1) }
}

function Get-Shortcut([string] $Name) {
    foreach ($folder in 'CommonDesktopDirectory', 'CommonPrograms', 'DesktopDirectory', 'Programs') {
        Get-ChildItem ([Environment]::GetFolderPath($folder)) -Filter "$Name.lnk" -File -Recurse -ErrorAction Ignore
    }
}

# The installed files are those of the build, and everything a user needs is there.
function Test-Files([string] $Step) {
    $compared = 0
    foreach ($file in Get-ChildItem $huherko.Dir -File -Recurse) {
        $relative = [System.IO.Path]::GetRelativePath($huherko.Dir, $file.FullName)
        $built = Join-Path $BuildDir $relative
        if (!(Test-Path $built)) { continue }
        $compared++
        if ((Get-Hash $file.FullName) -ne (Get-Hash $built)) { $problems.Add("$($Step): $relative differs from the build") }
    }
    Write-Host "Compared $compared installed files with the build"
    if ($compared -lt 100) { throw "$($Step): only $compared files of the application are installed" }
    $notices = 'License.txt', 'Credits.txt', 'Licenses\COPYING.txt', 'Licenses\CREDITS.md', 'Licenses\THIRD_PARTY_NOTICES.md'
    foreach ($required in @($huherko.Exe, 'HuherkoRemote.dll', 'PuTTYNG.exe') + $notices + $ChangedFiles + $plugins.ForEach({ "Plugins\HuherkoRemote.Plugins.$_.dll" })) {
        if (!(Test-Path (Join-Path $huherko.Dir $required))) { $problems.Add("$($Step): $required is missing") }
    }
    foreach ($shortcut in 'Huherko Remote', 'License', 'Credits', 'Readme') {
        # mRemoteNG has some with the same names in a folder of its own.
        $targets = @(Get-Shortcut $shortcut | ForEach-Object { (New-Object -ComObject WScript.Shell).CreateShortcut($_.FullName).TargetPath } |
            Where-Object { $_ -like "$($huherko.Dir)\*" })
        if ($targets.Count -eq 0) { $problems.Add("$($Step): the shortcut $shortcut is missing") }
        foreach ($target in $targets) {
            if (!(Test-Path $target)) { $problems.Add("$($Step): the shortcut $shortcut leads to '$target', which does not exist") }
        }
    }
    if ("$((Get-ItemProperty $huherko.Key -ErrorAction Ignore).InstallDir)".TrimEnd('\') -ne $huherko.Dir) { $problems.Add("$($Step): the installation folder is not in the registry") }
}

function Clear-Data {
    # mRemoteNG itself creates %APPDATA%\mRemoteNG, because its log configuration names it.
    foreach ($folder in $original.Data, $huherko.Data, (Join-Path $env:APPDATA 'mRemoteNG'), (Split-Path $original.Log), (Split-Path $huherko.Log), (Join-Path $env:LOCALAPPDATA 'Profi-KOM_Ltd'),
        (Join-Path $env:LOCALAPPDATA 'Huherko'), (Join-Path $env:APPDATA 'Profi-KOM_Ltd'), (Join-Path $env:APPDATA 'Huherko'), $huherko.Dir) {
        if (Test-Path $folder) { Remove-Item $folder -Recurse -Force }
    }
}

function Get-HuherkoOption([string] $Name) {
    $version = (Get-Item (Join-Path $huherko.Dir $huherko.Exe)).VersionInfo.FileVersion
    $file = @(Get-ChildItem (Join-Path $env:LOCALAPPDATA "Huherko\HuherkoRemote_*\$version\user.config") -ErrorAction Ignore)
    if ($file.Count -ne 1) { $problems.Add("There are $($file.Count) option files of version $version"); return }
    ([xml](Get-Content $file[0].FullName -Raw)).SelectSingleNode("//setting[@name='$Name']/value").InnerText
}

if ((Get-InstalledProduct $original) -or (Get-InstalledProduct $huherko)) { throw 'mRemoteNG or Huherko Remote is already installed on this computer' }

Write-Host '1. Install and start mRemoteNG'
Invoke-Msi '/i' $OriginalMsi
New-Item $original.Data -ItemType Directory -Force | Out-Null
$connections = Join-Path $original.Data 'confCons.xml'
Copy-Item $ConnectionsFile $connections
$knownHosts = Join-Path $original.Data 'ssh-transfer-known-hosts'
Set-Content $knownHosts '# mRemoteNG SshTransfer known hosts, format 1'
Test-Start $original | Out-Null

$config = @(Get-ChildItem (Join-Path $env:LOCALAPPDATA 'Profi-KOM_Ltd\mRemoteNG_*\*\user.config') -ErrorAction Ignore)
if ($config.Count -ne 1) { throw "mRemoteNG left $($config.Count) user.config files instead of 1" }
Write-Host "Options of mRemoteNG: $($config[0].FullName)"
# Options with other values than the default. The password is encrypted as mRemoteNG does it, for this user.
Add-Type -AssemblyName System.Security.Cryptography.ProtectedData
$encrypted = [System.Security.Cryptography.ProtectedData]::Protect([System.Text.Encoding]::UTF8.GetBytes('stored by the original'),
    [System.Text.Encoding]::UTF8.GetBytes('mRemoteNG option password'), [System.Security.Cryptography.DataProtectionScope]::CurrentUser)
$xml = [xml](Get-Content $config[0].FullName -Raw)
function Add-Option([string] $Class, [string] $Name, [string] $Value) {
    $group = $xml.SelectSingleNode("/configuration/configSections/sectionGroup[@name='userSettings']")
    if (!$group.SelectSingleNode("section[@name='$Class']")) {
        $section = $group.SelectSingleNode('section').CloneNode($true)
        $section.SetAttribute('name', $Class)
        $group.AppendChild($section) | Out-Null
    }
    $options = $xml.SelectSingleNode("/configuration/userSettings/*[name()='$Class']")
    if (!$options) { $options = $xml.SelectSingleNode('/configuration/userSettings').AppendChild($xml.CreateElement($Class)) }
    $options.SelectSingleNode("setting[@name='$Name']") | Where-Object { $_ } | ForEach-Object { $options.RemoveChild($_) | Out-Null }
    $option = $options.AppendChild($xml.CreateElement('setting'))
    $option.SetAttribute('name', $Name)
    $option.SetAttribute('serializeAs', 'String')
    $option.AppendChild($xml.CreateElement('value')).InnerText = $Value
}
Add-Option 'mRemoteNG.Properties.App' 'StartOnScreen' '3'
# mRemoteNG leaves it empty for the default file. The path must lead to the copy afterwards.
Add-Option 'mRemoteNG.Properties.OptionsConnectionsPage' 'ConnectionFilePath' $connections
Add-Option 'mRemoteNG.Properties.OptionsDBsPage' 'SQLPass' "dpapi:$([Convert]::ToBase64String($encrypted))"
$xml.Save($config[0].FullName)
$path = $xml.SelectSingleNode("//setting[@name='ConnectionFilePath']/value")
Write-Host "mRemoteNG saved the path of the connections file: $($path.InnerText)"
$state = Get-OriginalState

Write-Host '2. Install an earlier version of Huherko Remote beside it'
Invoke-Msi '/i' $EarlierMsi
Test-Registered 'Installation beside mRemoteNG' $true $newVersion
Compare-Files 'mRemoteNG after the installation of Huherko Remote' $state (Get-OriginalState)
$name = (Get-InstalledProduct $huherko).DisplayName
if ($name -notmatch '^Huherko Remote 1\.0\.0-dev\.\d+ \(64 bit\)$') { $problems.Add("The development build is registered as '$name'") }
if (!(Test-Path (Join-Path $huherko.Dir $ObsoleteFile))) { throw "The earlier build did not install $ObsoleteFile" }

# The list has no master password. Nobody answers the question for one, so it must not be opened, and the file stays a copy.
Write-Host '3. Start Huherko Remote for the first time'
$logLines = @(Test-Start $huherko { param($id) Wait-MasterPasswordQuestion $id } -Title $huherko.Title)
if ($logLines -match 'Connections loaded') { $problems.Add('The connections were loaded without a master password') }
$logLines | Where-Object { $_ -match "Loaded plugin '|Copied|Connections loaded| ERROR " } | Write-Host
foreach ($plugin in $plugins) {
    if (!($logLines -match "Loaded plugin 'mRp\.$plugin'")) { $problems.Add("The application did not load the plugin $plugin") }
}
if (!($logLines -match 'Copied \d+ files of mRemoteNG')) { $problems.Add('The data of mRemoteNG was not copied') }
if (!($logLines -match 'Copied the options from .*mRemoteNG')) { $problems.Add('The options of mRemoteNG were not copied') }
foreach ($file in $connections, $knownHosts) {
    $copy = Join-Path $huherko.Data (Split-Path $file -Leaf)
    if (!(Test-Path $copy) -or (Get-Hash $copy) -ne (Get-Hash $file)) { $problems.Add("$copy is not a copy of the file of mRemoteNG") }
}
if ((Get-HuherkoOption 'StartOnScreen') -ne '3') { $problems.Add('An option changed in mRemoteNG has another value') }
$path = Get-HuherkoOption 'ConnectionFilePath'
if ($path -ne (Join-Path $huherko.Data 'confCons.xml')) { $problems.Add("Huherko Remote opens the connections file '$path'") }
Compare-Files 'mRemoteNG after the first start of Huherko Remote' $state (Get-OriginalState)

Write-Host '4. Set the master password and decrypt the copied passwords'
$copiedList = Join-Path $huherko.Data 'confCons.xml'
$copiedHash = Get-Hash $copiedList
Test-Start $huherko { param($id) Set-MasterPassword $id $masterPassword -HasList } | Out-Null
if (!(Test-Path "$copiedList.v2.9.bak") -or (Get-Hash "$copiedList.v2.9.bak") -ne $copiedHash) { $problems.Add('There is no copy of the connections file without the master password') }
if (Select-String -Path $copiedList -SimpleMatch $masterPassword -Quiet) { $problems.Add('The master password stands in the connections file') }
$results = Join-Path ([System.IO.Path]::GetTempPath()) "imported-$([guid]::NewGuid())"
$env:HUHERKO_TEST_IMPORTED_DATA = '1'
$env:HUHERKO_TEST_MASTER_PASSWORD = $masterPassword
dotnet test $TestProject -c Release -p:Platform=x64 --no-build --filter 'FullyQualifiedName~ImportedDataTests' --results-directory $results --logger 'trx;LogFileName=imported.trx' | Write-Host
$exitCode = $LASTEXITCODE
$env:HUHERKO_TEST_IMPORTED_DATA = $null
$env:HUHERKO_TEST_MASTER_PASSWORD = $null
$counters = ([xml](Get-Content (Join-Path $results 'imported.trx') -Raw)).TestRun.ResultSummary.Counters
Write-Host "Tests of the copied data: $($counters.total), passed: $($counters.passed)"
if ($exitCode -ne 0 -or [int] $counters.total -lt 2 -or $counters.passed -ne $counters.total) { $problems.Add('The copied passwords could not be decrypted') }

$unlock = { param($id) Enter-MasterPassword $id $masterPassword }

Write-Host '5. Replace it with a newer build of the same version'
$userFile = Join-Path $huherko.Dir 'Plugins\installed-by-the-user.txt'
Set-Content $userFile 'keep'
# Huherko Remote has data of its own now. Whatever changes in mRemoteNG must not get into it.
$data = Get-Files $huherko.Data
Copy-Item $connections "$connections.changed-later"
$state = Get-OriginalState
Invoke-Msi '/i' $NewMsi
Test-Registered 'Upgrade' $true $newVersion
Compare-Files 'mRemoteNG after the upgrade of Huherko Remote' $state (Get-OriginalState)
if (Test-Path (Join-Path $huherko.Dir $ObsoleteFile)) { $problems.Add("$ObsoleteFile of the earlier build is still installed") }
if (!(Test-Path $userFile)) { $problems.Add('The upgrade deleted a file from the Plugins folder of the user') }
Test-Files 'Upgrade'
$version = (Get-Item (Join-Path $huherko.Dir $huherko.Exe)).VersionInfo
Write-Host "$($huherko.Exe): $($version.FileDescription), $($version.ProductName), $($version.CompanyName), $($version.LegalCopyright), $($version.FileVersion)"
# NewMsi is a release, EarlierMsi a development build of it.
if ($version.ProductVersion -ne '1.0.0') { $problems.Add("The executable has the product version '$($version.ProductVersion)'") }
if ((Get-InstalledProduct $huherko).DisplayName -ne 'Huherko Remote (64 bit)') { $problems.Add("The release is registered as '$((Get-InstalledProduct $huherko).DisplayName)'") }
if ($version.FileDescription -ne 'Huherko Remote' -or $version.ProductName -ne 'Huherko Remote') { $problems.Add('The executable does not name Huherko Remote') }
if ($version.LegalCopyright -notlike '*Riley McArdle*Felix Deimel*') { $problems.Add('The executable does not name the original authors') }
$logLines = @(Test-Start $huherko $unlock)
if ($logLines -match 'Copied \d+ files of mRemoteNG|Copied the options') { $problems.Add('Data was copied a second time') }
foreach ($file in $data.Keys | Where-Object { $_ -match '(confCons\.xml|known-hosts)$' }) {
    if (!(Test-Path $file) -or (Get-Hash $file) -ne $data[$file]) { $problems.Add("$file was changed by the upgrade") }
}
if ((Get-HuherkoOption 'StartOnScreen') -ne '3') { $problems.Add('An option has another value after the upgrade') }

Write-Host '6. Upgrade it to a higher version'
$state = Get-OriginalState
$data = Get-Files $huherko.Data
Invoke-Msi '/i' $LaterMsi
Test-Registered 'Higher version' $true $laterVersion
Compare-Files 'mRemoteNG after the upgrade to a higher version' $state (Get-OriginalState)
Compare-Files 'Data after the upgrade to a higher version' $data (Get-Files $huherko.Data)
if (!(Test-Path $userFile)) { $problems.Add('The upgrade to a higher version deleted a file from the Plugins folder of the user') }
Test-Files 'Higher version'
Test-Start $huherko $unlock | Out-Null

Write-Host '7. Start mRemoteNG, uninstall it and start Huherko Remote'
Test-Start $original | Out-Null
$files = Get-Files $huherko.Dir
foreach ($product in Get-InstalledProduct $original) { Invoke-Msi '/x' $product.PSChildName }
Test-Registered 'Removal of mRemoteNG' $false $laterVersion
Compare-Files 'Huherko Remote after the removal of mRemoteNG' $files (Get-Files $huherko.Dir)
Test-Files 'Removal of mRemoteNG'
Test-Start $huherko $unlock | Out-Null

Write-Host '8. Install mRemoteNG again and uninstall Huherko Remote'
Invoke-Msi '/i' $OriginalMsi
Test-Registered 'Installation of mRemoteNG beside Huherko Remote' $true $laterVersion
Compare-Files 'Huherko Remote after the installation of mRemoteNG' $files (Get-Files $huherko.Dir)
$state = Get-OriginalState
$data = Get-Files $huherko.Data

function Test-Uninstall([string] $Step, [bool] $OriginalInstalled) {
    foreach ($product in Get-InstalledProduct $huherko) { Invoke-Msi '/x' $product.PSChildName }
    Test-Registered $Step $OriginalInstalled ''
    $left = @(Get-ChildItem $huherko.Dir -File -Recurse -ErrorAction Ignore | Where-Object { $_.FullName -ne $userFile })
    Write-Host "Files left in the installation folder: $($left.Count)"
    if ($left.Count -gt 0) { $problems.Add("$($Step): $($left.Count) files are left, such as $($left[0].FullName)") }
    if (Get-Shortcut 'Huherko Remote') { $problems.Add("$($Step): a shortcut is left") }
    if ((Get-ItemProperty $huherko.Key -ErrorAction Ignore).InstallDir) { $problems.Add("$($Step): the installation folder is still in the registry") }
}

Test-Uninstall 'Removal of Huherko Remote' $true
Compare-Files 'mRemoteNG after the removal of Huherko Remote' $state (Get-OriginalState)
Compare-Files 'Data after the removal of Huherko Remote' $data (Get-Files $huherko.Data)
Test-Start $original | Out-Null
foreach ($product in Get-InstalledProduct $original) { Invoke-Msi '/x' $product.PSChildName }

Write-Host '9. Install Huherko Remote on a computer without mRemoteNG'
Clear-Data
Invoke-Msi '/i' $NewMsi
Test-Registered 'Clean installation' $false $newVersion
Test-Files 'Clean installation'
$logLines = @(Test-Start $huherko { param($id) Set-MasterPassword $id $masterPassword })
if ($logLines -match 'Copied') { $problems.Add('Something was copied on a computer without mRemoteNG') }
foreach ($folder in $original.Data, (Split-Path $original.Log), (Join-Path $env:APPDATA 'mRemoteNG')) {
    if (Test-Path $folder) { $problems.Add("Huherko Remote created $folder") }
}
Test-Uninstall 'Removal after a clean installation' $false

# For Windows, 1.0.0 is older than 1.78.3.
Write-Host '10. Replace a development build 1.78.3, beside mRemoteNG'
Clear-Data
Invoke-Msi '/i' $OriginalMsi
New-Item $original.Data -ItemType Directory -Force | Out-Null
Copy-Item $ConnectionsFile $connections
Test-Start $original | Out-Null
Invoke-Msi '/i' $DevelopmentMsi
Test-Registered 'Installation of 1.78.3' $true '1.78.3.0'
Test-Start $huherko { param($id) Set-MasterPassword $id $masterPassword -HasList } | Out-Null
$config = @(Get-ChildItem (Join-Path $env:LOCALAPPDATA 'Huherko\HuherkoRemote_*\1.78.3.*\user.config') -ErrorAction Ignore)
if ($config.Count -ne 1) { throw "Huherko Remote 1.78.3 left $($config.Count) user.config files instead of 1" }
Write-Host "Options of 1.78.3: $($config[0].FullName)"
$xml = [xml](Get-Content $config[0].FullName -Raw)
Add-Option 'HuherkoRemote.Properties.App' 'StartOnScreen' '4'
$xml.Save($config[0].FullName)
$configHash = Get-Hash $config[0].FullName
$ownPlugin = Join-Path $huherko.Dir 'Plugins\installed-by-the-user.txt'
Set-Content $ownPlugin 'keep'
$state = Get-OriginalState
$data = Get-Files $huherko.Data

Invoke-Msi '/i' $NewMsi
Test-Registered 'Replacement of 1.78.3' $true $newVersion
Compare-Files 'mRemoteNG after the replacement of 1.78.3' $state (Get-OriginalState)
Compare-Files 'Data after the replacement of 1.78.3' $data (Get-Files $huherko.Data)
if (!(Test-Path $ownPlugin)) { $problems.Add('The replacement of 1.78.3 deleted a file from the Plugins folder of the user') }
Test-Files 'Replacement of 1.78.3'
$logLines = @(Test-Start $huherko $unlock)
$logLines | Where-Object { $_ -match "Loaded plugin '|Copied|Connections loaded| ERROR " } | Write-Host
foreach ($plugin in $plugins) {
    if (!($logLines -match "Loaded plugin 'mRp\.$plugin'")) { $problems.Add("After 1.78.3, the application did not load the plugin $plugin") }
}
if (!($logLines -match 'Copied the options from .*1\.78\.3')) { $problems.Add('The options of 1.78.3 were not taken over') }
if ((Get-HuherkoOption 'StartOnScreen') -ne '4') { $problems.Add('An option of 1.78.3 has another value in 1.0.0') }
if ((Get-Hash "$($config[0].Directory.Parent.FullName)\development-$($config[0].Directory.Name)\user.config") -ne $configHash) { $problems.Add('The options of 1.78.3 were changed') }
foreach ($file in $data.Keys | Where-Object { $_ -match '(confCons\.xml|known-hosts)$' }) {
    if (!(Test-Path $file) -or (Get-Hash $file) -ne $data[$file]) { $problems.Add("$file was changed by the first start after 1.78.3") }
}
Compare-Files 'mRemoteNG after the first start after 1.78.3' $state (Get-OriginalState)
if (@(Test-Start $huherko $unlock) -match 'Copied') { $problems.Add('Something was copied again at the second start after 1.78.3') }
Test-Uninstall 'Removal after the replacement of 1.78.3' $true
foreach ($product in Get-InstalledProduct $original) { Invoke-Msi '/x' $product.PSChildName }

if ($problems.Count -gt 0) {
    Write-Host "Installer problems: $($problems.Count)"
    $problems | ForEach-Object { Write-Host "::error title=Installer test::$_" }
    exit 1
}
Write-Host 'Installer test passed'
