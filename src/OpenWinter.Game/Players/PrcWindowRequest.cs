using OpenWinter.Game.Requests;

namespace OpenWinter.Game.Players;

/// <summary>
/// Request 618: the client asks for one of PRC's windows that only PRC's own spell book opened (request "prc-window" {name}). The
/// server runs the window's script with the player as OBJECT_SELF; only the names of <see cref="Windows"/> are known, no script name
/// from the client is ever run. runescar: prc_nui_rb_view (the rune scribe's inscribing window; PRC_RuneScribe_ActiveSession is
/// cleared first, as prc_nui_sb_event does when it comes from the spell book); binder: prc_nui_bnd_open (the binder's pacts window).
/// The scripts check class and feats themselves and only say something in the chat when the player isn't entitled.
/// </summary>
public static class PrcWindowRequest
{
    public static readonly IReadOnlyDictionary<string, string> Windows = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["runescar"] = "prc_nui_rb_view",
        ["binder"] = "prc_nui_bnd_open",
    };

    public const string RuneScribeSession = "PRC_RuneScribe_ActiveSession";

    [ClientRequest("prc-window")]
    static void Open(Request r)
    {
        if (!Windows.TryGetValue(r.Str("name"), out string? script) || r.World.Scripts == null || r.Player.IsDead) return;
        if (script == "prc_nui_rb_view") r.Player.Locals.Ints.Remove(RuneScribeSession);
        r.World.Scripts.Run(script, r.Player.Id);
    }
}
