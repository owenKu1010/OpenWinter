namespace OpenWinter.Game;

public sealed partial class World
{
    /// <summary>Request 493: the AI dungeon master's capability cards of this world, found the first time they are asked for.</summary>
    public Capabilities.AiDmCapabilities AiCapabilities => _aiCapabilities ??= new Capabilities.AiDmCapabilities(this, Capabilities.AiDmCapabilities.Discover(this));
    Capabilities.AiDmCapabilities? _aiCapabilities;
}
