using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows.Forms;
using static System.Environment;


namespace HuherkoRemote.App.Info
{
    [SupportedOSPlatform("windows")]
    public static class GeneralAppInfo
    {
        /// <summary>The name shown to the user. Directory.Build.props sets the same name as the product.</summary>
        public const string DisplayName = "Huherko Remote";

        private const string UrlRepository = "https://github.com/traczpol-ai/Mremote-Huherko";
        public const string UrlHome = UrlRepository;
        public const string UrlBugs = UrlRepository + "/issues/new";
        public const string UrlReleases = UrlRepository + "/releases";
        public const string UrlDocumentation = UrlRepository + "/blob/master/HuherkoRemote.Documentation/index.rst";
        public const string UrlLicense = UrlRepository + "/blob/master/COPYING.txt";
        public const string UrlChangelog = UrlRepository + "/blob/master/CHANGELOG.md";
        public const string UrlCredits = UrlRepository + "/blob/master/CREDITS.md";

        /// <summary>The commit this program was built from. licenses\Licenses.targets writes it into the assembly.</summary>
        public static readonly string SourceCommit = Assembly.GetExecutingAssembly()
            .GetCustomAttributes<AssemblyMetadataAttribute>().First(metadata => metadata.Key == "SourceCommit").Value!;
        public static readonly string UrlSource = $"{UrlRepository}/tree/{SourceCommit}";

        // Of mRemoteNG, the project this application is based on. The menu names it next to these.
        public const string UrlDonate = "https://mremoteng.org/contribute";
        public const string UrlForum = "https://github.com/orgs/mRemoteNG/discussions";
        public const string UrlChat = "https://app.element.io/#/room/#mremoteng:matrix.org";
        public const string UrlCommunity = "https://www.reddit.com/r/mRemoteNG";
        /// <summary>"1.0.0" in a release, "1.0.0-dev.123" in a development build</summary>
        public static readonly string ApplicationVersion = Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
        public static readonly string? ProductName = Application.ProductName;
        public static readonly string? Copyright = (Attribute.GetCustomAttribute(Assembly.GetExecutingAssembly(), typeof(AssemblyCopyrightAttribute), false) as AssemblyCopyrightAttribute)?.Copyright;
        public static readonly string? HomePath = Path.GetDirectoryName(Assembly.GetEntryAssembly()?.Location);

        //public static string ReportingFilePath = "";
        private static readonly string puttyPath = HomePath + "\\PuTTYNG.exe";

        public static string UserAgent
        {
            get
            {
                List<string> details =
                [
                    "compatible",
                    OSVersion.Platform == PlatformID.Win32NT
                        ? $"Windows NT {OSVersion.Version.Major}.{OSVersion.Version.Minor}"
                        : OSVersion.VersionString
                ];
                if (Is64BitProcess)
                {
                    details.Add("WOW64");
                }

                details.Add(Thread.CurrentThread.CurrentUICulture.Name);
                details.Add($".NET CLR {Environment.Version}");
                string detailsString = string.Join("; ", [.. details]);

                return $"Mozilla/5.0 ({detailsString}) {ProductName?.Replace(' ', '-')}/{ApplicationVersion}";
            }
        }

        public static string PuttyPath => puttyPath;

        /// <summary>The version with the number of the build, as the update files name it</summary>
        public static Version? GetApplicationVersion() => typeof(GeneralAppInfo).Assembly.GetName().Version;
    }
}