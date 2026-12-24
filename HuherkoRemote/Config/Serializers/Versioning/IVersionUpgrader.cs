using System;

namespace HuherkoRemote.Config.Serializers.Versioning
{
    public interface IVersionUpgrader
    {
        bool CanUpgrade(Version currentVersion);
        Version Upgrade();
    }
}