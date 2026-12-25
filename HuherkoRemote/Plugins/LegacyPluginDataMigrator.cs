using HuherkoRemote.Connection;

namespace HuherkoRemote.Plugins;

internal static class LegacyPluginDataMigrator
{
    public const string AwsEnabledKey = "mRp.AWS.Enabled";
    public const string AwsInstanceIdKey = "mRp.AWS.EC2InstanceId";
    public const string AwsRegionKey = "mRp.AWS.EC2Region";

    public static void Migrate(ConnectionInfo connectionInfo)
    {
        bool hasAwsLegacyData = connectionInfo.ExternalAddressProvider == ExternalAddressProvider.AmazonWebServices ||
                                !string.IsNullOrWhiteSpace(connectionInfo.EC2InstanceId);

        if (!hasAwsLegacyData)
        {
            return;
        }

        // Moved already. A property without a value was emptied by the user and must not come back.
        if (connectionInfo.TryGetPluginProperty(AwsEnabledKey, out _))
        {
            return;
        }

        connectionInfo.SetPluginProperty(AwsEnabledKey, bool.TrueString);

        if (!string.IsNullOrWhiteSpace(connectionInfo.EC2InstanceId) &&
            !connectionInfo.TryGetPluginProperty(AwsInstanceIdKey, out _))
        {
            connectionInfo.SetPluginProperty(AwsInstanceIdKey, connectionInfo.EC2InstanceId);
        }

        if (!string.IsNullOrWhiteSpace(connectionInfo.EC2Region) &&
            !connectionInfo.TryGetPluginProperty(AwsRegionKey, out _))
        {
            connectionInfo.SetPluginProperty(AwsRegionKey, connectionInfo.EC2Region);
        }
    }
}
