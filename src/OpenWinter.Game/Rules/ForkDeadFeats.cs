using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Feats of the base game that the original's engine carries out itself, with no script or table behind them: without this
/// they did nothing. Each follows the feat's own description; where the 3.5 books clearly say otherwise, the classic rules
/// keep the description and the tabletop rules take the book.
/// </summary>
public static class ForkDeadFeats
{
    public const int
        FeatArcaneDefenseFirst = 415, FeatArcaneDefenseLast = 422, FeatResistEnergyFirst = 427, FeatEpicResistFirst = 533,
        FeatEpicPerfectHealth = 747, FeatExtraSmiting = 910, FeatResistNaturesLure = 202, FeatLliirasHeart = 439,
        FeatPoisonSaveFirst = 463, FeatPoisonSaveEpic = 1070, FeatKiDamage = 882, FeatDeathlessVigor = 891, FeatToughAsBone = 894,
        FeatDeathlessMastery = 896, FeatDefensiveAwareness1 = 949, FeatDefensiveAwareness2 = 950, FeatDefensiveAwareness3 = 951,
        FeatDragonImmuneParalysis = 963, FeatBlindsight5 = 485, FeatBlindsight10 = 486, FeatBlindsight60 = 488,
        FeatInfiniteWildShape = 1068, FeatInfiniteElementalShape = 1069;

    const int ClassAssassin = 30, ClassWeaponMaster = 33, RaceFey = 17, ImmunityStun = 12, EpicRanks = 10, PoisonSaveRanks = 5;

    /// <summary>The schools of Arcane Defense 415 to 422, as spells.2da writes them.</summary>
    const string Schools = "ACDEVINT";

    /// <summary>The energies of Resist Energy 427 to 431, and of the ten ranks each of Epic Energy Resistance 533 to 582.</summary>
    static readonly string[] ResistEnergies = { "Cold", "Acid", "Fire", "Electrical", "Sonic" };

    static bool Has(World w, Creature c, int feat) => CreatureRules.HasFeat(w, c, feat, ignoreUses: true);

    static bool Pnp(World w) => Combat.ForkClassRules.Pnp(w);

    /// <summary>Arcane Defense: +2 on saves against spells of the school.</summary>
    public static int SchoolSave(World w, Creature c, int spell)
    {
        if (spell < 0) return 0;
        string school = w.Resources.TwoDA("spells").Get(spell, "School");
        int at = school.Length == 1 ? Schools.IndexOf(char.ToUpperInvariant(school[0])) : -1;
        return at >= 0 && Has(w, c, FeatArcaneDefenseFirst + at) ? 2 : 0;
    }

    /// <summary>
    /// Resist Energy (5) and Epic Energy Resistance (10 a rank). They don't add to each other or to other resistance:
    /// the best one counts, as with every other resistance here.
    /// </summary>
    public static int Resistance(World w, GameObject o, int damageType)
    {
        if (o is not Creature c) return 0;
        int best = 0;
        for (int i = 0; i < ResistEnergies.Length; i++)
        {
            if ((Combat.ForkSneak.Type(ResistEnergies[i]) & damageType) == 0) continue;
            if (Has(w, c, FeatResistEnergyFirst + i)) best = Math.Max(best, 5);
            int first = FeatEpicResistFirst + i * EpicRanks;
            for (int rank = EpicRanks; rank >= 1; rank--)
                if (Has(w, c, first + rank - 1)) { best = Math.Max(best, 10 * rank); break; }
        }
        return best;
    }

    /// <summary>
    /// Immunities. Epic Perfect Health: disease and poison. The dragon disciple's: paralysis. The pale master's Tough as Bone:
    /// stun and paralysis, by the book (Libris Mortis) stun and disease. Deathless Mastery: critical hits, by the book also
    /// poison, sleep, paralysis, death effects and energy drain.
    /// </summary>
    public static bool Immune(World w, Creature c, int immunity)
    {
        switch (immunity)
        {
            case NwRules.ImmunityDisease:
                return Has(w, c, FeatEpicPerfectHealth) || Pnp(w) && Has(w, c, FeatToughAsBone);
            case NwRules.ImmunityPoison:
                return Has(w, c, FeatEpicPerfectHealth) || Pnp(w) && Has(w, c, FeatDeathlessMastery);
            case NwRules.ImmunityParalysis:
                return Has(w, c, FeatDragonImmuneParalysis) || Has(w, c, Pnp(w) ? FeatDeathlessMastery : FeatToughAsBone);
            case ImmunityStun:
                return Has(w, c, FeatToughAsBone);
            case NwRules.ImmunityCriticalHit:
                return Has(w, c, FeatDeathlessMastery);
            case NwRules.ImmunitySleep or NwRules.ImmunityDeath or NwRules.ImmunityNegativeLevel:
                return Pnp(w) && Has(w, c, FeatDeathlessMastery);
            default:
                return false;
        }
    }

    /// <summary>Deathless Vigor: 3 hit points a pale master level. By the book it is a Fortitude bonus instead.</summary>
    public static int HitPoints(World w, Creature c) =>
        !Pnp(w) && Has(w, c, FeatDeathlessVigor) ? 3 * CreatureRules.EffectiveClassLevel(c, NwRules.ClassPaleMaster) : 0;

    /// <summary>Deathless Vigor by the book (Libris Mortis): +4 on Fortitude saves.</summary>
    public static int FortitudeSave(World w, Creature c) => Pnp(w) && Has(w, c, FeatDeathlessVigor) ? 4 : 0;

    /// <summary>The assassin's save bonus against poison: its rank, and past the fifth half the assassin level.</summary>
    public static int PoisonSave(World w, Creature c)
    {
        int best = 0;
        for (int rank = PoisonSaveRanks; rank >= 1; rank--)
            if (Has(w, c, FeatPoisonSaveFirst + rank - 1)) { best = rank; break; }
        if (Has(w, c, FeatPoisonSaveEpic)) best = Math.Max(best, CreatureRules.EffectiveClassLevel(c, ClassAssassin) / 2);
        return best;
    }

    /// <summary>Resist Nature's Lure under the classic rules: +2 against fear.</summary>
    public static int FearSave(World w, Creature c) => !Pnp(w) && Has(w, c, FeatResistNaturesLure) ? 2 : 0;

    /// <summary>Resist Nature's Lure by the book (PHB p.36): +4 against what a fey casts.</summary>
    public static int FeySave(World w, Creature c, Creature? caster) =>
        Pnp(w) && caster != null && caster.Race == RaceFey && Has(w, c, FeatResistNaturesLure) ? 4 : 0;

    /// <summary>Lliira's Heart: +2 against what affects the mind (fear included).</summary>
    public static int MindSave(World w, Creature c) => Has(w, c, FeatLliirasHeart) ? 2 : 0;

    /// <summary>
    /// The dwarven defender's sense for traps. Classic: Defensive Awareness 3 gives +1. By the book (DMG, trap sense):
    /// +1 from the 4th defender level and +2 from the 8th.
    /// </summary>
    public static int TrapSense(World w, Creature c)
    {
        if (!Pnp(w)) return Has(w, c, FeatDefensiveAwareness3) ? 1 : 0;
        if (!Has(w, c, FeatDefensiveAwareness1)) return 0;
        int level = CreatureRules.EffectiveClassLevel(c, NwRules.ClassDwarvenDefender);
        return level >= 8 ? 2 : level >= 4 ? 1 : 0;
    }

    /// <summary>
    /// The reach in feet of the blindsight feats. Under tabletop vision rules the 60 foot one is no blindsight: the dragon
    /// disciple (DMG) and dragons (MM) have blindsense there, see <see cref="Blindsense"/>. The 5 and 10 foot ones are the
    /// Eye of Gruumsh's blindsight (Complete Warrior).
    /// </summary>
    public static int Blindsight(World w, Creature c) =>
        !w.Pnp(PnpRule.Vision) && Has(w, c, FeatBlindsight60) ? 60 : Has(w, c, FeatBlindsight10) ? 10 : Has(w, c, FeatBlindsight5) ? 5 : 0;

    /// <summary>Tabletop vision rules: blindsense 60 feet from the 60 foot feat. It finds where a creature is; the concealment stays.</summary>
    public static int Blindsense(World w, Creature c) => w.Pnp(PnpRule.Vision) && Has(w, c, FeatBlindsight60) ? 60 : 0;

    /// <summary>Extra Smiting: two more uses a day of Smite Evil and Smite Good.</summary>
    public static int SmiteUses(World w, Creature c, int feat) =>
        feat is NwRules.FeatSmiteEvil or NwRules.FeatSmiteGood && CreatureRules.OwnsFeat(w, c, FeatExtraSmiting) ? 2 : 0;

    /// <summary>Whether the druid's epic feat has taken the daily limit off this shape (wild shape and its ranks, elemental shape and its ranks).</summary>
    public static bool Unlimited(World w, Creature c, int rank) => rank switch
    {
        305 or (>= 335 and <= 339) => CreatureRules.OwnsFeat(w, c, FeatInfiniteWildShape),
        304 or (>= 340 and <= 342) => CreatureRules.OwnsFeat(w, c, FeatInfiniteElementalShape),
        _ => false,
    };

    /// <summary>Ki Damage is used once a day for each weapon master level (feat.2da says once).</summary>
    public static int KiUses(World w, Creature c, int uses) =>
        CreatureRules.EffectiveClassLevel(c, ClassWeaponMaster) is > 0 and var level ? level : uses;
}
