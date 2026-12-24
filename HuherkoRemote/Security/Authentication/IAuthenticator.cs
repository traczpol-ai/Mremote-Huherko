using System.Security;

namespace HuherkoRemote.Security.Authentication
{
    public interface IAuthenticator
    {
        bool Authenticate(SecureString password);
    }
}