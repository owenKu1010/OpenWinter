using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game;

/// <summary>Who a narration reaches (request 488): one player, the players of an area, or every connected player.</summary>
public readonly record struct NarrateScope(Creature? Player, Area? Area)
{
    public static readonly NarrateScope All = new(null, null);
    public static NarrateScope Of(Creature player) => new(player, null);
    public static NarrateScope Of(Area area) => new(null, area);
}

/// <summary>
/// Request 488: narration, a passage of story text from the dungeon master (an AI or a human) or a module script to the players. A <c>narrate</c> notify
/// {text, style, from} the client shows apart from chat (a banner), and the same text in the chat log as a server message.
/// </summary>
public static class WorldNarration
{
    /// <summary>Plain narration.</summary>
    public const int Normal = 0;
    /// <summary>A scene title.</summary>
    public const int SceneTitle = 1;
    /// <summary>The dungeon master's whisper: meant for the one player (or the few) it is sent to.</summary>
    public const int Whisper = 2;
    /// <summary>The name shown when the narrator gives none.</summary>
    public const string DefaultFrom = "城主";
    public const int MaxLength = 4000;

    /// <summary>Sends the narration; returns how many players got it. Text that is empty (after trimming) goes nowhere; a style outside 0–2 is plain.</summary>
    public static int Narrate(this World world, string text, NarrateScope scope, int style = Normal, string from = "")
    {
        text = text.Trim();
        if (text.Length == 0) return 0;
        if (text.Length > MaxLength) text = text[..MaxLength];
        if (style is < 0 or > 2) style = Normal;
        if (from.Trim().Length == 0) from = DefaultFrom;
        var heard = scope.Player != null ? (scope.Player.HasPlayer ? new List<Creature> { scope.Player } : new())
            : scope.Area != null ? scope.Area.Objects.OfType<Creature>().Where(c => c.HasPlayer).ToList()
            : world.ConnectedPCs.Where(c => c.HasPlayer).ToList();
        var data = new { text, style, from };
        foreach (var pc in heard)
        {
            world.Output?.Notify("narrate", pc, data, pc);
            world.Output?.SendMessage(pc, text);
        }
        return heard.Count;
    }
}
