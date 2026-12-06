using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;

namespace OpenWinter.Game.AiDm;

/// <summary>
/// The player's panel for the AI Dungeon Master: <c>aidm-panel</c> {action?: yes|no|undo|pause|resume, id?}. With no
/// action it only asks for the state. The answer is the notify <c>aidm-panel</c> (<see cref="AiDmSystem.PanelState"/>).
/// Speaking to the DM goes over the DM chat channel as always.
/// </summary>
public static class AiDmRequests
{
    [ClientRequest("aidm-panel")]
    static void Panel(Request r)
    {
        var dm = r.World.System<AiDmSystem>();
        string action = r.Str("action");
        if (action.Length > 0) dm.PanelAct(r.Player, action, r.Int("id"));
        r.World.Output?.Notify("aidm-panel", r.Player, dm.PanelState(r.Player), r.Player);
    }
}
