using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using HuherkoRemote.App;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Sql;
using HuherkoRemote.Connection;
using HuherkoRemote.Security;
using HuherkoRemote.Security.SymmetricEncryption;

namespace HuherkoRemote.Tests.TestHelpers;

/// <summary>
/// The tables that released versions of the original project made in SQL Server and MySQL, or told the user to make. The files
/// in Resources\OldSchemas are unchanged copies from its history: server, version of the program, version of the tables.
/// </summary>
internal static class OldSchema
{
    public static IEnumerable<string> Names(string server) => typeof(OldSchema).Assembly.GetManifestResourceNames()
        .Where(name => name.StartsWith("OldSchemas." + server, StringComparison.Ordinal))
        .Select(name => name["OldSchemas.".Length..^".sql".Length]).Order();

    /// <summary>Makes the tables with one connection, which has the domain FIRMA and redirects its drives.</summary>
    public static void Create(IDatabaseConnector connector, string name)
    {
        using StreamReader reader = new(typeof(OldSchema).Assembly.GetManifestResourceStream($"OldSchemas.{name}.sql")!);
        // One script has a GO behind the closing bracket of a table, which its users had to correct.
        foreach (string batch in Regex.Split(reader.ReadToEnd(), @"(?:^|(?<=\)))[ \t]*GO[ \t]*\r?$", RegexOptions.Multiline | RegexOptions.IgnoreCase))
            if (!string.IsNullOrWhiteSpace(batch)) Execute(connector, batch);

        LegacyRijndaelCryptographyProvider cryptography = new();
        string password = cryptography.Encrypt("made-up password", Runtime.EncryptionKey);
        DataRow defaults = new DataTableSerializer(new SaveFilter(), cryptography, Runtime.EncryptionKey).Serialize(new ConnectionInfo()).Rows[0];
        Dictionary<string, object> values = new(StringComparer.OrdinalIgnoreCase)
        {
            ["ConstantID"] = Guid.NewGuid().ToString(), ["ParentID"] = "0", ["Name"] = "old", ["Type"] = "Connection", ["PositionID"] = 1, ["Hostname"] = "host.example",
            ["DomainName"] = "FIRMA", ["Domain"] = "FIRMA", ["Password"] = password, ["RedirectDiskDrives"] = 1, ["RenderingEngine"] = "Gecko", ["LastChange"] = "20240102"
        };

        List<string> names = [], literals = [];
        foreach ((string column, bool isText) in Columns(connector))
        {
            if (column == "ID") continue;
            object value = values.GetValueOrDefault(column) ?? (column.StartsWith("Inherit", StringComparison.Ordinal) ? 0 : defaults.Table.Columns.Contains(column) ? defaults[column] : DBNull.Value);
            if (column == "RedirectDiskDrives" && isText) value = "Local";
            names.Add(connector is MySqlDatabaseConnector ? $"`{column}`" : $"[{column}]");
            literals.Add(value switch
            {
                bool flag => flag ? "1" : "0",
                string text => $"'{text.Replace("'", "''")}'",
                DBNull => isText ? "''" : "0",
                _ => value.ToString()
            });
        }

        Execute(connector, $"INSERT INTO tblCons ({string.Join(", ", names)}) VALUES ({string.Join(", ", literals)})");
        string version = name[(name.LastIndexOf('-') + 1)..];
        Execute(connector, $"INSERT INTO tblRoot (Name, Export, Protected, ConfVersion) VALUES ('Connections', 0, '{cryptography.Encrypt("ThisIsNotProtected", Runtime.EncryptionKey)}', '{version}')");
    }

    private static List<(string Name, bool IsText)> Columns(IDatabaseConnector connector)
    {
        using DbCommand command = connector.DbCommand("SELECT column_name, data_type FROM information_schema.columns WHERE table_name = 'tblCons' AND "
                                                      + (connector is MySqlDatabaseConnector ? "table_schema = DATABASE()" : "table_catalog = DB_NAME()"));
        using DbDataReader reader = command.ExecuteReader();
        List<(string, bool)> columns = [];
        while (reader.Read()) columns.Add((reader.GetString(0), reader.GetString(1).Contains("char") || reader.GetString(1).Contains("text")));
        return columns;
    }

    private static void Execute(IDatabaseConnector connector, string sql)
    {
        using DbCommand command = connector.DbCommand(sql);
        command.ExecuteNonQuery();
    }
}
