namespace HuherkoRemote.PluginContracts;

public sealed class ConnectionPropertyDefinition
{
    public required string Key { get; init; }

    public required string Category { get; init; }

    public required string DisplayName { get; init; }

    public string Description { get; init; } = string.Empty;

    public PluginPropertyType PropertyType { get; init; } = PluginPropertyType.String;

    public string DefaultValue { get; init; } = string.Empty;

    /// <summary>
    /// If it is not empty, the user chooses one of these values and cannot type another one. A value that is stored in
    /// a connection but not listed is kept and offered for that connection.
    /// </summary>
    public IReadOnlyList<PluginPropertyChoice> Choices { get; init; } = [];

    /// <summary>What the user sees for a stored value that is not one of <see cref="Choices"/>, with {0} for the value.</summary>
    public string UnlistedChoiceText { get; init; } = "{0}";

    public IReadOnlyCollection<string> SupportedProtocols { get; init; } = [];
}
