using OpenWinter.Game.Objects;
using OpenWinter.Game.Society;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Say My Name and I Am There (Su, truenamer 20th, ToM p.201), native: another speaks the truenamer's nickname (no check, request
/// truename-call from the party list); the truenamer knows who and chooses whether to appear beside them, as by recall. A
/// dimensional anchor on the truenamer holds it. Replaces PRC8's true_saynam_conv, where the truenamer picked a party member.
/// </summary>
public static class ForkTruenameCall
{
    public const int Level = 20;

    /// <summary>Whether <paramref name="truenamer"/> may be called by <paramref name="caller"/> (party list field nameCall).</summary>
    public static bool CanCall(World w, Creature caller, Creature truenamer) =>
        caller != truenamer && ForkTruenames.On(w) && !truenamer.IsDestroyed && truenamer.Faction == caller.Faction
        && PrcKnownLearning.Level(w, truenamer, ForkTruenames.Truenamer) >= Level;

    /// <summary>The call: asks the truenamer (the common choice window) whether to go; false when it can't be made.</summary>
    public static bool Call(World w, Creature caller, Creature truenamer)
    {
        if (!CanCall(w, caller, truenamer) || caller.Area == null) return false;
        string who = caller.Name.Resolve(w.Resources.Talk);
        void Go()
        {
            if (caller.IsDestroyed || caller.Area == null || truenamer.IsDestroyed) return;
            if (ForkDimensionalAnchor.Has(truenamer) || truenamer.Locals.Ints.GetValueOrDefault("DimAnchor") != 0)
            {
                if (truenamer.IsPC) w.Output?.SendMessage(truenamer, "A dimensional anchor holds you: you can't answer the call.");
                return;
            }
            ActionQueues.Clear(w, truenamer);
            Scripting.Functions.CommandFunctions.JumpToPoint(w, truenamer, caller.Location);
        }
        if (!truenamer.HasPlayer) { Go(); return true; }
        return ForkPrompt.Choose(w, truenamer, $"{who} speaks your truename. Go to them?", ["Go", "Stay here"], i => { if (i == 0) Go(); });
    }
}
