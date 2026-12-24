using System.Text;

namespace HuherkoRemote.Connection.Protocol.RDP
{
    public class AzureLoadBalanceInfoEncoder
    {
        /// <summary>
        /// The RDP control reads this setting as bytes, although it takes a string: every character of the string
        /// carries two bytes. The bytes are the setting in UTF-8 and end with a line break. A space before the
        /// line break makes their number even, so that none is lost.
        /// </summary>
        public string Encode(string loadBalanceInfo)
        {
            if (Encoding.UTF8.GetByteCount(loadBalanceInfo) % 2 != 0)
                loadBalanceInfo += ' ';

            return Encoding.Unicode.GetString(Encoding.UTF8.GetBytes(loadBalanceInfo + "\r\n"));
        }
    }
}