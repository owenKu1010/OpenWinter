using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;

namespace OpenWinter.Game.Players;

/// <summary>
/// Request 595: tells a player's client when PRC's scripts are waiting for what the player types in the chat (prc_inc_chat's
/// AddChatEventHook sets the creature's integer prc_chat_hook and string prc_chat_script, and clears them when the time is up or
/// the answer came), so the client can show an input box. A "chat-prompt" notify { script, seconds } when the hook turns on
/// (or its script changes): <c>seconds</c> is the answering time the optional table fork_chatprompt.2da (Script, Seconds) gives
/// that script, else absent (PRC's hook doesn't tell it; the client counts down from the moment the notice arrives);
/// { done: true } when it turns off. The answer goes out as ordinary chat, which the script reads as before. The request
/// "chat-prompt-cancel" drops the hook (both locals) without an answer. Checked about twice a second; nothing without an output.
/// </summary>
public sealed class ChatPromptFeed : IWorldSystem
{
    const float Interval = 0.5f;
    public const string Notice = "chat-prompt", Hook = "prc_chat_hook", ScriptLocal = "prc_chat_script", Table = "fork_chatprompt";

    readonly World _world;
    readonly ConditionalWeakTable<Creature, Last> _last = new();
    float _timer;
    sealed class Last { public string Script = ""; }

    public ChatPromptFeed(World world) { _world = world; }

    public int Order => 100;

    /// <summary>The script the creature's chat hook waits to call, "" when there is no hook.</summary>
    public static string Waiting(Creature c) =>
        c.Locals.Ints.GetValueOrDefault(Hook) != 0 ? c.Locals.Strings.GetValueOrDefault(ScriptLocal, "") is { Length: > 0 } s ? s : "?" : "";

    /// <summary>The seconds the answer may take, from the table: 0 when it isn't there.</summary>
    public static int Seconds(World w, string script)
    {
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
            if (t.Get(r, "Script").Trim().Equals(script, StringComparison.OrdinalIgnoreCase)) return Math.Max(0, t.GetInt(r, "Seconds", 0));
        return 0;
    }

    public void Step(float dt)
    {
        _timer -= dt;
        if (_timer > 0 || _world.Output == null) return;
        _timer = Interval;
        foreach (var pc in _world.ConnectedPCs.ToList())
        {
            string now = Waiting(pc);
            var last = _last.GetOrCreateValue(pc);
            if (now == last.Script) continue;
            last.Script = now;
            if (now.Length == 0) _world.Output.Notify(Notice, pc, new { done = true }, pc);
            else if (Seconds(_world, now) is > 0 and var seconds) _world.Output.Notify(Notice, pc, new { script = now, seconds, done = false }, pc);
            else _world.Output.Notify(Notice, pc, new { script = now, done = false }, pc);
        }
    }

    /// <summary>The player gave up the answer: the hook goes.</summary>
    [ClientRequest("chat-prompt-cancel")]
    static void Cancel(Request r)
    {
        if (r.Player.Locals.Ints.GetValueOrDefault(Hook) == 0) return;
        r.Player.Locals.Ints[Hook] = 0; r.Player.Locals.Touch(Hook);
        r.Player.Locals.Strings.Remove(ScriptLocal);
    }
}
