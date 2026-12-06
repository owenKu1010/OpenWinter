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
/// (Will DC 19 half; not the dead or constructs). Erase and Secret Page: <see cref="SpellEffect"/>; the madness of its scrolls: <see cref="ForkMadness"/>.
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

    public const string FxTable = "fork_immune_fx";

    /// <summary>
    /// What a HEAL row's Dice column gives: "LEVEL" a point a level of the spell (the shadestell golem), "3d8" dice, "3d8+CL" dice and a point for each caster level,
    /// "3d8+CL:15" the same up to 15 of them (the prismatic golem and prismatic spray: 3d8+1/CL, at most 3d8+15), a plain number, anything else (and FULL) all its hit points.
    /// </summary>
    public static int HealAmount(string text, IDice dice, int casterLevel, int spellLevel, int maxHitPoints)
    {
        text = text.Trim();
        if (text.Equals("LEVEL", StringComparison.OrdinalIgnoreCase)) return spellLevel;
        string[] plus = text.Split('+', 2);
        var parts = plus[0].Split('d', 'D');
        if (parts.Length == 2 && int.TryParse(parts[0], out int n) && int.TryParse(parts[1], out int sides))
        {
            int total = dice.Roll(n, sides);
            if (plus.Length == 2 && plus[1].StartsWith("CL", StringComparison.OrdinalIgnoreCase))
            {
                int cap = plus[1].Length > 3 && plus[1][2] == ':' && int.TryParse(plus[1][3..], out int c) ? c : int.MaxValue;
                total += Math.Min(Math.Max(0, casterLevel), cap);
            }
            else if (plus.Length == 2 && int.TryParse(plus[1], out int flat)) total += flat;
            return total;
        }
        return int.TryParse(text, out int number) ? number : maxHitPoints;
    }

    /// <summary>
    /// Request 438 (MM3 Grisgol): a spell with a row in fork_immune_fx.2da (Spell, Kind, Dice, Type, Rounds, optional Local: a creature integer that must not be 0 for the row to count, and such a row beats the ones without it) does that to a creature with spell immunity
    /// (OW_SPELL_IMMUNE) instead of being shrugged off, whatever else it would do: Kind DAMAGE (Dice such as 2d6, Type a damage type name, no saving throw, "a touch
    /// attack with Erase hurts the golem 2d6") or INVISIBLE (Rounds: "Secret Page makes it invisible as the spell invisibility does"). True when it took the spell over.
    /// </summary>
    public static bool SpellEffect(World w, Creature c, GameObject? caster, int spell, int casterLevel = 0)
    {
        var t = w.Resources.TwoDA(FxTable);
        // request 469/126: a row with Local (a creature integer, as in fork_charge) is only for creatures where it is not 0 and then beats the rows without one for the same spell,
        // so the mud golem and the drakestone golem can each answer Stone to Mud in its own way; rows without Local are for every creature with spell immunity, as before.
        for (int pass = 0; pass < 2; pass++)
        for (int r = 0; r < t.RowCount; r++)
        {
            string local = t.Get(r, "Local").Trim();
            if (local == "****") local = "";
            if (pass == 0 ? local.Length == 0 || c.Locals.Ints.GetValueOrDefault(local) == 0 : local.Length > 0) continue;
            string descriptor = t.Get(r, "Descriptor").Trim();
            if (descriptor.Length > 0 ? !ForkSpellDescriptors.Has(w, caster, spell, descriptor) : t.GetInt(r, "Spell", -1) != spell) continue;
            string kind = t.Get(r, "Kind").Trim();
            if (kind.Equals("DAMAGE", StringComparison.OrdinalIgnoreCase))
            {
                var parts = t.Get(r, "Dice").Split('d', 'D');
                var dice = w.System<CombatSystem>().Dice;
                int amount = parts.Length == 2 && int.TryParse(parts[0], out int n) && int.TryParse(parts[1], out int sides) ? dice.Roll(n, sides) : 0;
                int type = t.Get(r, "Type").Trim().ToLowerInvariant() switch
                {
                    "acid" => CombatK.DamageAcid, "cold" => CombatK.DamageCold, "fire" => CombatK.DamageFire, "electrical" => CombatK.DamageElectrical,
                    "sonic" => CombatK.DamageSonic, "negative" => CombatK.DamageNegative, "positive" => CombatK.DamagePositive, "divine" => CombatK.DamageDivine,
                    "bludgeoning" => CombatK.DamageBludgeoning, "piercing" => CombatK.DamagePiercing, "slashing" => CombatK.DamageSlashing, _ => CombatK.DamageMagical,
                };
                if (amount > 0) HitPoints.Damage(w, c, caster?.Id ?? GameObject.InvalidId, amount, type);
            }
            else if (kind.Equals("HEAL", StringComparison.OrdinalIgnoreCase))
            {
                // Dice "FULL" (or empty): all its hit points back (Stone to Flesh's mud, the golem's vat); dice or a number: that much.
                string text = t.Get(r, "Dice").Trim();
                int amount = HealAmount(text, w.System<CombatSystem>().Dice, casterLevel, Math.Max(1, Spells.SpellTable.Innate(w, spell)), c.MaxHitPoints);
                HitPoints.Heal(w, c, amount);
                // Column Ends (1): the spell is spent on it ("a prismatic wall or sphere heals them, then the effect ends"): the area the spell made goes.
                if (t.GetInt(r, "Ends", 0) != 0 && caster is AreaOfEffect spent && !spent.IsDestroyed) w.After(0, () => { if (!spent.IsDestroyed) w.Destroy(spent); }, persist: false);
            }
            else if (kind.Equals("SLOW", StringComparison.OrdinalIgnoreCase))
            {
                // Dice are the rounds (Transmute Mud to Rock: slowed 2d6 rounds, no save).
                var parts = t.Get(r, "Dice").Split('d', 'D');
                var dice = w.System<CombatSystem>().Dice;
                int rounds = parts.Length == 2 && int.TryParse(parts[0], out int n) && int.TryParse(parts[1], out int sides) ? dice.Roll(n, sides) : Math.Max(1, t.GetInt(r, "Rounds", 1));
                var k = EffectConstants.Of(w);
                w.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_SLOW"], SubType = k.Magical, Creator = caster?.Id ?? GameObject.InvalidId, SpellId = spell }, k.Temporary, c, (float)(6.0 * rounds));
            }
            else if (kind.Equals("HASTE", StringComparison.OrdinalIgnoreCase))
            {
                // Dice are the rounds (light effects speed the shadestell golem 2d4 rounds, as the Haste spell does).
                var parts = t.Get(r, "Dice").Split('d', 'D');
                var dice = w.System<CombatSystem>().Dice;
                int rounds = parts.Length == 2 && int.TryParse(parts[0], out int n) && int.TryParse(parts[1], out int sides) ? dice.Roll(n, sides) : Math.Max(1, t.GetInt(r, "Rounds", 1));
                var k = EffectConstants.Of(w);
                w.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_HASTE"], SubType = k.Magical, Creator = caster?.Id ?? GameObject.InvalidId, SpellId = spell }, k.Temporary, c, (float)(6.0 * rounds));
            }
            else if (kind.Equals("PARALYZE", StringComparison.OrdinalIgnoreCase))
            {
                // Rounds (or Dice, "1d4") are the rounds it is held, no saving throw (Rope Trick holds the strangler golem one round, request 440).
                var parts = t.Get(r, "Dice").Split('d', 'D');
                var dice = w.System<CombatSystem>().Dice;
                int rounds = parts.Length == 2 && int.TryParse(parts[0], out int n) && int.TryParse(parts[1], out int sides) ? dice.Roll(n, sides) : Math.Max(1, t.GetInt(r, "Rounds", 1));
                var k = EffectConstants.Of(w);
                w.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_PARALYZE"], SubType = k.Magical, Creator = caster?.Id ?? GameObject.InvalidId, SpellId = spell }, k.Temporary, c, (float)(6.0 * rounds));
            }
            else if (kind.Equals("INVISIBLE", StringComparison.OrdinalIgnoreCase))
            {
                var k = EffectConstants.Of(w);
                var e = new Effect { Type = k["EFFECT_TYPE_INVISIBILITY"], SubType = k.Magical, Creator = caster?.Id ?? GameObject.InvalidId, SpellId = spell };
                e.Ints[0] = k["INVISIBILITY_TYPE_NORMAL"];
                w.System<EffectSystem>().Apply(e, k.Temporary, c, (float)(6.0 * Math.Max(1, t.GetInt(r, "Rounds", 10))));
            }
            else continue;
            return true;
        }
        return false;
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
