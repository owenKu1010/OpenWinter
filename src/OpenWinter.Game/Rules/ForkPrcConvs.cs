using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 662: PRC8's dynamic conversations (dyncov_base, the script in the player's DynConv_Script) a system's own C# takes over.
/// While the system (a <see cref="ForkSystems"/> code) is on, <see cref="Conversations.ConversationService"/> does not open the
/// conversation and calls the registered function instead; with the system off PRC8's conversation opens as before.
/// </summary>
public static class ForkPrcConvs
{
    sealed record Entry(string System, Action<World, Creature> Open);
    static readonly Dictionary<string, Entry> Entries = new(StringComparer.OrdinalIgnoreCase);
    static readonly object Lock = new();

    /// <summary>Takes over the dynamic conversation of <paramref name="script"/>; a later registration replaces the earlier.</summary>
    public static void Register(string system, string script, Action<World, Creature> open)
    {
        lock (Lock) Entries[script] = new Entry(system, open);
    }

    public static void Unregister(string script)
    {
        lock (Lock) Entries.Remove(script);
    }

    /// <summary>True when the conversation about to open was taken over (the function has been called).</summary>
    public static bool Intercept(World w, Creature pc)
    {
        if (pc.Locals.Strings.GetValueOrDefault(PrcRites.ScriptLocal) is not { Length: > 0 } script) return false;
        Entry? e;
        lock (Lock) Entries.TryGetValue(script, out e);
        if (e == null || !ForkSystems.On(w, e.System)) return false;
        pc.Locals.Strings.Remove(PrcRites.ScriptLocal);   // PRC8 then holds no conversation open
        e.Open(w, pc);
        return true;
    }
}
