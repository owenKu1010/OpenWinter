using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Narration to the players (request 488, <see cref="WorldNarration"/>).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>Narrate (push the target, the text, the style; pops how many players got it: the target a player's creature reaches that player, an area the players in it, the module or an invalid object every connected player).</summary>
    [NwnxFunc("OpenWinter", "Narrate")]
    static void Narrate(NwnxCall n)
    {
        int style = n.PopInt();
        string text = n.PopString();
        var target = n.PopObject();
        var scope = target switch
        {
            null or Module => NarrateScope.All,
            Creature c => NarrateScope.Of(c),
            Areas.Area a => NarrateScope.Of(a),
            _ => (NarrateScope?)null,
        };
        n.Push(scope is { } s ? n.World.Narrate(text, s, style) : 0);
    }
}
