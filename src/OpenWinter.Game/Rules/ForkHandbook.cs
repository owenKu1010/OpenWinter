using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 679: a card of the adventurer's handbook that runs its own script in place of PRC8's options dialog. The cards
/// are the rows of <c>fork_handbook.2da</c> (Label, Card = the option's value in prc_switchesc, Script); the client sends
/// "handbook-card" {card}, only the registered script runs (OBJECT_SELF the player's character), and the conditions are
/// the script's to check. "rules-info" lists the registered cards in <c>handbookCards</c>.
/// </summary>
public static class ForkHandbook
{
    public const string Table = "fork_handbook";

    static IEnumerable<(int Card, string Script)> Rows(World w)
    {
        if (w.Resources.TwoDA(Table) is not { RowCount: > 0 } t) yield break;
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "Card", -1) is var card and >= 0 && t.Get(i, "Script") is { Length: > 0 } script && script != "****")
                yield return (card, script.ToLowerInvariant());
    }

    public static int[] Cards(World w) => Rows(w).Select(r => r.Card).Distinct().Order().ToArray();

    /// <summary>Runs the card's script as <paramref name="pc"/>, closing an open handbook first. False for a card with no row.</summary>
    public static bool Use(World w, Creature pc, int card)
    {
        var script = Rows(w).FirstOrDefault(r => r.Card == card).Script;
        if (script == null) return false;
        if (w.Systems.OfType<Conversations.ConversationService>().FirstOrDefault() is { } convo) PrcRites.CloseHandbook(convo, pc);
        w.Scripts?.Run(script, pc.Id);
        return true;
    }

    [ClientRequest("handbook-card")]
    static void Card(Request r)
    {
        if (r.Player is { HasPlayer: true } pc) Use(r.World, pc, r.Int("card", -1));
    }
}
