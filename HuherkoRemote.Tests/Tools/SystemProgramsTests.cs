using System.Collections.Generic;
using System.IO;
using HuherkoRemote.Tools;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Tools;

public class SystemProgramsTests
{
    private static IEnumerable<string> Programs() => [SystemPrograms.Notepad, SystemPrograms.Explorer, SystemPrograms.RunDll32];

    [TestCaseSource(nameof(Programs))]
    public void TheFullPathOfAnExistingProgramIsUsed(string program)
    {
        Assert.That(Path.IsPathFullyQualified(program), Is.True);
        Assert.That(program, Does.Exist);
    }
}
