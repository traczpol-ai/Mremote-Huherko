using HuherkoRemote.Resources.Language;
using HuherkoRemote.Tools;

namespace HuherkoRemote.Connection
{
    public enum ExternalAddressProvider
    {
        [LocalizedAttributes.LocalizedDescription(nameof(Language.EAPNone))]
        None = 0,

        [LocalizedAttributes.LocalizedDescription(nameof(Language.EAPAmazonWebServices))]
        AmazonWebServices = 1
    }
}
