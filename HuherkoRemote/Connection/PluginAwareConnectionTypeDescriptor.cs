using System.Collections.Generic;
using System.ComponentModel;
using HuherkoRemote.Credential.Personal;
using HuherkoRemote.Plugins;

namespace HuherkoRemote.Connection;

internal sealed class PluginAwareConnectionTypeDescriptor(ICustomTypeDescriptor parent, ConnectionInfo connectionInfo)
    : CustomTypeDescriptor(parent)
{
    private readonly ConnectionInfo _connectionInfo = connectionInfo;

    public override PropertyDescriptorCollection GetProperties()
    {
        return GetProperties([]);
    }

    public override PropertyDescriptorCollection GetProperties(System.Attribute[] attributes)
    {
        List<PropertyDescriptor> descriptors = [];
        foreach (PropertyDescriptor descriptor in base.GetProperties(attributes))
        {
            descriptors.Add(PersonalLogins.IsLocked(_connectionInfo, descriptor.Name) ? new LockedPropertyDescriptor(descriptor) : descriptor);
        }

        foreach (var definition in App.Runtime.PluginService.GetConnectionPropertyDefinitions(_connectionInfo))
        {
            descriptors.Add(new PluginConnectionPropertyDescriptor(definition));
        }

        return new PropertyDescriptorCollection([.. descriptors], true);
    }
}
