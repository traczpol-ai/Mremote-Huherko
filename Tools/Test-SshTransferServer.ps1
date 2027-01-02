<#
.SYNOPSIS
Runs tests against a real OpenSSH server on this computer: those of the SSH file transfer plugin, or others.

.DESCRIPTION
For a throwaway computer such as a runner of GitHub Actions: it needs an administrator, replaces the configuration of the OpenSSH
server of Windows and sets its shell. The server listens on 127.0.0.1 only. The account, its random password and the host keys
exist only while the script runs. It fails if a test is ignored.

The tests may let a key log in: they write its public half to the file in HUHERKO_SFTP_AUTHORIZED_KEYS. HUHERKO_SFTP_HOST_KEYS has
the fingerprints of the server, separated by spaces.

The shell is Bash of Git for Windows, because the plugin quotes remote paths for a POSIX shell, as on the usual servers.
#>
param(
    [Parameter(Mandatory)] [string] $TestProject,
    [Parameter(Mandatory)] [string] $ResultsDirectory,
    [string] $Filter = 'TestCategory=RealScp|TestCategory=RealSftp',
    [string] $ResultsName = 'RealSshServer'
)

$ErrorActionPreference = 'Stop'
if (!$env:GITHUB_ACTIONS) { throw 'This script changes the OpenSSH server of the computer. It only runs in GitHub Actions.' }

$port = 22022
$user = 'huherko-ssh'
$serverFolder = Join-Path $env:ProgramData 'ssh'
$authorizedKeys = Join-Path $serverFolder 'huherko_authorized_keys'
$shellKey = 'HKLM:\SOFTWARE\OpenSSH'
$bash = Join-Path $env:ProgramFiles 'Git\bin\bash.exe'
$password = 'Aa1-' + [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
Write-Host "::add-mask::$password"
$sid = $null
$variables = @()

try {
    if (!(Get-Service sshd -ErrorAction Ignore)) {
        Write-Host 'Installing the OpenSSH server of Windows'
        Add-WindowsCapability -Online -Name 'OpenSSH.Server~~~~0.0.1.0' | Out-Null
    }
    if (!(Test-Path $bash)) { throw "$bash is missing" }
    Stop-Service sshd -ErrorAction Ignore
    # Keys that were there already are not used.
    if (Test-Path $serverFolder) { Remove-Item (Join-Path $serverFolder 'ssh_host_*') -Force }

    $secret = ConvertTo-SecureString $password -AsPlainText -Force
    $account = New-LocalUser -Name $user -Password $secret -Description 'Only for the tests of the SSH file transfer' -AccountNeverExpires
    $sid = $account.SID.Value
    Add-LocalGroupMember -SID 'S-1-5-32-545' -Member $user

    # The first sign-in creates the profile, which is the home folder of the SSH session.
    $credential = [pscredential]::new(".\$user", $secret)
    Start-Process cmd.exe -ArgumentList '/c', 'exit' -Credential $credential -LoadUserProfile -WorkingDirectory $env:SystemRoot -Wait
    $profileFolder = (Get-ItemProperty "HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\$sid").ProfileImagePath
    foreach ($folder in 'uploads', 'denied') { New-Item (Join-Path $profileFolder $folder) -ItemType Directory | Out-Null }
    icacls (Join-Path $profileFolder 'uploads') /grant "*${sid}:(OI)(CI)F" /Q
    if ($LASTEXITCODE -ne 0) { throw "icacls failed with exit code $LASTEXITCODE" }
    icacls (Join-Path $profileFolder 'denied') /deny "*${sid}:(OI)(CI)(W)" /Q
    if ($LASTEXITCODE -ne 0) { throw "icacls failed with exit code $LASTEXITCODE" }

    New-Item $serverFolder -ItemType Directory -Force | Out-Null
    Set-Content (Join-Path $serverFolder 'sshd_config') @(
        "Port $port"
        'ListenAddress 127.0.0.1'
        "AllowUsers $user"
        'PasswordAuthentication yes'
        'PubkeyAuthentication yes'
        'AuthorizedKeysFile __PROGRAMDATA__/ssh/huherko_authorized_keys'
        # The file belongs to the account that runs the tests.
        'StrictModes no'
        'Subsystem sftp sftp-server.exe'
    ) -Encoding ascii
    New-Item $authorizedKeys -ItemType File -Force | Out-Null
    New-Item $shellKey -Force | Out-Null
    New-ItemProperty $shellKey -Name DefaultShell -Value $bash -PropertyType String -Force | Out-Null
    Start-Service sshd
    # The tests put their keys into the agent and take all of them out again. It is turned off in a new Windows.
    Set-Service ssh-agent -StartupType Manual
    Start-Service ssh-agent
    $listening = @(Get-NetTCPConnection -LocalPort $port -State Listen)
    if (!$listening -or ($listening | Where-Object LocalAddress -ne '127.0.0.1')) { throw "The server does not listen on 127.0.0.1 only: $($listening.LocalAddress)" }
    Write-Host "OpenSSH $((Get-Item "$env:SystemRoot\System32\OpenSSH\sshd.exe").VersionInfo.ProductVersion) listens on 127.0.0.1:$port"

    $hostKeys = Get-ChildItem (Join-Path $serverFolder 'ssh_host_*_key.pub') | ForEach-Object {
        (& "$env:SystemRoot\System32\OpenSSH\ssh-keygen.exe" -l -f $_.FullName).Split(' ')[1]
        if ($LASTEXITCODE -ne 0) { throw "Reading $($_.Name) failed with exit code $LASTEXITCODE" }
    }

    foreach ($kind in 'SCP', 'SFTP') {
        # Relative to the home folder: the SFTP server and the shell write absolute paths differently.
        $values = @{ HOST = '127.0.0.1'; PORT = $port; USER = $user; PASSWORD = $password; DIR = 'uploads'; DENIED_DIR = 'denied'; AUTHORIZED_KEYS = $authorizedKeys; HOST_KEYS = "$hostKeys" }
        foreach ($name in $values.Keys) {
            $variables += "HUHERKO_${kind}_$name"
            Set-Item "Env:HUHERKO_${kind}_$name" $values[$name]
        }
    }

    # Two of the tests wait for the time limits of the plugin, one of them more than 5 minutes.
    dotnet test $TestProject -c Release -p:Platform=x64 --no-build --filter $Filter `
        --results-directory $ResultsDirectory --logger "trx;LogFileName=$ResultsName.trx" `
        --blame-hang-timeout 15m --blame-hang-dump-type none '--' RunConfiguration.TreatNoTestsAsError=true
    $exitCode = $LASTEXITCODE

    $trx = [xml](Get-Content (Join-Path $ResultsDirectory "$ResultsName.trx") -Raw)
    $results = @($trx.TestRun.Results.UnitTestResult)
    $passed = @($results | Where-Object outcome -eq 'Passed').Count
    Write-Host "Tests with a real SSH server: $($results.Count), passed: $passed"
    $results | Where-Object testName -like 'TheLibraryUpload*' | ForEach-Object { Write-Host $_.Output.StdOut }
    if ($exitCode -ne 0) { throw "Tests failed with exit code $exitCode" }
    if ($results.Count -eq 0 -or $passed -ne $results.Count) { throw 'Tests with a real SSH server were skipped' }
}
finally {
    foreach ($variable in $variables) { Remove-Item "Env:$variable" -ErrorAction Ignore }
    Stop-Service ssh-agent, sshd -Force -ErrorAction Continue
    Set-Service ssh-agent -StartupType Disabled -ErrorAction Continue
    Remove-ItemProperty $shellKey -Name DefaultShell -ErrorAction Ignore
    foreach ($file in 'ssh_host_*', 'sshd_config', 'huherko_authorized_keys') { Remove-Item (Join-Path $serverFolder $file) -Force -ErrorAction Continue }
    if ($sid) {
        # Sessions that a test left hanging would keep the profile in use.
        Get-CimInstance Win32_Process -Filter "Name = 'scp.exe' OR Name = 'bash.exe' OR Name = 'sftp-server.exe' OR Name = 'sshd.exe'" |
            Where-Object { (Invoke-CimMethod $_ -MethodName GetOwnerSid).Sid -eq $sid } |
            ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction Continue }
        # Windows unloads the profile a moment after the last session.
        for ($i = 1; ($userProfile = Get-CimInstance Win32_UserProfile -Filter "SID = '$sid'") -and $i -le 15; $i++) {
            Remove-CimInstance $userProfile -ErrorAction SilentlyContinue
            Start-Sleep 2
        }
        if ($userProfile) { Write-Host "The profile folder $($userProfile.LocalPath) is still in use and stays until the runner is discarded" }
        Remove-LocalUser -SID $sid
        Write-Host "Removed the account $user"
    }
}
