// SPDX-License-Identifier: GPL-2.0-or-later
namespace ExternalConnectors.AWS;

/// <summary>The regions of AWS that are offered to choose from. The code of a newer one can be typed.</summary>
public static class AwsRegions
{
    /// <summary>The region of a connection without one, unless the options name another.</summary>
    public const string Fallback = "eu-central-1";

    private const string Separator = " \u2013 ";

    /// <summary>The codes and the names of the places as AWS writes them.</summary>
    public static IReadOnlyList<(string Code, string Place)> Known { get; } =
    [
        ("us-east-1", "US East (N. Virginia)"),
        ("us-east-2", "US East (Ohio)"),
        ("us-west-1", "US West (N. California)"),
        ("us-west-2", "US West (Oregon)"),
        ("ca-central-1", "Canada (Central)"),
        ("ca-west-1", "Canada West (Calgary)"),
        ("mx-central-1", "Mexico (Central)"),
        ("sa-east-1", "South America (São Paulo)"),
        ("sa-west-1", "South America (Chile)"),
        ("eu-central-1", "Europe (Frankfurt)"),
        ("eu-central-2", "Europe (Zurich)"),
        ("eu-west-1", "Europe (Ireland)"),
        ("eu-west-2", "Europe (London)"),
        ("eu-west-3", "Europe (Paris)"),
        ("eu-north-1", "Europe (Stockholm)"),
        ("eu-south-1", "Europe (Milan)"),
        ("eu-south-2", "Europe (Spain)"),
        ("il-central-1", "Israel (Tel Aviv)"),
        ("me-south-1", "Middle East (Bahrain)"),
        ("me-south-2", "Middle East (Saudi Arabia)"),
        ("me-central-1", "Middle East (UAE)"),
        ("af-south-1", "Africa (Cape Town)"),
        ("ap-east-1", "Asia Pacific (Hong Kong)"),
        ("ap-east-2", "Asia Pacific (Taipei)"),
        ("ap-south-1", "Asia Pacific (Mumbai)"),
        ("ap-south-2", "Asia Pacific (Hyderabad)"),
        ("ap-southeast-1", "Asia Pacific (Singapore)"),
        ("ap-southeast-2", "Asia Pacific (Sydney)"),
        ("ap-southeast-3", "Asia Pacific (Jakarta)"),
        ("ap-southeast-4", "Asia Pacific (Melbourne)"),
        ("ap-southeast-5", "Asia Pacific (Malaysia)"),
        ("ap-southeast-6", "Asia Pacific (New Zealand)"),
        ("ap-southeast-7", "Asia Pacific (Thailand)"),
        ("ap-northeast-1", "Asia Pacific (Tokyo)"),
        ("ap-northeast-2", "Asia Pacific (Seoul)"),
        ("ap-northeast-3", "Asia Pacific (Osaka)"),
        ("cn-north-1", "China (Beijing)"),
        ("cn-northwest-1", "China (Ningxia)"),
        ("us-gov-east-1", "AWS GovCloud (US-East)"),
        ("us-gov-west-1", "AWS GovCloud (US-West)"),
        ("eusc-de-east-1", "AWS European Sovereign Cloud (Germany)"),
    ];

    /// <summary>Reads the default region from the options. Set by the program, which has them.</summary>
    public static Func<string>? ConfiguredDefault { get; set; }

    public static string Default => Parse(ConfiguredDefault?.Invoke()) is { Length: > 0 } region ? region : Fallback;

    /// <summary>Whether a text can be the code of a region. The region does not have to exist.</summary>
    public static bool IsCode(string region) => Ec2Client.IsRegionName(region);

    /// <summary>The text for a region, such as "eu-central-1 – Europe (Frankfurt)", or only the code of an unknown one.</summary>
    /// <param name="translate">Gives the text of a resource, or the second argument if there is none.</param>
    public static string Describe(string region, Func<string, string, string> translate)
    {
        string? place = Known.FirstOrDefault(known => known.Code == region).Place;
        return place == null ? region : region + Separator + translate("AwsRegion_" + region.Replace('-', '_'), place);
    }

    /// <summary>The code in a text that was typed or made by <see cref="Describe"/>.</summary>
    public static string Parse(string? text) => (text ?? "").Split(Separator)[0].Trim().ToLowerInvariant();
}
