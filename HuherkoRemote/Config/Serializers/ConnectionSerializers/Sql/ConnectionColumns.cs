using System;
using System.Data;
using System.Reflection;
using System.Runtime.Versioning;
using HuherkoRemote.Connection;
using HuherkoRemote.Credential.Personal;
using HuherkoRemote.Security;
using HuherkoRemote.Tools;

namespace HuherkoRemote.Config.Serializers.ConnectionSerializers.Sql
{
    /// <summary>
    /// The columns of tblCons that are written and read by the name of the property. A new property only has to be added here
    /// and to the tables. In a column that the current version added, NULL says that no version has saved a value yet: the
    /// connection then keeps the default.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static class ConnectionColumns
    {
        private const string InheritPrefix = "Inherit";

        /// <summary>Encrypted with the same key as the passwords.</summary>
        private const string Secret = nameof(ConnectionInfo.RDGatewayAccessToken);

        /// <summary>For the option of the clipboard in VNC connections. It stays NULL until there is a property for it.</summary>
        private const string Reserved = "VNCRedirectClipboard";

        private static readonly PropertyInfo[] Values = Properties(typeof(ConnectionInfo),
            nameof(ConnectionInfo.Color),
            nameof(ConnectionInfo.TabColor),
            nameof(ConnectionInfo.ConnectionFrameColor),
            nameof(ConnectionInfo.ExternalCredentialProvider),
            nameof(ConnectionInfo.UserViaAPI),
            nameof(ConnectionInfo.VaultOpenbaoMount),
            nameof(ConnectionInfo.VaultOpenbaoRole),
            nameof(ConnectionInfo.VaultOpenbaoSecretEngine),
            nameof(ConnectionInfo.ExternalAddressProvider),
            nameof(ConnectionInfo.EC2InstanceId),
            nameof(ConnectionInfo.EC2Region),
            nameof(ConnectionInfo.UseRedirectionServerName),
            nameof(ConnectionInfo.RDGatewayAccessToken),
            nameof(ConnectionInfo.RDGatewayExternalCredentialProvider),
            nameof(ConnectionInfo.RDGatewayUserViaAPI),
            nameof(ConnectionInfo.NetworkConnectionType),
            nameof(ConnectionInfo.EnvironmentTags),
            nameof(ConnectionInfo.UserFields));

        private static readonly PropertyInfo[] InheritanceFlags = Properties(typeof(ConnectionInfoInheritance),
            nameof(ConnectionInfoInheritance.Color),
            nameof(ConnectionInfoInheritance.TabColor),
            nameof(ConnectionInfoInheritance.ConnectionFrameColor),
            nameof(ConnectionInfoInheritance.ExternalCredentialProvider),
            nameof(ConnectionInfoInheritance.UserViaAPI),
            nameof(ConnectionInfoInheritance.UseRedirectionServerName),
            nameof(ConnectionInfoInheritance.RDGatewayAccessToken),
            nameof(ConnectionInfoInheritance.RDGatewayExternalCredentialProvider),
            nameof(ConnectionInfoInheritance.RDGatewayUserViaAPI),
            nameof(ConnectionInfoInheritance.NetworkConnectionType),
            nameof(ConnectionInfoInheritance.EnvironmentTags),
            nameof(ConnectionInfoInheritance.UserFields),
            nameof(ConnectionInfoInheritance.Favorite));

        /// <summary>Whether NULL can be read from the column.</summary>
        public static bool MayBeNull(string column) =>
            column is Reserved or InheritPrefix + Reserved or "PluginData"
            || (Array.Exists(Values, property => property.Name == column) && column is not (nameof(ConnectionInfo.UserViaAPI) or nameof(ConnectionInfo.EnvironmentTags)));

        /// <summary>Adds the columns that the table lacks, for a list that is not in a database yet.</summary>
        public static void AddTo(DataTable table)
        {
            foreach (PropertyInfo property in Values)
                Add(property.Name, property.PropertyType == typeof(bool) ? typeof(bool) : typeof(string));
            foreach (PropertyInfo property in InheritanceFlags)
                Add(InheritPrefix + property.Name, typeof(bool));
            // Not used yet. The data adapter needs every column of the database here.
            Add(Reserved, typeof(bool));
            Add(InheritPrefix + Reserved, typeof(bool));

            void Add(string name, Type type)
            {
                if (!table.Columns.Contains(name)) table.Columns.Add(name, type);
            }
        }

        /// <param name="encrypt">Gets the column and the value.</param>
        /// <param name="logins">What to write for the logins, see <see cref="SharedLogins.ToSave"/></param>
        public static void Write(ConnectionInfo connectionInfo, SharedLogins logins, DataRow row, SaveFilter saveFilter, Func<string, string, string> encrypt)
        {
            foreach (PropertyInfo property in Values)
            {
                object value = property.GetValue(connectionInfo);
                if (property.Name == Secret)
                    row[property.Name] = saveFilter.SavePassword ? encrypt(property.Name, logins.RDGatewayAccessToken ?? "") : "";
                else
                    row[property.Name] = value is bool ? value : value?.ToString() ?? "";
            }

            foreach (PropertyInfo property in InheritanceFlags)
                row[InheritPrefix + property.Name] = saveFilter.SaveInheritance && (bool)property.GetValue(connectionInfo.Inheritance);
        }

        /// <param name="decrypt">Gets the column and reads the value in it.</param>
        public static void Read(DataRow row, ConnectionInfo connectionInfo, Func<string, string> decrypt)
        {
            foreach (PropertyInfo property in Values)
            {
                if (!HasValue(property.Name)) continue;

                object stored = row[property.Name];
                if (property.PropertyType == typeof(bool))
                    property.SetValue(connectionInfo, MiscTools.GetBooleanValue(stored));
                else if (!property.PropertyType.IsEnum)
                    property.SetValue(connectionInfo, property.Name == Secret ? decrypt(property.Name) : (string)stored);
                // An empty value, or one of a later version, must not keep the whole list from being loaded.
                else if (Enum.TryParse(property.PropertyType, (string)stored, true, out object value) && Enum.IsDefined(property.PropertyType, value))
                    property.SetValue(connectionInfo, value);
            }

            foreach (PropertyInfo property in InheritanceFlags)
            {
                if (HasValue(InheritPrefix + property.Name))
                    property.SetValue(connectionInfo.Inheritance, MiscTools.GetBooleanValue(row[InheritPrefix + property.Name]));
            }

            // The columns are missing if the tables could not be upgraded.
            bool HasValue(string name) => row.Table.Columns.Contains(name) && !row.IsNull(name);
        }

        private static PropertyInfo[] Properties(Type type, params string[] names) =>
            Array.ConvertAll(names, name => type.GetProperty(name) ?? throw new MissingMemberException(type.Name, name));
    }
}
