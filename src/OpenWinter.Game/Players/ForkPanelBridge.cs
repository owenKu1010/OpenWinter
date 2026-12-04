using System.Text.Json;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;

namespace OpenWinter.Game.Players;

/// <summary>
/// The panel bridge (request 346, a way for a client panel to use rules a script holds, such as the PRC8 classes'
/// windows). The client sends "panel-call" {panel, op, args}; the module's script named by the module local string
/// <see cref="ScriptLocal"/> runs with the player's creature as OBJECT_SELF, which carries the creature locals strings
/// <see cref="PanelLocal"/> (the panel), <see cref="OpLocal"/> (the operation) and <see cref="ArgsLocal"/> (the arguments as
/// JSON text). The script puts its answer, JSON text, in <see cref="ReplyLocal"/>; the engine answers the player with a
/// "panel-reply" notify {panel, op, data} (data the parsed JSON, or the text itself when it isn't JSON) and clears the
/// locals. A script may also push a panel at any time with <see cref="Reply"/> (OW_PanelNotify). No script or no variable:
/// the call is dropped.
/// </summary>
public static class ForkPanelBridge
{
    public const string ScriptLocal = "OW_PANEL_SCRIPT";
    public const string PanelLocal = "OW_PANEL", OpLocal = "OW_PANEL_OP", ArgsLocal = "OW_PANEL_ARGS", ReplyLocal = "OW_PANEL_REPLY";
    public const int MaxArgs = 8192;

    [ClientRequest("panel-call")]
    static void Call(Request r)
    {
        var w = r.World;
        string panel = r.Str("panel"), op = r.Str("op");
        if (panel.Length == 0 || w.Scripts == null || w.Module.Locals.Strings.GetValueOrDefault(ScriptLocal) is not { Length: > 0 } script) return;
        string args = r.Element("args") is { } a ? (a.ValueKind == JsonValueKind.String ? a.GetString() ?? "" : a.GetRawText()) : "";
        if (args.Length > MaxArgs) return;
        var s = r.Player.Locals.Strings;
        s[PanelLocal] = panel; s[OpLocal] = op; s[ArgsLocal] = args; s.Remove(ReplyLocal);
        try { w.Scripts.Run(script, r.Player.Id); }
        finally
        {
            string reply = s.GetValueOrDefault(ReplyLocal) ?? "";
            s.Remove(PanelLocal); s.Remove(OpLocal); s.Remove(ArgsLocal); s.Remove(ReplyLocal);
            if (reply.Length > 0) Reply(w, r.Player, panel, op, reply);
        }
    }

    /// <summary>Sends a "panel-reply" to a player: <paramref name="data"/> as JSON when it parses, else as text.</summary>
    public static void Reply(World w, Creature player, string panel, string op, string data)
    {
        object body;
        try { body = JsonDocument.Parse(data).RootElement.Clone(); }
        catch (JsonException) { body = data; }
        w.Output?.Notify("panel-reply", player, new { panel, op, data = body }, player);
    }
}
