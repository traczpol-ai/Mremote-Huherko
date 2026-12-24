using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.Versioning;
using HuherkoRemote.App;
using HuherkoRemote.Messages;
using HuherkoRemote.Resources.Language;

namespace HuherkoRemote.Connection.Protocol.PowerShell
{
    [SupportedOSPlatform("windows")]
    public class ProtocolPowerShell(ConnectionInfo connectionInfo) : ConsoleProtocolBase
    {
        #region Private Fields

        // The environment variables which hand the connection values to the PowerShell process.
        internal const string HostnameVariable = "HUHERKO_PS_HOSTNAME";
        internal const string UsernameVariable = "HUHERKO_PS_USERNAME";
        internal const string PasswordVariable = "HUHERKO_PS_PASSWORD";

        private const string WindowsPowerShellFile = "powershell.exe";

        // Maximum number of login attempts; can be configured through options.
        private const int MaxLoginAttempts = 3;

        private readonly ConnectionInfo _connectionInfo = connectionInfo;

        #endregion

        #region Protected Properties

        protected override Color BackgroundColor => ColorTranslator.FromHtml("#012456");

        #endregion

        #region Public Methods

        public override bool Connect()
        {
            try
            {
                Runtime.MessageCollector?.AddMessage(MessageClass.InformationMsg, "Attempting to start remote PowerShell session.", true);

                // Path to the PowerShell executable; can be configured through options.
                string psExe = FindPowerShell(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                                              Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                              Environment.SystemDirectory,
                                              File.Exists);
                if (psExe == null)
                {
                    Runtime.MessageCollector?.AddMessage(MessageClass.ErrorMsg,
                        "Cannot start the PowerShell session: neither PowerShell 7 nor Windows PowerShell was found.");
                    return false;
                }

                if (Path.GetFileName(psExe).Equals(WindowsPowerShellFile, StringComparison.OrdinalIgnoreCase))
                {
                    Runtime.MessageCollector?.AddMessage(MessageClass.WarningMsg,
                        "PowerShell 7 was not found, so the connection uses Windows PowerShell.");
                }

                string psUsername;
                if (string.IsNullOrEmpty(_connectionInfo.Domain))
                    // Set the username without domain 
                    psUsername = _connectionInfo.Username;
                else
                    // Set the username to Domain\Username if Domain is not empty
                    psUsername = $"{_connectionInfo.Domain}\\{_connectionInfo.Username}";

                StartConsoleProcess(BuildStartInfo(psExe, _connectionInfo.Hostname, psUsername, _connectionInfo.Password));

                base.Connect();
                return true;
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector?.AddExceptionMessage(Language.ConnectionFailed, ex);
                return false;
            }
        }

        #endregion

        #region Internal Methods

        /// <summary>
        /// Returns the PowerShell which a connection starts: PowerShell 7 as installed for all users, else as
        /// installed from the Microsoft Store or an MSIX package for the current user, else Windows PowerShell.
        /// Returns null when there is none. PATH is not searched, so only these folders can provide the program.
        /// </summary>
        internal static string FindPowerShell(string programFiles, string localApplicationData, string systemDirectory,
                                              Func<string, bool> fileExists)
        {
            (string Folder, string File)[] places =
            [
                (programFiles, @"PowerShell\7\pwsh.exe"),
                (localApplicationData, @"Microsoft\WindowsApps\pwsh.exe"),
                (systemDirectory, @"WindowsPowerShell\v1.0\" + WindowsPowerShellFile)
            ];

            foreach ((string folder, string file) in places)
            {
                // An unknown folder is empty; the path would then depend on the current directory.
                if (string.IsNullOrEmpty(folder))
                    continue;

                string path = Path.Combine(folder, file);
                if (fileExists(path))
                    return path;
            }

            return null;
        }

        /// <summary>
        /// Describes the PowerShell process of the connection. The hostname, username and password come from the
        /// connections file, and PowerShell runs what follows -Command as code, so they are not part of the command
        /// line. The process gets them in environment variables, which the command passes to the script as values.
        /// This also keeps the password out of the command line which other programs and logs can read.
        /// </summary>
        internal static ProcessStartInfo BuildStartInfo(string psExe, string hostname, string username, string password)
        {
            hostname ??= string.Empty;
            username ??= string.Empty;
            password ??= string.Empty;

            ProcessStartInfo startInfo = new(psExe);
            //* The -NoProfile parameter would be a valuable addition but should be able to be deactivated.
            startInfo.ArgumentList.Add("-NoExit");

            // Without a remote host the connection is only a local shell.
            string target = hostname.Trim();
            if (target.Length == 0 || target.Equals("localhost", StringComparison.OrdinalIgnoreCase))
                return startInfo;

            // An environment variable ends at a NUL character; the rest could define further variables.
            if (hostname.Contains('\0') || username.Contains('\0') || password.Contains('\0'))
                throw new ArgumentException("The hostname, username and password must not contain a NUL character.");

            startInfo.Environment[HostnameVariable] = hostname;
            startInfo.Environment[UsernameVariable] = username;
            startInfo.Environment[PasswordVariable] = password;

            startInfo.ArgumentList.Add("-Command");
            startInfo.ArgumentList.Add($"& {{ {BuildLoginScript()} }} -Hostname $env:{HostnameVariable} " +
                                       $"-Username $env:{UsernameVariable} -Password $env:{PasswordVariable} " +
                                       $"-LoginAttempts {MaxLoginAttempts}");
            return startInfo;
        }

        #endregion

        #region Private Methods

        /*
         * The PowerShell script is designed to facilitate multiple login attempts to a remote host using user-provided credentials,
         * with an option to specify the maximum number of attempts.
         * It handles username and password entry, attempts to establish a PSSession, and reports on login outcomes, ensuring a graceful exit in case of repeated failures.
         */
        private static string BuildLoginScript()
        {
            return $@"
                    [CmdletBinding()]
                    param (
                        [Parameter(Mandatory=$true)]
                        [String] $Hostname,         # The hostname you want to connect to (mandatory parameter)
                        [String] $Username,         # The username, if provided
                        [String] $Password,         # The password for authentication
                        [int]    $LoginAttempts = 3 # The number of login attempts, default set to 3
                    )

                    # Dynamically parameters
                    DynamicParam {{
                        $RuntimeParameterDictionary = New-Object System.Management.Automation.RuntimeDefinedParameterDictionary;

                        # SecurePassword
                        $ParameterName = 'SecurePassword';
                        $AttributeCollection = New-Object System.Collections.ObjectModel.Collection[System.Attribute];
                        $ParameterAttribute = New-Object System.Management.Automation.ParameterAttribute;
                        $ParameterAttribute.Mandatory = $False;
                        $AttributeCollection.Add($ParameterAttribute);
                        try {{
                            # Try converting the stored password to a secure string
                            $PSBoundParameters.$($ParameterName) = ConvertTo-SecureString $Password -AsPlainText -Force -ErrorAction Stop;
                        }}
                        catch{{
                            # Create an empty SecureString if the password cannot be converted (if the password is empty)
                            $PSBoundParameters.$($ParameterName) = [SecureString]::new();
                        }}
                        $PSBoundParameters.Password = $null;
                        $RuntimeParameter = New-Object System.Management.Automation.RuntimeDefinedParameter($ParameterName, [SecureString], $AttributeCollection);
                        $RuntimeParameterDictionary.Add($ParameterName, $RuntimeParameter);

                        return $RuntimeParameterDictionary;
                    }}

                    process {{
                        # The values have arrived as parameters. Programs started from this session must not inherit them.
                        Remove-Item -Path Env:{HostnameVariable}, Env:{UsernameVariable}, Env:{PasswordVariable} -ErrorAction SilentlyContinue;

                        # Initialize the $cred variable
                        $cred = $null;

                        # Check if a username is provided. 
                        #   Please note that some logins may not require a password. Therefore, the first attempt can fail if a username is set and a password is not.
                        if (-not [string]::IsNullOrEmpty($PSBoundParameters.Username)) {{
                            # Create a PSCredential object with the provided username and password
                            $cred = New-Object System.Management.Automation.PSCredential ($PSBoundParameters.Username, $PSBoundParameters.SecurePassword);

                            # It will be needed to determine whether the login credentials were provided or not.
                            $providedCred = $true;
                        }}

                        # At least one login attempt is required to ensure functionality
                        if ($LoginAttempts -lt 0) {{$LoginAttempts = 1;}}

                        # Loop for connection attempts for $LoginAttempts
                        for ($i = 0; $i -lt $LoginAttempts; $i++) {{
                            <#
                                The cases for when 'Get-Credential' is needed:
                                1. `$i -gt 0`: Indicates the first login attempt has failed.
                                2. `-not $cred`: Implies that no credentials have been sent to the function.
                                3. `$cred -and $cred.UserName -match ""^([^\\]+\\)$""`: Implies that only the regular Windows domain name is parameterized.

                                NOTE:
                                If the regular expression is used in an if statement such as if (.... -match ""^[^\\]+\\$"")...,
                                there will be conversion problems with the string. This can then lead to errors when executing PowerShell.

                                To work around this problem, create the $regex variable and enclose the expression in single quotes.
                                Due to the use of variables, double quotes are no longer required in the if statement, and it can be written as follows: if (.... -match $Regex)....
                                This approach avoids possible string conversion problems caused by double quotes.
                            #>
                            [string] $regex = '^[^\\]+\\$'
                            if ($i -gt 0 -or (-not $cred) -or ($cred -and $cred.Username -match $regex)){{
                                # Prompt for credentials with a message and pre-fill username if available
                                try {{
                                    if (-not [string]::IsNullOrEmpty($cred.UserName)) {{
                                        $cred = Get-Credential -Message $Hostname -UserName $cred.UserName -ErrorAction Stop;
                                    }}
                                    else {{
                                        $cred = Get-Credential -Message $Hostname -ErrorAction Stop;
                                    }}

                                    $providedCred = $false; # provided creds are overwritten
                                }}
                                catch {{
                                    # If something is wrong for $cred
                                    $cred = $null
                                }}
                            }}

                            # Try PSSession
                            try {{
                                # If credentials are not provided, abort the loop (mean Get-Credential is canceled)
                                if ( $cred ) {{
                                    Enter-PSSession -ComputerName $Hostname -Credential $cred -ErrorAction Stop;
                                    break;  # Successfully entered PSSession, exit the loop
                                }}
                                else {{
                                    write-Host '{Language.PsCanceled}';
                                    exit;
                                }}
                            }}
                            # Handle the case when PSSession entry fails
                            catch [System.Management.Automation.Remoting.PSRemotingTransportException]{{
                                If (-not $providedCred) {{
                                    Write-Host '{Language.PsConnectionFailed}';
                                    Write-Host;
                                }}
                                else {{
                                    $LoginAttempts++;
                                }}
                            }}
                            catch {{
                                # Handle other exceptions
                                Write-Host $_.Exception.Message;
                                Write-Host;
                                Write-Host '{Language.PsFailed}';
                                exit;
                            }}
                        }}

                        # Maximum login attempts reached
                        if ($i -ge $LoginAttempts) {{
                            Write-Host '{Language.PsLoginAttempts}';
                            exit;
                        }}
                    }}
                ";
        }

        #endregion

        #region Enumerations

        public enum Defaults
        {
            Port = 5985
        }

        #endregion
    }
}
