using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The Baelnorn (classes.2da 519, the PRC 3.5 prestige class). Under tabletop rules it goes as the lich template class
/// of Savage Progressions does: its levels give no Hit Die, its natural armor stands in for a lower one, fortification
/// grows with it, a full Baelnorn's Hit Dice become d12 and a level past the first needs its phylactery stage built.
/// The natural armor goes for both rule sets. The rest of the class is in its scripts.
/// </summary>
public static class BaelnornRules
{
    public const int Class = 519;
    /// <summary>Creature local: the stages of the phylactery built (0–3), set by the class's script.</summary>
    public const string PhylacteryLocal = "ZH_BN_PHYL";

    static int Level(Creature c) => CreatureRules.ClassLevel(c, Class);

    static bool Tabletop(World w) => ForkRaceGaps.Tabletop(w);

    /// <summary>Natural armor: the creature's own, or the class's +2 to +5, whichever is higher.</summary>
    public static int NaturalArmor(Creature c, int own) => Level(c) is > 0 and var level ? Math.Max(own, Math.Min(level, 4) + 1) : own;

    /// <summary>Whether a level of this class gives no Hit Die (tabletop rules): no hit points, skill points or feat.</summary>
    public static bool EmptyLevel(World w, int cls) => cls == Class && Tabletop(w);

    /// <summary>The Hit Dice the class's levels don't give.</summary>
    public static int EmptyDice(World w, Creature c) => Tabletop(w) ? Level(c) : 0;

    /// <summary>A full Baelnorn's Hit Dice are d12: what each die of the other classes is short of that on average.</summary>
    public static int HitPoints(World w, Creature c)
    {
        if (!Tabletop(w) || Level(c) < 4) return 0;
        var classes = w.Resources.TwoDA("classes");
        int total = 0;
        foreach (var cc in c.Classes)
            if (cc.Class != Class && !ForkMonsterClass.IsMonsterClass(w, cc.Class) && classes.GetInt(cc.Class, "HitDie", 0) is > 0 and < 12 and var die)
                total += cc.Level * ((12 - die) / 2);
        return total;
    }

    const int ClassLich = 90, CasterLevelNeeded = 11;

    /// <summary>
    /// Why the creature can't take the class's next level yet, or null: a lich is none (both rule sets); by the book the
    /// first level needs caster level 11 and a later one the phylactery stage before it.
    /// </summary>
    public static string? Refusal(World w, Creature c, int cls)
    {
        if (cls != Class) return null;
        if (CreatureRules.ClassLevel(c, ClassLich) > 0) return "A lich can't become a Baelnorn.";
        if (!Tabletop(w)) return null;
        int level = Level(c);
        if (level == 0 && !c.Classes.Any(x => CreatureRules.IsSpellCaster(w, x.Class) && CreatureRules.CasterLevel(w, c, x.Class) >= CasterLevelNeeded))
            return "A Baelnorn needs caster level 11.";
        return level is > 0 and < 4 && c.Locals.Ints.GetValueOrDefault(PhylacteryLocal) < level
            ? "Your phylactery needs its next stage before you take this level." : null;
    }

    /// <summary>The percent chance a critical hit or sneak attack on it becomes an ordinary one: light at 2nd level, moderate from 3rd.</summary>
    public static int Fortification(World w, Creature c) => !Tabletop(w) ? 0 : Level(c) switch { 2 => 25, >= 3 => 50, _ => 0 };
}
