using System.Security;
using HuherkoRemote.Tools;

namespace HuherkoRemote.Security
{
    public interface IKeyProvider
    {
        Optional<SecureString> GetKey();
    }
}