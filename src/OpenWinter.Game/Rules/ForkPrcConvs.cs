using System.Collections.Concurrent;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 662: PRC8's dynamic conversations (dyncov_base, the script named in the player's local DynConv_Script) taken over by
/// the engine. A line registers what to do instead (<see cref="Register"/>, once, for instance from a ModuleInitializer); while the
/// new version of its system is played (<see cref="ForkSystems.On"/>) the conversation is not opened and the function runs. With the
/// system off, PRC8's conversation opens as always.
/// </summary>
public static class ForkPrcConvs
{
    static readonly ConcurrentDictionary<string, (string System, Action<World, Creature> Run)> Taken = new(StringComparer.OrdinalIgnoreCase);

    public static void Register(string system, string script, Action<World, Creature> run) => Taken[script] = (system, run);

    public static bool Unregister(string script) => Taken.TryRemove(script, out _);

    /// <summary>ConversationService, before it opens a conversation: true when the engine did it instead.</summary>
    public static bool Take(World w, Creature pc, string resref)
    {
        if (!resref.Equals(PrcRites.Base, StringComparison.OrdinalIgnoreCase)
            || pc.Locals.Strings.GetValueOrDefault(PrcRites.ScriptLocal) is not { Length: > 0 } script
            || !Taken.TryGetValue(script, out var entry) || !ForkSystems.On(w, entry.System)) return false;
        // What PRC8's StartDynamicConversation left for the conversation that is not coming.
        pc.Locals.Strings.Remove(PrcRites.ScriptLocal);
        pc.Locals.Ints.Remove("DynConv_Stage");
        entry.Run(w, pc);
        return true;
    }
}
