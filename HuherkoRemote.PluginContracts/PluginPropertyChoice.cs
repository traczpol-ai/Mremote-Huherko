namespace HuherkoRemote.PluginContracts;

/// <summary>A value offered for a property of a connection.</summary>
/// <param name="Value">What is stored.</param>
/// <param name="Text">What the user sees instead of it.</param>
public sealed record PluginPropertyChoice(string Value, string Text);
