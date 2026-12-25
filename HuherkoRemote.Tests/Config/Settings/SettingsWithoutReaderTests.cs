using System;
using System.Collections.Generic;
using System.Configuration;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using HuherkoRemote.Tests.TestHelpers;
using HuherkoRemote.UI.Forms;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Settings;

/// <summary>
/// Finds the settings that nothing reads: an option that the user can change without any effect. The code of
/// the program is searched for a call that reads the setting, apart from the pages of the options and the
/// policies, which only show and store it.
/// </summary>
public class SettingsWithoutReaderTests
{
    /// <summary>
    /// The ones known to have no reader, and why they stay. One that gets a reader may be removed from here,
    /// but does not have to be at once.
    /// </summary>
    private static readonly Dictionary<string, string> Known = new()
    {
        ["App.StartOnScreen"] = "never implemented",
        ["OptionsAdvancedPage.UVNCSCPort"] = "UltraVNC SingleClick is not supported; its control is hidden",
        ["OptionsBackupPage.AutoSaveEveryMinutes"] = "read from the wrong class at the start; the audit fixes it",
        ["OptionsConnectionsPage.AutoSaveEveryMinutes"] = "left over, the option is in OptionsBackupPage",
        ["OptionsBackupPage.BackupConnectionsOnExit"] = "the audit adds these backups",
        ["OptionsBackupPage.BackupConnectionsOnEdit"] = "the audit adds these backups",
        ["OptionsBackupPage.BackupConnectionsOnSave"] = "the audit adds these backups",
        ["OptionsBackupPage.SaveConsOnExit"] = "of earlier versions; the Connections page converts it",
        ["OptionsBackupPage.cbBackupEnableACL"] = "used by the Backup page itself",
        ["OptionsBackupPage.cbBackupTypeACL"] = "used by the Backup page itself",
        ["OptionsBackupPage.cbBackupFrequencyACL"] = "used by the Backup page itself",
        ["OptionsBackupPage.cbBackupNumberACL"] = "used by the Backup page itself",
        ["OptionsBackupPage.cbBackupNameFormatACL"] = "used by the Backup page itself",
        ["OptionsBackupPage.cbBackupLocationACL"] = "used by the Backup page itself",
        ["OptionsRbac.AdminRolePassword"] = "never implemented",
        ["OptionsStartupExitPage.SaveConnectionsOnExit"] = "of earlier versions, replaced by SaveConnectionsFrequency",
        ["OptionsTabsPanelsPage.AlwaysShowConnectionTabs"] = "never implemented; its control is hidden",
        ["OptionsTabsPanelsPage.OpenTabsRightOfSelected"] = "never implemented; its control is hidden",
        ["OptionsThemePage.ThemingActive"] = "themes are always on",
        ["OptionsUpdatesPage.CurrentUpdateChannelType"] = "left over",
        ["Settings.KeysNextTab"] = "never implemented",
        ["Settings.KeysPreviousTab"] = "never implemented",
        ["Settings.PromptUnlockCredReposOnStartup"] = "never implemented",
        ["Settings.PuttySavedSessionsName"] = "never implemented",
        ["Settings.StartupComponentsCheck"] = "left over",
        ["Settings.XULRunnerPath"] = "left over from the Gecko browser"
    };

    private static readonly string[] OnlyShowOrStore =
    [
        "HuherkoRemote.Properties", "HuherkoRemote.UI.Forms.OptionsPages", "HuherkoRemote.Config.Settings.Registry",
        "HuherkoRemote.Resources.Language" // the names of the texts are often those of the settings
    ];

    private static readonly Dictionary<int, OpCode> OpCodesByValue = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(field => (OpCode)field.GetValue(null)).ToDictionary(code => (int)(ushort)code.Value);

    [Test]
    public void EverySettingIsReadSomewhere()
    {
        (HashSet<string> readers, HashSet<string> texts) = SearchTheProgram();

        // Two well-known ones, so that a search that finds nothing at all does not look like a success.
        Assert.That(readers, Does.Contain("OptionsStartupExitPage.StartMinimized"));
        Assert.That(texts, Does.Contain("ConDefault"));

        List<string> withoutReader = [];
        foreach (Type type in SettingsSnapshot.SettingsClasses)
        {
            foreach (PropertyInfo property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
                if (!property.IsDefined(typeof(SettingAttribute), true) || IsReadByItsName(property.Name, texts)) continue;
                if (!readers.Contains($"{type.Name}.{property.Name}")) withoutReader.Add($"{type.Name}.{property.Name}");
            }
        }

        Assert.That(withoutReader.Except(Known.Keys), Is.Empty, "these settings can be changed, but nothing reads them");
    }

    // The defaults of new connections are read in one go, by a prefix and the name of the property.
    private static bool IsReadByItsName(string name, HashSet<string> texts) =>
        texts.Contains(name) || name.StartsWith("ConDefault") || name.StartsWith("InhDefault");

    /// <returns>The settings whose getter is called, and all the texts in the code.</returns>
    private static (HashSet<string> Readers, HashSet<string> Texts) SearchTheProgram()
    {
        HashSet<string> readers = [];
        HashSet<string> texts = [];
        using FileStream file = File.OpenRead(typeof(FrmMain).Assembly.Location);
        using PEReader program = new(file);
        MetadataReader metadata = program.GetMetadataReader();

        foreach (MethodDefinitionHandle handle in metadata.MethodDefinitions)
        {
            MethodDefinition method = metadata.GetMethodDefinition(handle);
            if (method.RelativeVirtualAddress == 0 || OnlyShowOrStore.Contains(NamespaceOf(metadata, method.GetDeclaringType())))
                continue;

            foreach (int token in Tokens(program.GetMethodBody(method.RelativeVirtualAddress).GetILReader()))
            {
                Handle operand = MetadataTokens.Handle(token);
                if (operand.Kind == HandleKind.UserString)
                    texts.Add(metadata.GetUserString((UserStringHandle)operand));
                else if (operand.Kind == HandleKind.MethodDefinition)
                    AddGetter(metadata, metadata.GetMethodDefinition((MethodDefinitionHandle)operand), readers);
            }
        }

        return (readers, texts);
    }

    private static void AddGetter(MetadataReader metadata, MethodDefinition method, HashSet<string> readers)
    {
        string name = metadata.GetString(method.Name);
        if (name.StartsWith("get_") && NamespaceOf(metadata, method.GetDeclaringType()) == "HuherkoRemote.Properties")
            readers.Add($"{metadata.GetString(metadata.GetTypeDefinition(method.GetDeclaringType()).Name)}.{name[4..]}");
    }

    // A nested type, such as the one the compiler makes for a lambda, has no namespace of its own.
    private static string NamespaceOf(MetadataReader metadata, TypeDefinitionHandle handle)
    {
        TypeDefinition type = metadata.GetTypeDefinition(handle);
        while (!type.GetDeclaringType().IsNil)
            type = metadata.GetTypeDefinition(type.GetDeclaringType());
        return metadata.GetString(type.Namespace);
    }

    /// <summary>The methods called and the texts loaded by a method.</summary>
    private static IEnumerable<int> Tokens(BlobReader code)
    {
        List<int> tokens = [];
        while (code.RemainingBytes > 0)
        {
            int value = code.ReadByte();
            if (value == 0xFE) value = 0xFE00 | code.ReadByte();

            switch (OpCodesByValue[value].OperandType)
            {
                case OperandType.InlineNone:
                    break;
                case OperandType.InlineMethod:
                case OperandType.InlineString:
                    tokens.Add(code.ReadInt32());
                    break;
                case OperandType.ShortInlineBrTarget:
                case OperandType.ShortInlineI:
                case OperandType.ShortInlineVar:
                    code.ReadByte();
                    break;
                case OperandType.InlineVar:
                    code.ReadInt16();
                    break;
                case OperandType.InlineI8:
                case OperandType.InlineR:
                    code.ReadInt64();
                    break;
                case OperandType.InlineSwitch:
                    int targets = code.ReadInt32();
                    code.Offset += targets * 4;
                    break;
                default:
                    code.ReadInt32();
                    break;
            }
        }

        return tokens;
    }
}
