// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Collections.Generic;
using System.DirectoryServices;
using System.Linq;
using System.Runtime.Versioning;

namespace HuherkoRemote.Tools
{
    /// <param name="Name">The name to show</param>
    /// <param name="Path">The ADSI path, such as LDAP://OU=Servers,DC=example,DC=com</param>
    internal sealed record DirectoryContainer(string Name, string Path);

    internal interface IDirectoryContainerReader
    {
        /// <param name="domain">A domain or domain controller. Empty for the domain of the signed-in user.</param>
        DirectoryContainer GetRoot(string domain);

        /// <summary>The containers directly below the one with this ADSI path, by name.</summary>
        IReadOnlyList<DirectoryContainer> GetChildren(string path);
    }

    /// <summary>Reads the parts of an Active Directory domain that can hold computers.</summary>
    [SupportedOSPlatform("windows")]
    internal sealed class ActiveDirectoryContainerReader : IDirectoryContainerReader
    {
        // Containers such as "Computers" are no organizational units. The ones for the system itself are left out.
        private const string ContainerFilter =
            "(|(objectClass=organizationalUnit)(&(objectClass=container)(!(showInAdvancedViewOnly=TRUE))))";

        public DirectoryContainer GetRoot(string domain)
        {
            string server = ServerPath(domain);
            using DirectoryEntry rootDse = new(server + "RootDSE");
            string distinguishedName = (string)rootDse.Properties["defaultNamingContext"].Value;
            return new DirectoryContainer(DomainName(distinguishedName), server + distinguishedName);
        }

        public IReadOnlyList<DirectoryContainer> GetChildren(string path)
        {
            using DirectoryEntry parent = new(path);
            // Without a page size, the server stops after 1000 entries.
            using DirectorySearcher searcher = new(parent, ContainerFilter, ["name"], SearchScope.OneLevel) { PageSize = 500 };
            using SearchResultCollection results = searcher.FindAll();
            return results.Cast<SearchResult>()
                .Select(result => new DirectoryContainer((string)result.Properties["name"][0], result.Path))
                .OrderBy(container => container.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        /// <summary>The start of an ADSI path. What was typed in can only name the server, not a part of the path.</summary>
        internal static string ServerPath(string domain)
        {
            domain = domain?.Trim();
            if (string.IsNullOrEmpty(domain))
                return "LDAP://";

            return domain.IndexOfAny(['/', '\\', ',', '=', '?', ' ']) < 0
                ? $"LDAP://{domain}/"
                : throw new ArgumentException($"'{domain}' is not the name of a domain.", nameof(domain));
        }

        /// <summary>Makes example.com out of DC=example,DC=com.</summary>
        internal static string DomainName(string distinguishedName) =>
            string.Join('.', distinguishedName.Split(',').Select(part => part[(part.IndexOf('=') + 1)..]));
    }
}
