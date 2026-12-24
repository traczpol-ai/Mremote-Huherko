using System.Security;

namespace HuherkoRemote.Config.Serializers
{
    public interface ISecureSerializer<in TIn, out TOut>
    {
        TOut Serialize(TIn model, SecureString key);
    }
}