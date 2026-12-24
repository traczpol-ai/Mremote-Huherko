using System;
using System.Linq;
using HuherkoRemote.Connection.Protocol;

namespace HuherkoRemote.Tools.Attributes
{
    public class AttributeUsedInAllProtocolsExcept(params ProtocolType[] exceptions) : AttributeUsedInProtocol(Enum
                .GetValues(typeof(ProtocolType))
                .Cast<ProtocolType>()
                .Except(exceptions)
                .ToArray())
    {
    }
}
