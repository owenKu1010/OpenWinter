using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Fighting defensively (tabletop rules; SRD "Fighting Defensively as a Standard Action", "... as a Full-Round Action",
/// "Tumble"): while it is on, -4 on every attack, and a dodge bonus to AC in the rounds its owner attacks. It stays on until
/// turned off, so it needn't be declared every round. It replaces PRC8's (<see cref="ForkManeuvers.SpellFightingDefensively"/>)
/// where fork_maneuver.2da says so; an effect PRC8 left on a character from before goes when the stance is next used.
/// </summary>
public static class ForkStances
{
    public const string DefensiveLocal = "OW_FIGHT_DEFENSIVELY";
    public const int AttackPenalty = 4;

    /// <summary>+2; +3 with 5 ranks in Tumble, +5 with 25, and 1 more per 10 ranks beyond.</summary>
    public static int DefensiveBonus(int tumbleRanks) => tumbleRanks < 5 ? 2 : tumbleRanks < 25 ? 3 : 5 + (tumbleRanks - 25) / 10;

    /// <summary>Turned on (whether or not it has attacked lately).</summary>
    public static bool DefensiveOn(World w, Creature c) => ForkManeuvers.Replaces(w, ForkManeuvers.Kind.FightDefensively) && c.Locals.Ints.GetValueOrDefault(DefensiveLocal) != 0;

    /// <summary>On, and giving its bonus: it has attacked this round, and isn't in total defence, which can't be combined with it.</summary>
    public static bool DefensiveActive(World w, Creature c) =>
        DefensiveOn(w, c) && !ForkManeuvers.InTotalDefense(c) && w.System<CombatSystem>().AttackedThisRound(c);

    /// <summary>Turns it on or off. A leftover effect of PRC8's own counts as on.</summary>
    public static bool ToggleDefensive(World w, Creature c)
    {
        bool leftover = w.System<EffectSystem>().RemoveWhere(c, e => e.SpellId == ForkManeuvers.SpellFightingDefensively) > 0;
        bool on = !leftover && c.Locals.Ints.GetValueOrDefault(DefensiveLocal) == 0;
        if (on) c.Locals.Ints[DefensiveLocal] = 1;
        else c.Locals.Ints.Remove(DefensiveLocal);
        c.Locals.Touch(DefensiveLocal);
        w.MarkChanged(c);
        ForkManeuvers.Tell(w, c, on ? "Fighting defensively: on" : "Fighting defensively: off");
        return on;
    }

    /// <summary>
    /// fork_defend.2da (Class, MinLevel): classes that add their level to the dodge bonus of fighting defensively and of
    /// total defence (the Duelist's Elaborate Parry).
    /// </summary>
    public static int ClassBonus(World w, Creature c)
    {
        var t = w.Resources.TwoDA("fork_defend");
        int bonus = 0;
        for (int i = 0; i < t.RowCount; i++)
            if (CreatureRules.ClassLevel(c, t.GetInt(i, "Class", -1)) is var level && level > 0 && level >= t.GetInt(i, "MinLevel", 1)) bonus += level;
        return bonus;
    }

    public static int AttackModifier(World w, Creature c) => DefensiveOn(w, c) ? -AttackPenalty : 0;

    /// <summary>The dodge bonus against this attack: none to a target denied its Dexterity.</summary>
    public static int ArmorModifier(World w, AttackContext a) => a.Target is Creature t && !a.TargetDeniedDex && DefensiveActive(w, t)
        ? DefensiveBonus(CreatureRules.SkillRank(w, t, SkillIds.Tumble, baseOnly: true)) + ClassBonus(w, t) : 0;
}
