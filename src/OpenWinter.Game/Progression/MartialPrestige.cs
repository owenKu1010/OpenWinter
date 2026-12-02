using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Progression;

/// <summary>
/// The maneuver conditions of the Tome of Battle prestige classes. PRC8's script (prc_prereq) answers them from
/// counts it keeps itself while its own window teaches maneuvers; maneuvers here are learnt into the spell list at
/// level-up, so those counts stay 0 and the script never opens the classes. The same conditions are answered from
/// the maneuvers the character knows.
/// </summary>
public static class MartialPrestige
{
    const int DevotedSpirit = 2, DiamondMind = 4, IronHeart = 8, SettingSun = 16, ShadowHand = 32, StoneDragon = 64, TigerClaw = 128;
    const int RethDekala = 67;
    static readonly int[] MartialClasses = [234, 235, 236];
    /// <summary>Death, Law, Magic and the domains PRC8 counts for them (two are needed).</summary>
    static readonly int[] RubyKnightDomains = [310, 320, 25139, 4047, 4046, 4053, 4039, 4049];
    /// <summary>Tumble, Intimidate, Concentration, Balance, Sense Motive, Hide, Jump, Persuade.</summary>
    static readonly int[] MasterOfNineSkills = [21, 24, 1, 32, 30, 5, 28, 12];

    /// <summary>Deepstone Sentinel … Shadow Sun Ninja (classes.2da 191–197).</summary>
    public static bool IsBladePrestige(int cls) => cls is >= 191 and <= 197;

    /// <summary>
    /// The class whose maneuver list the prestige classes add to (PRC8 GetPrimaryBladeMagicClass): the Crusader,
    /// Swordsage or Warblade with the most levels, the first taken on a tie; -1 for none.
    /// </summary>
    public static int PrimaryBladeClass(Creature c)
    {
        int best = -1, bestLevel = 0;
        foreach (var cc in c.Classes)
            if (MartialClasses.Contains(cc.Class) && cc.Level > bestLevel) { best = cc.Class; bestLevel = cc.Level; }
        return best;
    }

    /// <summary>
    /// Maneuvers, stances and readied maneuvers a prestige class adds by its level, as PRC8's class scripts count them
    /// (tob_deepstone, tob_jadephoenix, tob_bloodclaw, tob_rubyknight, tob_masterofnine, tob_eternalblade, tob_shadowsun).
    /// </summary>
    public static (int Maneuvers, int Stances, int Readied) Grants(int cls, int level)
    {
        if (level <= 0) return (0, 0, 0);
        return cls switch
        {
            191 => ((level + 1) / 2, 0, level > 2 ? 1 : 0),
            192 => ((level + 1) / 2, level >= 5 ? 1 : 0, level / 3),
            193 => ((level + 1) / 2, 0, level > 2 ? 1 : 0),
            194 => (level / 2, level >= 6 ? 2 : 1, level > 8 ? 2 : level > 4 ? 1 : 0),
            195 => ((level * 3 + 1) / 2, level / 2, level),
            196 => ((level >= 1 ? 1 : 0) + (level >= 3 ? 1 : 0) + (level >= 5 ? 1 : 0) + (level >= 7 ? 1 : 0) + (level >= 9 ? 1 : 0),
                    level >= 5 ? 1 : 0, (level >= 3 ? 1 : 0) + (level >= 6 ? 1 : 0) + (level >= 9 ? 1 : 0)),
            197 => (level / 3 + 1, level > 4 ? 1 : 0, level / 5),
            _ => (0, 0, 0),
        };
    }

    /// <summary>The disciplines a prestige class's added maneuvers come from (PRC8's AllowedDisciplines in each script).</summary>
    public static int Disciplines(int cls) => cls switch
    {
        191 => StoneDragon,
        192 => 1 | DevotedSpirit,                                  // Desert Wind, Devoted Spirit
        193 => TigerClaw,
        194 => DevotedSpirit | ShadowHand | StoneDragon | 256,     // and White Raven
        195 => 511,
        196 => DevotedSpirit | DiamondMind | IronHeart | 256,
        197 => SettingSun | ShadowHand,
        _ => 0,
    };

    /// <summary>What the character's prestige classes add to a blade class's list: nothing unless it is the primary one.</summary>
    public static (int Maneuvers, int Stances, int Readied) Bonus(Creature c, int bladeClass)
    {
        if (PrimaryBladeClass(c) != bladeClass) return (0, 0, 0);
        int m = 0, s = 0, r = 0;
        foreach (var cc in c.Classes)
            if (IsBladePrestige(cc.Class)) { var g = Grants(cc.Class, cc.Level); m += g.Maneuvers; s += g.Stances; r += g.Readied; }
        return (m, s, r);
    }

    /// <summary>Whether the character meets the condition behind a prerequisite variable; false for a variable that is none of these.</summary>
    public static bool Met(World w, Creature c, string variable)
    {
        switch (variable.ToUpperInvariant())
        {
            case "PRC_PREREQDEEPST":
            {
                var known = Known(w, c);
                return Maneuvers(c, known, StoneDragon) >= 2 && Stances(c, known, StoneDragon) >= 1;
            }
            case "PRC_PREREQBLOODCLAW": return Of(c, Known(w, c), TigerClaw) >= 3;
            case "PRC_PREREQRUBYKNIGHT":
            {
                var known = Known(w, c);
                return Maneuvers(c, known, DevotedSpirit) >= 1 && Stances(c, known, DevotedSpirit) >= 1
                    && (CreatureRules.ClassLevel(c, NwRules.ClassCleric) == 0 || CreatureRules.AllFeats(w, c).Count(f => RubyKnightDomains.Contains(f)) >= 2);
            }
            case "PRC_PREREQJPM":
            {
                var known = Known(w, c);
                return (c.Locals.Ints.TryGetValue("PRC_ArcSpell2", out int barred) ? barred == 0 : ProgressionRules.HighestSpellLevel(w, c, arcaneOnly: true) >= 2)
                    && known.Count(m => m.Type != PrcManeuvers.TypeStance) >= 2
                    && known.Any(m => m.Type == PrcManeuvers.TypeStance);
            }
            case "PRC_PREREQMONINE":
            {
                var known = Known(w, c);
                return Enumerable.Range(0, 9).Count(i => Of(c, known, 1 << i) > 0) >= 6
                    && MasterOfNineSkills.Count(s => CreatureRules.SkillRankBase(c, s) >= 10) >= 4;
            }
            case "PRC_PREREQETBL":
            {
                var known = Known(w, c);
                return Of(c, known, DevotedSpirit) + Of(c, known, DiamondMind) >= 2 && HasWeaponFocus(w, c);
            }
            case "PRC_PREREQSSN":
            {
                var known = Known(w, c);
                int sun = Of(c, known, SettingSun), shadow = Of(c, known, ShadowHand);
                return sun >= 1 && shadow >= 1 && sun + shadow >= 3
                    && known.Any(m => m.Level >= 2 && m.Discipline is SettingSun or ShadowHand);
            }
            default: return false;
        }
    }

    static List<PrcManeuver> Known(World w, Creature c)
    {
        var list = new List<PrcManeuver>();
        foreach (int cls in MartialClasses)
        {
            if (CreatureRules.ClassLevel(c, cls) == 0) continue;
            var feats = PrcManeuvers.Known(w, c, cls);
            list.AddRange(PrcManeuvers.Catalog(w, cls).Where(m => feats.Contains(m.Feat)));
        }
        return list;
    }

    static int Maneuvers(Creature c, List<PrcManeuver> known, int discipline) =>
        known.Count(m => m.Discipline == discipline && m.Type != PrcManeuvers.TypeStance) + Racial(c, discipline);

    static int Stances(Creature c, List<PrcManeuver> known, int discipline) =>
        known.Count(m => m.Discipline == discipline && m.Type == PrcManeuvers.TypeStance) + Racial(c, discipline);

    static int Of(Creature c, List<PrcManeuver> known, int discipline) => Maneuvers(c, known, discipline) + Stances(c, known, discipline);

    /// <summary>PRC8 counts the Reth Dekala's racial maneuvers for these conditions.</summary>
    static int Racial(Creature c, int discipline) => c.Race != RethDekala ? 0 : discipline switch
    {
        DevotedSpirit or IronHeart => 2,
        TigerClaw => 1,
        _ => 0,
    };

    static bool HasWeaponFocus(World w, Creature c)
    {
        var owned = CreatureRules.AllFeats(w, c).ToHashSet();
        var items = w.Resources.TwoDA("baseitems");
        for (int r = 0; r < items.RowCount; r++)
            if (items.GetInt(r, "WeaponFocusFeat", -1) is > 0 and var feat && owned.Contains(feat)) return true;
        return false;
    }
}
