using OpenWinter.Game.Objects;

namespace OpenWinter.Game.AiDm;

/// <summary>
/// Carries the AI Dungeon Master's accepted actions out in the world. Narration and whispers go out as server
/// messages until the narrate notify (request 488) exists; an NPC speaks through the same path as SpeakString
/// (request 487). The other NPC, encounter and quest tools wait for the engine interfaces of requests 486–491 and
/// are refused by name until then, so nothing is half-done. <paramref name="note"/> hears what was done, for the
/// DM's own record of the scene.
/// </summary>
public sealed class AiDmWorldExecutor(World world, Func<IEnumerable<Creature>> players, string narrator = "城主", Action<Areas.Area?, string>? note = null) : IAiDmExecutor
{
    public string? Execute(AiDmTrigger trigger, AiDmToolCall call)
    {
        if (world.Output is not { } output) return "the world has no output";
        string Text(string name) => call.Args.GetProperty(name).GetString()!.Trim();
        switch (call.Name)
        {
            case "narrate":
            {
                // To the players in the area of the one the call is about; a call about nobody goes to everyone.
                var about = world.Get(trigger.Player) as Creature;
                var listeners = players().Where(p => about?.Area == null || p.Area == about.Area).ToList();
                if (listeners.Count == 0) return "no player to narrate to";
                foreach (var pc in listeners) output.SendMessage(pc, $"【{narrator}】{Text("text")}");
                note?.Invoke(listeners[0].Area, "You narrated: " + Text("text"));
                return null;
            }
            case "whisper_player":
            {
                if (!AiDmTools.TryId(call.Args, "player", out uint id) || world.Get(id) is not Creature pc || !players().Contains(pc)) return "no such player";
                output.SendMessage(pc, $"【{narrator}·私语】{Text("text")}");
                note?.Invoke(pc.Area, $"You told {pc.DisplayName(world.Resources.Talk)} privately: {Text("text")}");
                return null;
            }
            case "npc_say":
            {
                if (!AiDmTools.TryId(call.Args, "npc", out uint id) || world.Get(id) is not { } npc) return "no such object";
                int volume = call.Args.TryGetProperty("volume", out var v) ? v.GetString() switch { "whisper" => 1, "shout" => 2, _ => 0 } : 0;
                if (!DungeonMaster.DMActions.CanSay(npc, Text("text"), volume) || npc is Creature who && players().Contains(who)) return "that object cannot be made to speak";
                // The module's own characters keep their own words (the host's choice: scripted NPCs are not taken over).
                if (npc is Creature { Conversation.Length: > 0 }) return "this character has its own scripted dialogue";
                world.Speak(npc, Text("text"), volume);
                note?.Invoke(npc.Area, $"{npc.DisplayName(world.Resources.Talk)}: {Text("text")}");
                return null;
            }
            default:
                return $"'{call.Name}' is not available yet";
        }
    }
}
