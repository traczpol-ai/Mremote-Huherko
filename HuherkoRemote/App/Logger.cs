using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows.Forms;
using System.Xml;
using HuherkoRemote.App.Info;
using HuherkoRemote.App.Logging;
using NLog;
using NLog.Common;
using NLog.Config;

namespace HuherkoRemote.App
{
    [SupportedOSPlatform("windows")]
    public class Logger
    {
        public static readonly Logger Instance = new();

        internal const string ConfigFileName = "nlog.config";
        internal const string FileTargetName = "LogFile";
        internal const string SyslogTargetName = "Syslog";

        // Not the global one of NLog, which would look for configuration files in other folders by itself.
        private readonly LogFactory _factory = new();

        private LoggingConfiguration _configuration = new();
        private RollingLogFileTarget _fileTarget;

        public NLog.Logger Log { get; private set; }

        public static string DefaultLogPath => BuildLogFilePath();

        private Logger()
        {
            Initialize();
        }

        private void Initialize()
        {
            _factory.Setup().SetupExtensions(extensions => extensions
                .RegisterTarget<RollingLogFileTarget>("RollingLogFile")
                .RegisterLayoutRenderer("log-thread", _ => GetThreadName()));

            if (string.IsNullOrEmpty(Properties.OptionsNotificationsPage.Default.LogFilePath))
            {
                Properties.OptionsNotificationsPage.Default.LogFilePath = BuildLogFilePath();
            }

            SetLogPath(Properties.OptionsNotificationsPage.Default.LogToApplicationDirectory ? DefaultLogPath : Properties.OptionsNotificationsPage.Default.LogFilePath);
        }

        public void SetLogPath(string path)
        {
            // Not the current directory, which is another one when the application is started by, for example,
            // the installer or a script. Without the configuration nothing is logged.
            _configuration = LoadConfiguration(Path.Combine(AppContext.BaseDirectory, ConfigFileName));

            _fileTarget = _configuration.FindTargetByName<RollingLogFileTarget>(FileTargetName);
            if (_fileTarget != null)
                _fileTarget.FilePath = string.IsNullOrEmpty(path) ? null : Path.GetFullPath(path, AppContext.BaseDirectory);

            _factory.Configuration = _configuration;
            Log = _factory.GetLogger("Logger");

            ConfigureSyslog();
        }

        /// <summary>Reads the configuration file. If that fails, the application runs without a log.</summary>
        internal LoggingConfiguration LoadConfiguration(string file)
        {
            try
            {
                // NLog would read a changed file by itself, but not the path of the log, which is in the options.
                return new XmlLoggingConfiguration(file, _factory) { AutoReload = false };
            }
            catch (Exception ex) when (ex is NLogConfigurationException or XmlException or IOException or UnauthorizedAccessException)
            {
                InternalLogger.Error(ex, "The log configuration {0} cannot be read", file);
                return new LoggingConfiguration(_factory);
            }
        }

        /// <summary>
        /// Adds or removes the syslog target based on the current notification options. When enabled, log messages are
        /// forwarded to the configured remote syslog server via UDP (RFC 3164) instead of being written to the log file.
        /// </summary>
        public void ConfigureSyslog()
        {
            // Remove any previously added syslog target so settings changes take effect.
            if (_configuration.FindTargetByName(SyslogTargetName) != null)
                _configuration.RemoveTarget(SyslogTargetName);

            bool enabled = Properties.OptionsNotificationsPage.Default.LogToSyslog;
            string host = Properties.OptionsNotificationsPage.Default.SyslogServerHost;
            int port = Properties.OptionsNotificationsPage.Default.SyslogServerPort;

            Exception error = null;
            if (enabled)
            {
                try
                {
                    AddSyslogTarget(BuildSyslogTarget(host, port));
                }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.Net.Sockets.SocketException)
                {
                    Properties.OptionsNotificationsPage.Default.LogToSyslog = false;
                    enabled = false;
                    error = ex;
                }
            }

            if (_fileTarget != null)
                _fileTarget.Suspended = enabled;
            _factory.ReconfigExistingLoggers();

            if (error != null)
                Log.Warn(error, "Syslog has been disabled because its server endpoint is invalid.");
        }

        /// <summary>Gives the target the messages of the log file, with the levels and filters set for it in the configuration file.</summary>
        private void AddSyslogTarget(SyslogTarget target)
        {
            _configuration.AddTarget(target);

            bool added = false;
            foreach (LoggingRule rule in _configuration.LoggingRules)
            {
                if (_fileTarget == null || !rule.Targets.Contains(_fileTarget)) continue;
                rule.Targets.Add(target);
                added = true;
            }

            if (!added)
                _configuration.AddRule(LogLevel.Debug, LogLevel.Fatal, target);
        }

        /// <summary>
        /// Builds a <see cref="SyslogTarget"/> for the given host and port.
        /// </summary>
        internal static SyslogTarget BuildSyslogTarget(string host, int port)
        {
            if (port is < 1 or > 65535)
                throw new ArgumentOutOfRangeException(nameof(port), "Syslog port must be between 1 and 65535.");

            IPAddress[] addresses = Dns.GetHostAddresses(host);
            if (addresses.Length == 0)
                throw new InvalidOperationException("The syslog server host did not resolve to an IP address.");

            return new SyslogTarget(SyslogTargetName, new IPEndPoint(addresses[0], port), SettingsFileInfo.DataFolderName);
        }

        /// <summary>The name of the thread, or its number if it has none of its own: those of the thread pool share theirs.</summary>
        private static string GetThreadName()
        {
            Thread thread = Thread.CurrentThread;
            return string.IsNullOrEmpty(thread.Name) || thread.Name.StartsWith(".NET ", StringComparison.Ordinal)
                ? thread.ManagedThreadId.ToString(CultureInfo.InvariantCulture)
                : thread.Name;
        }

        private static string BuildLogFilePath()
        {
            string logFilePath = Runtime.IsPortableEdition ? GetLogPathPortableEdition() : GetLogPathNormalEdition();

            return Path.Combine(logFilePath, SettingsFileInfo.DataFolderName + ".log");
        }

        private static string GetLogPathNormalEdition()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), SettingsFileInfo.DataFolderName);
        }

        private static string GetLogPathPortableEdition()
        {
            return Application.StartupPath;
        }

    }
}