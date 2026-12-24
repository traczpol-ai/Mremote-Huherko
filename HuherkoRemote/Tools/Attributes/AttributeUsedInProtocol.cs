using System;
using HuherkoRemote.Connection.Protocol;

namespace HuherkoRemote.Tools.Attributes
{
    [AttributeUsage(AttributeTargets.Property)]
    public class AttributeUsedInProtocol(params ProtocolType[] supportedProtocolTypes) : Attribute
    {
        public ProtocolType[] SupportedProtocolTypes { get; } = supportedProtocolTypes;
    }
}
