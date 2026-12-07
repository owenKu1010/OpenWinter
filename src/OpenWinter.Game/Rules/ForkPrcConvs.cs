using System.Collections.Concurrent;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 662: PRC8's dynamic conversations (dyncov_base, the script named in the player's local DynConv_Script) taken over by
/// the engine. A line registers what to do instead (<see cref="Register"/>, once, for instance from a ModuleInitializer); while the
/// new version of its system is played (<see cref="ForkSystems.On"/>) the conversation is not opened and the function runs. With the
/// system off, PRC8's conversation opens as always.
/// Taken by the engine itself: psi_augment_conv for a character with a manifesting class of the new psionics, whose client
/// gets the notice <see cref="AugmentNotice"/> and shows the spellbook's augmentation.
/// </summary>
public static class ForkPrcConvs
{
    public const string AugmentNotice = "psi-augment-open", AugmentScript = "psi_augment_conv";

    static readonly ConcurrentDictionary<string, (string System, Action<World, Creature> Run, Func<World, Creature, bool>? When)> Taken =
        new(StringComparer.OrdinalIgnoreCase);

    static ForkPrcConvs()
    {
        Requests.ForkShiftRequests.Ready();   // request 659: its conversations
        Register(ForkSystems.Psionics, AugmentScript, (w, pc) => w.Output?.Notify(AugmentNotice, pc, new { }, pc),
            (w, pc) => pc.Classes.Any(c => ForkPsionics.IsManifester(w, c.Class)));
    }

    /// <summary><paramref name="when"/>: further says whose conversation is taken (null: everyone's).</summary>
    public static void Register(string system, string script, Action<World, Creature> run, Func<World, Creature, bool>? when = null) =>
        Taken[script] = (system, run, when);

    public static bool Unregister(string script) => Taken.TryRemove(script, out _);

    /// <summary>ConversationService, before it opens a conversation: true when the engine did it instead.</summary>
    public static bool Take(World w, Creature pc, string resref)
    {
        if (!resref.Equals(PrcRites.Base, StringComparison.OrdinalIgnoreCase)
            || pc.Locals.Strings.GetValueOrDefault(PrcRites.ScriptLocal) is not { Length: > 0 } script
            || !Taken.TryGetValue(script, out var entry) || !ForkSystems.On(w, entry.System)
            || entry.When != null && !entry.When(w, pc)) return false;
        // What PRC8's StartDynamicConversation left for the conversation that is not coming.
        pc.Locals.Strings.Remove(PrcRites.ScriptLocal);
        pc.Locals.Ints.Remove("DynConv_Stage");
        entry.Run(w, pc);
        return true;
    }
}
