using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Fatigue for scripts (request 178): the tabletop rules' own (<see cref="ForkFatigue"/>) in place of PRC8's effects.</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>
    /// Fatigue (push the creature, the level: 0 cures what a rest would, 1 tires it - fatigued, or exhausted when it is
    /// fatigued already - 2 exhausts it; pops the level it is at afterwards 0-2, -1 classic rules: nothing done,
    /// -2 not a creature, -3 it doesn't tire or is dead).
    /// </summary>
    [NwnxFunc("OpenWinter", "Fatigue")]
    static void Fatigue(NwnxCall n)
    {
        int level = n.PopInt();
        if (n.PopObject<Creature>() is not { } c) { n.Push(-2); return; }
        var w = n.World;
        if (!ForkRaceGaps.Tabletop(w)) { n.Push(-1); return; }
        if (level > 0 && (c.IsDead || ForkFatigue.Immune(c))) { n.Push(-3); return; }
        if (level <= 0) ForkFatigue.Cure(w, c);
        else if (level == 1) ForkFatigue.Tire(w, c);
        else ForkFatigue.Exhaust(w, c);
        n.Push(ForkFatigue.Level(w, c));
    }

    /// <summary>FatigueLevel (push the creature; pops 0 fresh, 1 fatigued, 2 exhausted, from whatever cause; -1 classic rules, -2 not a creature).</summary>
    [NwnxFunc("OpenWinter", "FatigueLevel")]
    static void FatigueLevel(NwnxCall n)
    {
        if (n.PopObject<Creature>() is not { } c) { n.Push(-2); return; }
        n.Push(ForkRaceGaps.Tabletop(n.World) ? ForkFatigue.Level(n.World, c) : -1);
    }
}
