using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using ExternalConnectors.AWS;
using HuherkoRemote.PluginContracts;

namespace HuherkoRemote.Plugins.AWS;

public sealed class AwsConnectionPlugin : IConnectionPropertyProviderPlugin, IConnectionAddressResolverPlugin
{
    private const string EnabledKey = "mRp.AWS.Enabled";
    private const string InstanceIdKey = "mRp.AWS.EC2InstanceId";
    private const string RegionKey = "mRp.AWS.EC2Region";

    /// <summary>AWS answers with one of these if the key is wrong, and also if the account did not enable the region.</summary>
    private static readonly HashSet<string> RefusedKeyErrors = ["AuthFailure", "OptInRequired", "UnrecognizedClientException", "InvalidClientTokenId"];

    public string Id => "mRp.AWS";

    public string DisplayName => "AWS";

    public Version Version { get; } = new(1, 0, 0);

    public Version MinimumHostVersion { get; } = new(1, 0, 0);

    // The list of the regions depends on the language and on the options, which can change.
    public IReadOnlyCollection<ConnectionPropertyDefinition> ConnectionProperties
    {
        get
        {
            (string, string, CultureInfo) current = (AwsRegions.Default, AwsRegions.WriteCustom(AwsRegions.Custom), CultureInfo.CurrentUICulture);
            if (_connectionProperties == null || _connectionPropertiesFor != current)
            {
                _connectionProperties = CreateConnectionProperties();
                _connectionPropertiesFor = current;
            }

            return _connectionProperties;
        }
    }

    private IPluginContext? _context;
    private IReadOnlyCollection<ConnectionPropertyDefinition>? _connectionProperties;
    private (string, string, CultureInfo) _connectionPropertiesFor;

    private IReadOnlyCollection<ConnectionPropertyDefinition> CreateConnectionProperties() =>
    [
        new ConnectionPropertyDefinition
        {
            Key = EnabledKey,
            Category = "AWS",
            DisplayName = "Enable AWS hostname lookup",
            Description = "Resolve the connection hostname from the configured AWS EC2 instance before connecting.",
            PropertyType = PluginPropertyType.Boolean,
        },
        new ConnectionPropertyDefinition
        {
            Key = InstanceIdKey,
            Category = "AWS",
            DisplayName = "EC2 instance ID",
            Description = "The EC2 instance ID used for hostname lookup.",
        },
        new ConnectionPropertyDefinition
        {
            Key = RegionKey,
            Category = "AWS",
            DisplayName = GetString("EC2Region", "EC2 region"),
            Description = GetString("Ec2RegionHelp", "The AWS region of the instance. If empty, the default region applies."),
            UnlistedChoiceText = AwsRegions.OtherText(GetString),
            Choices =
            [
                new PluginPropertyChoice("", Format("Ec2RegionDefault", "Default: {0}", AwsRegions.Describe(AwsRegions.Default, GetString))),
                .. AwsRegions.Known.Concat(AwsRegions.Custom).Select(region => new PluginPropertyChoice(region.Code, AwsRegions.Describe(region.Code, GetString))),
            ],
        },
    ];

    public void Initialize(IPluginContext context)
    {
        _context = context;
        _connectionProperties = null;
    }

    public bool CanResolve(IPluginConnection connection)
    {
        return !connection.IsContainer &&
               bool.TryParse(connection.GetPluginProperty(EnabledKey, bool.FalseString), out bool isEnabled) &&
               isEnabled &&
               !string.IsNullOrWhiteSpace(connection.GetPluginProperty(InstanceIdKey));
    }

    public async Task ResolveAsync(IPluginConnection connection, CancellationToken cancellationToken)
    {
        if (!CanResolve(connection))
        {
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();

        string instanceId = connection.GetPluginProperty(InstanceIdKey);
        string region = AwsRegions.Parse(connection.GetPluginProperty(RegionKey));
        if (region.Length == 0) region = AwsRegions.Default;

        InstanceInfo? instance = await FindInstanceAsync(instanceId, region).ConfigureAwait(true);
        if (instance == null)
        {
            _context?.Messages.Warning(Format("Ec2InstanceNotInRegion", "The instance {0} was not found in the region {1}.", instanceId, region));
        }
        else if (!string.IsNullOrWhiteSpace(instance.PublicIP))
        {
            connection.Hostname = instance.PublicIP;
        }
    }

    private async Task<InstanceInfo?> FindInstanceAsync(string instanceId, string region)
    {
        // Before the access key is asked for.
        if (!AwsRegions.IsCode(region))
            throw new ConnectionAddressException(Format("Ec2RegionInvalid", "\"{0}\" is not the code of an AWS region.", region));

        try
        {
            return await EC2FetchDataService.FindInstanceAsync(instanceId, region).ConfigureAwait(true);
        }
        catch (Ec2Exception ex) when (RefusedKeyErrors.Contains(ex.ErrorCode))
        {
            throw new ConnectionAddressException(Format("Ec2RegionRefused",
                "AWS did not accept the access key in the region {0}. The region may not be enabled for the account. AWS says: {1}", region, ex.Message), ex);
        }
        catch (HttpRequestException ex) when (ex.HttpRequestError == HttpRequestError.NameResolutionError)
        {
            throw new ConnectionAddressException(Format("Ec2RegionNoServer", "The EC2 server of the region {0} was not found.", region), ex);
        }
        // HttpClient reports the end of its time limit as a TaskCanceledException; a missing access key is an ArgumentException.
        catch (Exception ex) when (ex is Ec2Exception or HttpRequestException or TaskCanceledException or ArgumentException)
        {
            throw new ConnectionAddressException(Format("Ec2LookupFailed", "The address of the instance {0} could not be read from AWS: {1}", instanceId, ex.Message), ex);
        }
    }

    private string GetString(string resourceName, string fallback) => _context?.Resources.GetString(resourceName, fallback) ?? fallback;

    private string Format(string resourceName, string fallback, params object[] values) =>
        string.Format(CultureInfo.CurrentCulture, GetString(resourceName, fallback), values);
}
