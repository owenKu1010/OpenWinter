using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 582 (first part): elemental-bound items (Eberron Campaign Setting, ch.10, Bind Elemental: a Khyber dragonshard holds an elemental in a weapon or armour).
/// fork_elembound.2da, a row a property: Label, Kind (weapon or armor), Element (fire, earth, air, water), Price (gold added, or "+N" bonus-equivalent for a weapon;
/// for the crafter's table), CL (the caster level, 9 or 11), and what the property does that the engine reads: Init (initiative bonus while it is wielded or worn),
/// Resist ("cold:10;fire:5", resistance to damage kinds while worn), GroundAtk and GroundDmg (attack and damage bonus of a weapon when neither the wielder nor the
/// target is flying), IgniteDc, DmgAdd ("fire:1d6": extra damage of the weapon's blows), Finesse (1: the wielder has Weapon Finesse with it), Dex (enhancement
/// bonus to Dexterity while wielded or worn), WaterAtk and WaterDmg (a piercing weapon, while wielder and target are both in water), KeepSoul (1: whom its wielder
/// kills can't be raised, OW_SOUL_KEPT), Dr (armour: damage reduction n/-), WaterBreath (1), SwimNoPenalty (1: the armour's check penalty doesn't count to swim),
/// FlareDc, FlareDice, FlareRounds and FlareUses (armour: <see cref="Flare"/>), WhirlRounds, WhirlUses and WhirlSize (armour: <see cref="Whirl"/>), Note. The item names its property in its local string <see cref="Local"/> (a Label); <see cref="Bind"/> sets it after the checks. Tabletop
/// rules only. The armour's daily spells (meld into stone, quench, flight, whirlwind) are ordinary "cast spell, uses a day" item properties; the vehicles and the
/// Charisma contest of the binding are K2's scripts.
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

    static string Text(World w, Item item, string column) => Row(w, item) is >= 0 and var r ? w.Resources.TwoDA(Table).Get(r, column).Trim() : "";

    static int Of(World w, Item? item, string column) => item != null && !w.ClassicRules && int.TryParse(Text(w, item, column), out int n) ? n : 0;

    static int Best(World w, Creature c, string column) =>
        c.Equipment.Count == 0 || w.ClassicRules ? 0 : c.Equipment.Values.Distinct().Max(item => Of(w, item, column));

    /// <summary>The DmgAdd column of the weapon: extra damage of its blows (the flaming a burning weapon has).</summary>
    public static IEnumerable<ForkMaterial.Extra> DmgAdd(World w, Item? weapon, int weaponKinds) =>
        weapon == null || w.ClassicRules ? [] : ForkMaterial.ParseDmgAdd(Text(w, weapon, "DmgAdd"), weaponKinds);

    /// <summary>Whether the weapon lets its wielder use Dexterity as with Weapon Finesse (the Finesse column).</summary>
    public static bool Finesse(World w, Item? weapon) => Of(w, weapon, "Finesse") == 1;

    /// <summary>The Dex column of what is wielded or worn: an enhancement bonus to Dexterity.</summary>
    public static int Dexterity(World w, Creature c) => Best(w, c, "Dex");

    /// <summary>WaterAtk and WaterDmg of a piercing weapon while wielder and target are both in water.</summary>
    public static (int Attack, int Damage) Water(World w, Item? weapon, Creature attacker, GameObject target)
    {
        if (weapon == null || w.ClassicRules || Row(w, weapon) < 0 || target is not Creature t) return (0, 0);
        // baseitems WeaponType: 1 piercing, 4 piercing and slashing, 5 bludgeoning and piercing.
        if (w.Resources.TwoDA("baseitems").GetInt(weapon.BaseItem, "WeaponType", 0) is not (1 or 4 or 5)) return (0, 0);
        return Combat.SavantForm.InWater(w, attacker) && Combat.SavantForm.InWater(w, t) ? (Of(w, weapon, "WaterAtk"), Of(w, weapon, "WaterDmg")) : (0, 0);
    }

    /// <summary>The Dr column of worn armour: damage reduction n/-.</summary>
    public static int Reduction(World w, Creature c) => Best(w, c, "Dr");

    public static bool BreathesWater(World w, Creature c) => Best(w, c, "WaterBreath") == 1;

    public static bool SwimsFreely(World w, Creature c) => c.Equipment.TryGetValue(EquipSlot.Chest, out var armour) && Of(w, armour, "SwimNoPenalty") == 1;

    /// <summary>Set on a creature killed with a KeepSoul weapon: it can't be raised until a script takes the mark off (ECS, Keeper's Fang).</summary>
    public const string KeptLocal = "OW_SOUL_KEPT";

    public static void Killed(World w, Creature victim, uint killer)
    {
        if (w.Get(killer) is not Creature k || !k.Equipment.TryGetValue(EquipSlot.RightHand, out var weapon) || Of(w, weapon, "KeepSoul") != 1) return;
        victim.Locals.Ints[KeptLocal] = 1;
        victim.Locals.Touch(KeptLocal);
    }

    public const string FlareUntilLocal = "OW_ELEMFLARE_UNTIL", FlareDayLocal = "OW_ELEMFLARE_DAY", FlareUsedLocal = "OW_ELEMFLARE_USED";

    /// <summary>
    /// Burning armour's command (ECS p.266): for FlareRounds rounds, whoever strikes the wearer in melee without reach takes FlareDice fire damage and
    /// catches fire unless a Reflex save against FlareDc. FlareUses a day. The uses left after this one, -1 when it can't be used.
    /// </summary>
    public static int Flare(World w, Creature c)
    {
        if (w.ClassicRules || !c.Equipment.TryGetValue(EquipSlot.Chest, out var armour)) return -1;
        int uses = Of(w, armour, "FlareUses"), rounds = Of(w, armour, "FlareRounds");
        if (uses <= 0 || rounds <= 0) return -1;
        int today = (int)(w.Clock.TotalMs / (24 * w.Clock.HourMs));
        int used = armour.Locals.Ints.GetValueOrDefault(FlareDayLocal, -1) == today ? armour.Locals.Ints.GetValueOrDefault(FlareUsedLocal) : 0;
        if (used >= uses) return -1;
        armour.Locals.Ints[FlareDayLocal] = today;
        armour.Locals.Ints[FlareUsedLocal] = ForkCheat.NoCost(c) ? used : used + 1;
        armour.Locals.Floats[FlareUntilLocal] = (float)(w.GameTime + rounds * Combat.CombatSystem.RoundSeconds);
        w.MarkChanged(armour);
        return uses - used - 1;
    }

    public const string WhirlDayLocal = "OW_ELEMWHIRL_DAY", WhirlUsedLocal = "OW_ELEMWHIRL_USED";

    /// <summary>
    /// Request 691, whirlwind armour (ECS, armor properties): the wearer turns into a whirlwind as an air elemental of WhirlSize (empty:
    /// 4, Large) for WhirlRounds rounds, WhirlUses a day. Said again while it lasts, it ends (no use spent). The uses left today, -1 when
    /// it can't be done.
    /// </summary>
    public static int Whirl(World w, Creature c)
    {
        if (w.ClassicRules || !c.Equipment.TryGetValue(EquipSlot.Chest, out var armour)) return -1;
        int uses = Of(w, armour, "WhirlUses"), rounds = Of(w, armour, "WhirlRounds"), size = Of(w, armour, "WhirlSize");
        if (uses <= 0 || rounds <= 0) return -1;
        int today = (int)(w.Clock.TotalMs / (24 * w.Clock.HourMs));
        int used = armour.Locals.Ints.GetValueOrDefault(WhirlDayLocal, -1) == today ? armour.Locals.Ints.GetValueOrDefault(WhirlUsedLocal) : 0;
        var whirl = w.System<Combat.ForkWhirlwind>();
        if (whirl.From(c, armour)) { whirl.End(c); return Math.Max(0, uses - used); }
        if (used >= uses || whirl.Start(c, rounds, size > 0 ? size : 4, armour) != Combat.ForkWhirlwind.Done) return -1;
        armour.Locals.Ints[WhirlDayLocal] = today;
        armour.Locals.Ints[WhirlUsedLocal] = ForkCheat.NoCost(c) ? used : used + 1;
        w.MarkChanged(armour);
        return uses - used - 1;
    }

    /// <summary>A melee blow landed on <paramref name="wearer"/>: flaring armour burns the one who struck.</summary>
    public static void Struck(World w, Combat.AttackContext a, Creature wearer)
    {
        if (a.Ranged || w.ClassicRules || a.Attacker.IsDead || !wearer.Equipment.TryGetValue(EquipSlot.Chest, out var armour)) return;
        if (!armour.Locals.Floats.TryGetValue(FlareUntilLocal, out float until) || w.GameTime >= until) return;
        if (a.Weapon != null && Combat.ForkWeapons.ExtraReach(w, a.Attacker, a.Weapon) > 0) return;   // a reach weapon keeps clear of the flames
        var dice = Text(w, armour, "FlareDice").Split('d');
        if (dice.Length != 2 || !int.TryParse(dice[0], out int n) || !int.TryParse(dice[1], out int faces) || faces < 1) return;
        int damage = 0;
        for (int i = 0; i < n; i++) damage += 1 + Random.Shared.Next(faces);
        HitPoints.Damage(w, a.Attacker, wearer.Id, new Dictionary<int, int> { [Combat.CombatK.DamageFire] = damage });
        int dc = Of(w, armour, "FlareDc");
        if (dc <= 0 || a.Attacker.IsDead || w.System<Combat.CombatSystem>().SavingThrow(a.Attacker, NwRules.SaveReflex, dc, NwRules.SaveTypeFire, wearer) != 0) return;
        w.System<ForkBurning>().Ignite(a.Attacker, 1 + Random.Shared.Next(4), wearer);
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
