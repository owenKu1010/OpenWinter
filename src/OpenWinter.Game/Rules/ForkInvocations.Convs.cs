using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 662 for the native invocations (the user 12-07: "PRC 介面還沒換成原生的都換"): PRC8's invocation conversations that the
/// engine does instead while INVOCATIONS plays the new version. inv_invokeconv (learning and exchanging invocations) opens the
/// level-up's own learning step (as the book's "Learn…" does, spell-relearn-offer); inv_imbueitemcon (Imbue Item) is the crafting
/// window's (request 625, fork_craftskill), so the player is told so. With the system off PRC8's conversations open as always.
/// </summary>
public static class ForkInvocationsConvs
{
    public const string Learn = "inv_invokeconv", Imbue = "inv_imbueitemcon";

    [ModuleInitializer]
    internal static void Register()
    {
        ForkPrcConvs.Register(ForkInvocations.System, Learn, OpenLearning);
        ForkPrcConvs.Register(ForkInvocations.System, Imbue, (w, pc) => Tell(w, pc,
            "Imbue Item is done in the crafting window: Use Magic Device stands in for a spell you lack."));
    }

    /// <summary>The level-up's learning step for the class owed invocations; nothing owed: a line saying so.</summary>
    public static void OpenLearning(World w, Creature pc)
    {
        int cls = SpellRelearn.OwedClass(w, pc);
        if (cls >= 0) w.Output?.Notify("spell-relearn-offer", pc, new { @class = cls }, pc);
        else Tell(w, pc, "No invocations to learn now. An invocation may be exchanged on the levels that teach a new one.");
    }

    static void Tell(World w, Creature pc, string text)
    {
        if (pc.IsPC) w.Output?.SendMessage(pc, text);
    }
}
