using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 582 (first part): elemental-bound items (Eberron Campaign Setting, ch.10, Bind Elemental: a Khyber dragonshard holds an elemental in a weapon or armour).
/// fork_elembound.2da, a row a property: Label, Kind (weapon or armor), Element (fire, earth, air, water), Price (gold added, or "+N" bonus-equivalent for a weapon;
/// for the crafter's table), CL (the caster level, 9 or 11), and what the property does that the engine reads: Init (initiative bonus while it is wielded or worn),
/// Resist ("cold:10;fire:5", resistance to damage kinds while worn), GroundAtk and GroundDmg (attack and damage bonus of a weapon when neither the wielder nor the
/// target is flying), Note. The item names its property in its local string <see cref="Local"/> (a Label); <see cref="Bind"/> sets it after the checks. Tabletop
/// rules only. What isn't here yet (the daily powers of armour, the vehicles, the Charisma contest of the binding): K2 data and later work.
/// </summary>
public static class ForkElemBound
{
    public const string Table = "fork_elembound", Local = "OW_ELEMBOUND";
    /// <summary>What <see cref="Bind"/> answers: 1 bound, 0 no such item, -1 no such property, -2 not that kind of item, -3 caster level too low, -4 already bound, -5 classic rules.</summary>
    public const int Bound = 1, NoItem = 0, NoSuchProperty = -1, WrongKind = -2, TooLow = -3, AlreadyBound = -4, Classic = -5;

    static int Row(World w, Item item)
    {
        if (w.ClassicRules || !Combat.ForkClassRules.Pnp(w)) return -1;
        string said = item.Locals.Strings.GetValueOrDefault(Local, "").Trim();
        if (said.Length == 0) return -1;
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
            if (string.Equals(t.Get(r, "Label").Trim(), said, StringComparison.OrdinalIgnoreCase)) return r;
        return -1;
    }

    static int Number(World w, int row, string column) =>
        int.TryParse(w.Resources.TwoDA(Table).Get(row, column).Trim(), out int n) ? n : 0;

    /// <summary>Binds the elemental of the property <paramref name="label"/> into the item at caster level <paramref name="casterLevel"/>.</summary>
    public static int Bind(World w, Item? item, string label, int casterLevel)
    {
        if (item == null) return NoItem;
        if (w.ClassicRules || !Combat.ForkClassRules.Pnp(w)) return Classic;
        var t = w.Resources.TwoDA(Table);
        int row = -1;
        for (int r = 0; r < t.RowCount && row < 0; r++)
            if (string.Equals(t.Get(r, "Label").Trim(), label.Trim(), StringComparison.OrdinalIgnoreCase)) row = r;
        if (row < 0) return NoSuchProperty;
        if (item.Locals.Strings.GetValueOrDefault(Local, "").Length > 0) return AlreadyBound;
        bool armour = w.Inventory.Rules.EquipableSlots(item.BaseItem) is var slots && (slots & 0x2) != 0;   // chest
        string kind = t.Get(row, "Kind").Trim();
        if (kind.Equals("armor", StringComparison.OrdinalIgnoreCase) != armour) return WrongKind;
        if (casterLevel < Number(w, row, "CL")) return TooLow;
        item.Locals.Strings[Local] = t.Get(row, "Label").Trim();
        w.MarkChanged(item);
        return Bound;
    }

    /// <summary>The Init column of what the creature holds or wears (best one counts).</summary>
    public static int Initiative(World w, Creature c)
    {
        if (c.Equipment.Count == 0 || w.ClassicRules) return 0;
        int best = 0;
        foreach (var item in c.Equipment.Values.Distinct())
            if (Row(w, item) is >= 0 and var r) best = Math.Max(best, Number(w, r, "Init"));
        return best;
    }

    /// <summary>The Resist column: points of resistance to a damage kind (CombatK bits) from what is worn. The best counts.</summary>
    public static int Resist(World w, GameObject o, int damageType)
    {
        if (o is not Creature c || c.Equipment.Count == 0 || w.ClassicRules) return 0;
        int best = 0;
        foreach (var item in c.Equipment.Values.Distinct())
        {
            int r = Row(w, item);
            if (r < 0) continue;
            foreach (var part in w.Resources.TwoDA(Table).Get(r, "Resist").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                int colon = part.IndexOf(':');
                if (colon <= 0 || !int.TryParse(part.AsSpan(colon + 1), out int n)) continue;
                int type = part[..colon].ToLowerInvariant() switch
                {
                    "cold" => Combat.CombatK.DamageCold, "fire" => Combat.CombatK.DamageFire, "acid" => Combat.CombatK.DamageAcid,
                    "electrical" or "electricity" => Combat.CombatK.DamageElectrical, "sonic" => Combat.CombatK.DamageSonic, _ => 0,
                };
                if (type != 0 && (damageType & type) != 0) best = Math.Max(best, n);
            }
        }
        return best;
    }

    /// <summary>GroundAtk and GroundDmg of the weapon: (attack, damage) bonus while neither the wielder nor the target is flying. (0, 0) otherwise.</summary>
    public static (int Attack, int Damage) Ground(World w, Item? weapon, Creature attacker, GameObject target)
    {
        if (weapon == null || w.ClassicRules) return (0, 0);
        int r = Row(w, weapon);
        if (r < 0) return (0, 0);
        if (CreatureRules.IsFlying(attacker) || target is Creature t && CreatureRules.IsFlying(t)) return (0, 0);
        return (Number(w, r, "GroundAtk"), Number(w, r, "GroundDmg"));
    }

    /// <summary>
    /// The IgniteDc column of the weapon (a burning weapon, ECS p.265): a melee blow that dealt damage sets the target on fire for 1d4 rounds unless it
    /// makes a Reflex save against that DC. Called where a blow's damage lands (<see cref="ForkElementals.OnHit"/>).
    /// </summary>
    public static void Ignite(World w, Combat.AttackContext a, Creature target)
    {
        if (a.Weapon == null || w.ClassicRules || a.Ranged) return;
        int r = Row(w, a.Weapon);
        int dc = r < 0 ? 0 : Number(w, r, "IgniteDc");
        if (dc <= 0) return;
        if (w.System<Combat.CombatSystem>().SavingThrow(target, NwRules.SaveReflex, dc, NwRules.SaveTypeFire, a.Attacker) != 0) return;
        w.System<ForkBurning>().Ignite(target, 1 + Random.Shared.Next(4), a.Attacker);
    }
}
