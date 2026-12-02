using System.Globalization;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// The Elemental Savant (Complete Arcane), a fork addition. The savant's element is the specialty feat it has (one for
/// each of acid, cold, electricity and fire) and the strength of everything else follows the levels of the classes
/// fork_classfeat.2da lists for that feat (there is an arcane and a divine class for each element).
///
/// Tabletop rules follow the book. Under classic rules (the module local <c>OW_RULES_CLASSIC</c>) the numbers are the
/// old class pack's: resistance 5 / 10 / 15, a +1 to +3 focus and penetration, the immunities at other levels, and at
/// level 10 double damage from the opposite energy.
/// </summary>
public static class SavantRules
{
    public const int FeatAcid = 27498, FeatCold = 27499, FeatElectricity = 27500, FeatFire = 27501;

    static readonly (int Feat, int Damage, int Opposite)[] Elements =
    {
        (FeatAcid, CombatK.DamageAcid, CombatK.DamageElectrical), (FeatCold, CombatK.DamageCold, CombatK.DamageFire),
        (FeatElectricity, CombatK.DamageElectrical, CombatK.DamageAcid), (FeatFire, CombatK.DamageFire, CombatK.DamageCold),
    };
    // PRC8's DESCRIPTOR_ACID, COLD, ELECTRICITY, FIRE and SONIC (prc_spells.2da).
    const int EnergyDescriptors = 0x1 | 0x8 | 0x80 | 0x400 | 0x20000;
    const int ImmunityStun = 12;

    static bool Classic(World w) => ForkMetaMagic.Classic(w);

    /// <summary>The savant's energy (a DAMAGE_TYPE_* bit), the energy opposed to it, and the savant level; all 0 for anyone else.</summary>
    public static (int Damage, int Opposite, int Level) Of(World w, Creature c)
    {
        foreach (var (feat, damage, opposite) in Elements)
        {
            if (!CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) continue;
            var table = w.Resources.TwoDA("fork_classfeat");
            int level = 0;
            for (int i = 0; i < table.RowCount; i++)
                if (table.GetInt(i, "Feat", -1) == feat) level += CreatureRules.ClassLevel(c, table.GetInt(i, "Class", -1));
            if (level > 0) return (damage, opposite, level);
        }
        return default;
    }

    /// <summary>Elemental Specialty: the energy every energy spell the savant casts deals instead of its own (0: not a savant).</summary>
    public static int SpellEnergy(World w, GameObject? caster) => caster is Creature c ? Of(w, c).Damage : 0;

    /// <summary>Resistance to Energy against the savant's own energy: 5, 10 from level 4, 20 from level 7 (classic: 15).</summary>
    public static int Resistance(World w, GameObject? o, int damageType)
    {
        if (o is not Creature c || Of(w, c) is not { Level: > 0 } s || (s.Damage & damageType) == 0) return 0;
        return s.Level >= 7 ? Classic(w) ? 15 : 20 : s.Level >= 4 ? 10 : 5;
    }

    /// <summary>
    /// Level 10, in percent: immunity to the savant's own energy. A fire savant takes half again as much from cold, as the
    /// fire elemental it has become does; under classic rules every savant takes double from the opposite energy.
    /// </summary>
    public static int ImmunityPercent(World w, GameObject? o, int damageType)
    {
        if (o is not Creature c || Of(w, c) is not { Level: >= 10 } s) return 0;
        if ((s.Damage & damageType) != 0) return 100;
        if (Classic(w)) return (s.Opposite & damageType) != 0 ? -100 : 0;
        return s.Damage == CombatK.DamageFire && (damageType & CombatK.DamageCold) != 0 ? -50 : 0;
    }

    /// <summary>
    /// Sleep from level 2, paralysis and poison from 9, and at 10 (an elemental) stunning, critical hits and the extra
    /// damage of a sneak attack. Classic: sleep from 1, paralysis from 4, stunning from 7, the rest at 10.
    /// </summary>
    public static bool Immune(World w, Creature c, int immunity)
    {
        int level = Of(w, c).Level;
        if (level <= 0) return false;
        bool classic = Classic(w);
        return immunity switch
        {
            NwRules.ImmunitySleep => level >= (classic ? 1 : 2),
            NwRules.ImmunityParalysis => level >= (classic ? 4 : 9),
            NwRules.ImmunityPoison => level >= (classic ? 10 : 9),
            ImmunityStun => level >= (classic ? 7 : 10),
            NwRules.ImmunityCriticalHit or NwRules.ImmunitySneakAttack => level >= 10,
            _ => false,
        };
    }

    /// <summary>Whether a spell is an energy spell: for a savant every one of them is a spell of its own energy.</summary>
    static bool EnergySpell(World w, Creature caster, int spell)
    {
        if (spell < 0) return false;
        int has = caster.Locals.Ints.GetValueOrDefault("PRC_Descriptor");
        var spells = w.Resources.TwoDA("prc_spells");
        if (has == 0 && spell < spells.RowCount)
        {
            var s = spells.Get(spell, "Descriptor").AsSpan().Trim();
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s[2..];
            int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out has);
        }
        return (has & EnergyDescriptors) != 0;
    }

    /// <summary>Energy Focus: +1 to the save DC of the savant's energy spells from level 5, +2 at 10 (classic: +1 / +2 / +3 at 2 / 5 / 8).</summary>
    public static int SaveDcBonus(World w, Creature caster, int spell)
    {
        int level = Of(w, caster).Level;
        if (level <= 0 || !EnergySpell(w, caster, spell)) return 0;
        return Classic(w) ? level >= 8 ? 3 : level >= 5 ? 2 : level >= 2 ? 1 : 0 : level >= 10 ? 2 : level >= 5 ? 1 : 0;
    }

    /// <summary>Energy Penetration: +2 on caster level checks against spell resistance with energy spells from level 3, +4 from 8 (classic: +1 / +2 / +3 at 3 / 6 / 9).</summary>
    public static int Penetration(World w, GameObject? caster, int spell)
    {
        if (caster is not Creature c) return 0;
        int level = Of(w, c).Level;
        if (level <= 0 || !EnergySpell(w, c, spell)) return 0;
        return Classic(w) ? Math.Min(3, level / 3) : level >= 8 ? 4 : level >= 3 ? 2 : 0;
    }
}
