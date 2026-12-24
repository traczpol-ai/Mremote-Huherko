using System;
using System.Runtime.Versioning;
using HuherkoRemote.Properties;

// ReSharper disable InconsistentNaming

namespace HuherkoRemote.App.Info
{
    [SupportedOSPlatform("windows")]
    public static class UpdateChannelInfo
    {
        public const string STABLE = "Stable";
        public const string PREVIEW = "Preview";
        public const string NIGHTLY = "Nightly";

        public const string STABLE_PORTABLE = "update-portable.txt";
        public const string PREVIEW_PORTABLE = "preview-update-portable.txt";
        public const string NIGHTLY_PORTABLE = "nightly-update-portable.txt";

        public const string STABLE_MSI = "update.txt";
        public const string PREVIEW_MSI = "preview-update.txt";
        public const string NIGHTLY_MSI = "nightly-update.txt";


        /// <summary>
        /// False unless UpdateAddress in HuherkoRemote.dll.config names a server of its own. Huherko Remote has
        /// none, and the one of mRemoteNG offers mRemoteNG builds, which would replace this application.
        /// </summary>
        public static bool IsUpdateSourceConfigured => IsAllowedSource(Properties.OptionsUpdatesPage.Default.UpdateAddress);

        internal static bool IsAllowedSource(string? address) =>
            Uri.TryCreate(address, UriKind.Absolute, out Uri? uri) && uri.Scheme == Uri.UriSchemeHttps && !IsOriginalProject(uri);

        /// <summary>Whether the address belongs to the mRemoteNG project: its website or its GitHub organization.</summary>
        internal static bool IsOriginalProject(Uri uri)
        {
            string host = uri.IdnHost.TrimEnd('.').ToLowerInvariant();
            return host is "mremoteng.org" or "mremoteng.github.io"
                   || host.EndsWith(".mremoteng.org", StringComparison.Ordinal)
                   || (host is "github.com" or "www.github.com" or "raw.githubusercontent.com" or "api.github.com"
                       && (uri.AbsolutePath + "/").Contains("/mremoteng/", StringComparison.OrdinalIgnoreCase));
        }

        public static Uri GetUpdateChannelInfo()
        {
            string channel = IsValidChannel(Properties.OptionsUpdatesPage.Default.UpdateChannel) ? Properties.OptionsUpdatesPage.Default.UpdateChannel : STABLE;
            return GetUpdateTxtUri(channel);
        }

        private static string GetChannelFileName(string channel)
        {
            return Runtime.IsPortableEdition
                ? GetChannelFileNamePortableEdition(channel)
                : GetChannelFileNameNormalEdition(channel);
        }

        private static string GetChannelFileNameNormalEdition(string channel)
        {
            switch (channel)
            {
                case STABLE:
                    return STABLE_MSI;
                case PREVIEW:
                    return PREVIEW_MSI;
                case NIGHTLY:
                    return NIGHTLY_MSI;
                default:
                    return STABLE_MSI;
            }
        }

        private static string GetChannelFileNamePortableEdition(string channel)
        {
            switch (channel)
            {
                case STABLE:
                    return STABLE_PORTABLE;
                case PREVIEW:
                    return PREVIEW_PORTABLE;
                case NIGHTLY:
                    return NIGHTLY_PORTABLE;
                default:
                    return STABLE_PORTABLE;
            }
        }

        private static Uri GetUpdateTxtUri(string channel)
        {
            return new Uri(new Uri(Properties.OptionsUpdatesPage.Default.UpdateAddress),
                           new Uri(GetChannelFileName(channel), UriKind.Relative));
        }

        private static bool IsValidChannel(string s)
        {
            return s.Equals(STABLE) || s.Equals(PREVIEW) || s.Equals(NIGHTLY);
        }
    }
}