using System.Security;

namespace HuherkoRemote.Config.Serializers
{
    public interface ISecureDeserializer<in TIn, out TOut>
    {
        TOut Deserialize(TIn serializedData, SecureString key);
    }
}