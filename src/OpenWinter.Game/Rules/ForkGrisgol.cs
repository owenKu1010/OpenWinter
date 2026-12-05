using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The book golem made of a lich's phylactery, the Grisgol (MM3, request 438; tabletop rules only). A creature with the string local
/// OW_GRISGOL_SPELLS (spells.2da rows, "," between, one per spell level 0 to 9 as the maker chose) or the int OW_GRISGOL = 1 is one.
/// Spell-like abilities: each listed spell once a day at caster level 20, the save DC 10 plus half the spell level (no ability modifier, by the
/// book: "like a magic item", <see cref="ForkSpellLikeAbility.HalfLevelLocal"/>). Defence, when a melee blow lands on it: a weapon of any kind but
/// a piercing one raises Choking Dust (10 feet round the attacker, Fortitude DC 23 or 1d4 Constitution damage, a second DC 23 or slimy doom disease);
/// a bludgeoning weapon or a fist paralyses the attacker unless it makes a Reflex save, DC 19; a hand or a natural weapon takes 1d8+5 negative energy
/// (Will DC 19 half; not the dead or constructs). Not done: Erase and Secret Page, the madness of its scrolls when it is dead.
/// </summary>
public static class ForkGrisgol
{
    public const string SpellsLocal = "OW_GRISGOL_SPELLS", Local = "OW_GRISGOL", ParalysisTag = "OW_GRISGOL_PARALYSIS";
    public const int Marker = -7, CasterLevel = 20, DustDc = 23, TouchDc = 19;

    public static bool Is(Creature c) => c.Locals.Ints.GetValueOrDefault(Local) != 0 || c.Locals.Strings.GetValueOrDefault(SpellsLocal) is { Length: > 0 };

    /// <summary>The spell-like abilities the maker chose, put on the creature (the ones it has already are left as they are). Returns how many were added.</summary>
    public static int Prepare(World w, Creature c)
    {
        if (c.Locals.Strings.GetValueOrDefault(SpellsLocal) is not { Length: > 0 } list) return 0;
        c.Locals.Ints[ForkSpellLikeAbility.HalfLevelLocal] = 1;
        int added = 0;
        foreach (var part in list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!int.TryParse(part, out int spell) || !Spells.SpellTable.Exists(w, spell)) continue;
            if (c.SpellAbilities.Any(a => a.TableRow == Marker && a.Spell == spell)) continue;
            c.SpellAbilities.Add(new SpellAbility { Spell = spell, CasterLevel = CasterLevel, TableRow = Marker, Ready = true });
            added++;
        }
        return added;
    }

    /// <summary>A melee blow on the creature (<see cref="CombatSystem"/> calls this after it lands).</summary>
    public static void Defend(World w, AttackContext a, int dealt)
    {
        if (a.Ranged || a.Target is not Creature golem || golem == a.Attacker || golem.IsDead || !Is(golem) || !ForkRaceGaps.Tabletop(w)) return;
        var att = a.Attacker;
        if (att.IsDead) return;
        var combat = w.System<CombatSystem>();
        var k = EffectConstants.Of(w);
        int kind = a.Weapon == null || NaturalWeapons.Is(a.Weapon) ? 2 : w.Resources.TwoDA("baseitems").GetInt(a.Weapon.BaseItem, "WeaponType", 2);   // 1 piercing, 2 bludgeoning, 3 slashing, 4 piercing and slashing
        bool bare = a.Weapon == null || NaturalWeapons.Is(a.Weapon);
        if (kind != 1)
            Dust(w, combat, k, golem, att);
        if (kind == 2 && !att.IsDead && combat.SavingThrow(att, NwRules.SaveReflex, TouchDc, NwRules.SaveTypeAll, golem) == 0)
            w.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_PARALYZE"], SubType = k.Supernatural, Creator = golem.Id, Tag = ParalysisTag, IgnoreImmunity = false }, k.Permanent, att, 0);
        if (bare && !att.IsDead && att.Race is not (CombatK.RaceUndead or CombatK.RaceConstruct))
        {
            int damage = a.Dice.Roll(8) + 5;
            if (combat.SavingThrow(att, NwRules.SaveWill, TouchDc, NwRules.SaveTypeNegative, golem) != 0) damage /= 2;
            if (damage > 0) HitPoints.Damage(w, att, golem.Id, damage, CombatK.DamageNegative);
        }
    }

    static void Dust(World w, CombatSystem combat, EffectConstants k, Creature golem, Creature attacker)
    {
        var fx = w.System<EffectSystem>();
        foreach (var o in (attacker.Area?.Objects.OfType<Creature>() ?? []).Where(x => (x.Position - attacker.Position).Length() <= 3.05f).ToList())
        {
            if (o.IsDead || o == golem || o.Race is CombatK.RaceUndead or CombatK.RaceConstruct) continue;
            if (combat.SavingThrow(o, NwRules.SaveFort, DustDc, NwRules.SaveTypeDisease, golem) != 0) continue;
            int amount = 1 + Random.Shared.Next(4);
            var d = new Effect { Type = k["EFFECT_TYPE_ABILITY_DECREASE"], SubType = k.Supernatural, Creator = golem.Id, SpellId = -1 };
            d.Ints[0] = NwRules.AbilityCon; d.Ints[1] = amount; d.Ints[2] = 1;
            fx.Apply(d, k.Permanent, o, 0);
            if (combat.SavingThrow(o, NwRules.SaveFort, DustDc, NwRules.SaveTypeDisease, golem) != 0) continue;
            var table = w.Resources.TwoDA("disease");
            for (int i = 0; i < table.RowCount; i++)
                if ((table.Get(i, "Label") ?? "").Replace("_", "").Equals("SlimyDoom", StringComparison.OrdinalIgnoreCase))
                {
                    var e = new Effect { Type = k["EFFECT_TYPE_DISEASE"], SubType = k.Supernatural, Creator = golem.Id, SpellId = -1 };
                    e.Ints[0] = i;
                    fx.Apply(e, k.Permanent, o, 0);
                    break;
                }
        }
    }
}
