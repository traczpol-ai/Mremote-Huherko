using System.Security;
using HuherkoRemote.Security;

namespace HuherkoRemote.UI.Controls
{
    public partial class SecureTextBox : HuherkoTextBox
    {
        public SecureString SecString { get; private set; } = new SecureString();

        public SecureTextBox()
        {
            InitializeComponent();
            TextChanged += SecureTextBox_TextChanged;
        }

        private void SecureTextBox_TextChanged(object sender, System.EventArgs e)
        {
            SecString = Text.ConvertToSecureString();
        }
    }
}