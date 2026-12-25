using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HuherkoRemote.Connection;
using NUnit.Framework;

namespace HuherkoRemote.Tests.TestHelpers;

/// <summary>Connections with a value of their own in everything that is saved, found by reflection.</summary>
internal static class ConnectionInfoSamples
{
    /// <summary>Whether a connection is a favorite is kept on the computer of the user and not in the shared list.</summary>
    private const string KeptLocally = nameof(ConnectionInfo.Favorite);

    /// <summary>The value of a property that may be saved. PluginProperties cannot be set and is checked apart.</summary>
    public static IEnumerable<PropertyInfo> Properties { get; } = new ConnectionInfo().GetSerializableProperties()
        .Where(property => property.GetSetMethod() != null && property.Name != KeptLocally).ToList();

    public static IEnumerable<PropertyInfo> InheritanceFlags { get; } = typeof(ConnectionInfoInheritance).GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(property => property.PropertyType == typeof(bool) && property.GetSetMethod() != null
                           && property.Name != nameof(ConnectionInfoInheritance.EverythingInherited)).ToList(); // which sets all others

    /// <param name="text">The start of each text.</param>
    public static ConnectionInfo WithEveryProperty(string text)
    {
        ConnectionInfo connection = new() { Name = text, Hostname = "host.example" };
        connection.Inheritance.TurnOffInheritanceCompletely();
        foreach (PropertyInfo property in Properties)
        {
            object value = property.GetValue(connection);
            object other = property.PropertyType switch
            {
                { IsEnum: true } type => Enum.GetValues(type).Cast<object>().Last(candidate => !candidate.Equals(value)),
                { } type when type == typeof(bool) => !(bool)value,
                { } type when type == typeof(int) => (int)value + 1,
                { } type when type == typeof(string) => $"{text[..Math.Min(5, text.Length)]} {property.Name[..Math.Min(20, property.Name.Length)]}",
                _ => throw new NotSupportedException($"No sample for {property.Name}")
            };
            property.SetValue(connection, other);
            Assert.That(property.GetValue(connection), Is.Not.EqualTo(value), property.Name);
        }

        connection.SetPluginProperty("mRp.Sample.Key", text);
        return connection;
    }

    public static ConnectionInfo WithEveryInheritance()
    {
        ConnectionInfo connection = new() { Name = "inheriting", Hostname = "host.example" };
        foreach (PropertyInfo property in InheritanceFlags) property.SetValue(connection.Inheritance, true);
        return connection;
    }

    public static void AssertSameProperties(ConnectionInfo expected, ConnectionInfo actual)
    {
        foreach (PropertyInfo property in Properties)
            Assert.That(property.GetValue(actual) ?? "", Is.EqualTo(property.GetValue(expected) ?? ""), property.Name);
        foreach ((string key, string value) in expected.PluginProperties)
            Assert.That(actual.PluginProperties.GetValueOrDefault(key), Is.EqualTo(value), key);
    }

    public static void AssertSameInheritance(ConnectionInfo expected, ConnectionInfo actual)
    {
        foreach (PropertyInfo property in InheritanceFlags)
            Assert.That(property.GetValue(actual.Inheritance), Is.EqualTo(property.GetValue(expected.Inheritance)), $"Inherit {property.Name}");
    }
}
