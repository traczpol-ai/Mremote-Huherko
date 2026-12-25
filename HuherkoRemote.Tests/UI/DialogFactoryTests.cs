using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.UI;
using NUnit.Framework;

namespace HuherkoRemote.Tests.UI;

[Apartment(ApartmentState.STA)]
public class DialogFactoryTests
{
    // Otherwise the folder of the chosen file becomes the current directory of the program.
    [Test]
    public void ChoosingAConnectionsFileKeepsTheCurrentDirectory()
    {
        using OpenFileDialog open = DialogFactory.BuildLoadConnectionsDialog();
        using SaveFileDialog save = DialogFactory.ConnectionsSaveAsDialog();

        Assert.That(open.RestoreDirectory, Is.True);
        Assert.That(save.RestoreDirectory, Is.True);
    }
}
