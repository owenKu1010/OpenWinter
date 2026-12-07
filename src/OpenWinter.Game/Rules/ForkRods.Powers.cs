using System.Numerics;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 397, second batch: the rods whose powers are the engine's (3.5 DMG p.233-240), Unique Power at will, tabletop rules only.
/// <list type="bullet">
/// <item>Metal and Mineral Detection: points to the largest mass of metal within 30 feet (notify "rod-detect" with kind "metal"). Not as the book:
/// the holder can't name one metal or mineral to look for (the largest is always shown); "metal" is weapons not of wood, armour of base AC 4 and up,
/// large and tower shields and coins; a mineral is a placeable with the string local OW_MINERAL (its name) and OW_MINERAL_MASS (pounds).</item>
/// <item>Cancellation: touch an item (or the held weapon, shield or armour of a creature, by melee touch attack): it makes a DC 23 Will save or is
/// drained of all its magic for good (<see cref="ForkItemMagic.Strip"/>), and the rod is then spent. Held, the item saves with its holder's
/// Will; lying alone, d20 + 2 + half its caster level (OW_ITEM_CL on the item, else 0). Artifacts are not drained.</item>
/// <item>Rulership: used, it dominates creatures not friendly to the holder within 120 feet, nearest first, up to 300 Hit Dice in all; those
/// of Intelligence 12 and up save (Will DC 16). Used again it lets them go. The rod lasts 500 minutes in all (item int OW_ROD_MINUTES, used
/// minutes) and then crumbles. Not done: a command against their nature breaking it.</item>
/// <item>Thunder and Lightning: a +2 rod; used, the holder chooses (<see cref="ForkPrompt.Choose"/>) Thunder (the next blow within a round
/// stuns for a round, Fortitude DC 16 negates; once a day), Lightning (the next blow within a round deals 2d6 more electricity; once a day;
/// not done: the touch-attack hit that is no hit), Thunderclap (30-foot cone toward the target, 2d6 sonic and deafened 2d6 rounds,
/// Fortitude DC 16 half and not deafened; once a day) or Thunder and Lightning (the thunderclap and a 120-foot lightning bolt, 5d6
/// electricity, Reflex DC 16 half, toward the same target; once a week, and it spends the day's thunderclap).</item>
/// </list>
/// </summary>
public static partial class ForkRods
{
    public const string MineralLocal = "OW_MINERAL", MineralMassLocal = "OW_MINERAL_MASS", ItemClLocal = "OW_ITEM_CL";
    public const string MinutesLocal = "OW_ROD_MINUTES", RulingLocal = "OW_ROD_RULING", ThunderLocal = "OW_ROD_THUNDER", SparkLocal = "OW_ROD_SPARK", DayLocal = "OW_ROD_DAY_", WeekLocal = "OW_ROD_WEEK";
    public const float MetalRange = 9.15f, RuleRange = 36.6f, ClapLength = 9.15f, BoltLength = 36.6f;
    public const int RuleMinutes = 500, RuleHitDice = 300;
    static readonly int[] Wooden = [28, 50, 61, 11, 8, 31, 45, 46, 14];   // club, quarterstaff, sling, shortbow, longbow, dart, magic staff, wand, small shield
    public static readonly string[] ThunderPowers = ["Thunder: your next blow stuns", "Lightning: your next blow sparks", "Thunderclap", "Thunder and lightning"];

    /// <summary>The engine's rods of the second batch; null for a rod that isn't one of them.</summary>
    static bool? Power(World w, Creature holder, Item rod, string effect, GameObject? target)
    {
        if (effect is not (EffectMetal or EffectCancel or EffectRule or EffectThunder or EffectAbsorb or EffectAlert or EffectFlail or EffectLordly or EffectPython or EffectImmovable or EffectSecurity or EffectFlame or EffectWonder)) return null;
        if (ForkMetaMagic.Classic(w)) { w.Output?.SendMessage(holder, "This rod is for the tabletop rules."); return false; }
        return effect switch
        {
            EffectMetal => DetectMetal(w, holder),
            EffectCancel => Cancel(w, holder, rod, target),
            EffectRule => Rule(w, holder, rod),
            EffectAbsorb or EffectAlert or EffectFlail or EffectLordly => Power2(w, holder, rod, effect, target) ?? false,
            EffectPython or EffectImmovable or EffectSecurity => Power3(w, holder, rod, effect) ?? false,
            EffectFlame or EffectWonder => Power4(w, holder, rod, effect, target) ?? false,
            _ => w.Output != null && ForkPrompt.Choose(w, holder, "Rod of Thunder and Lightning", ThunderPowers, i => Thunder(w, holder, rod, i, target)),
        };
    }

    // ------------------------------------------------------------------ metal and mineral detection

    /// <summary>How many pounds of metal an item is (0: none).</summary>
    public static double MetalPounds(World w, Item item)
    {
        if (item.BaseItem == ItemRules.BaseItemGold) return item.StackSize / 50.0;
        bool metal = item.BaseItem == ItemRules.BaseItemArmor ? w.Inventory.Rules.BaseAC(item) >= 4
            : item.BaseItem is 56 or 57 || !Wooden.Contains(item.BaseItem) && w.Resources.TwoDA("baseitems").GetInt(item.BaseItem, "WeaponType", 0) > 0;
        return metal ? w.Inventory.Rules.WeightTenths(item) / 10.0 : 0;
    }

    /// <summary>The masses of metal (and marked minerals) within 30 feet, the largest first: notify "rod-detect" {kind "metal", count, nearest, list:[{id, bearing, distance, mass, mineral}]}.</summary>
    public static bool DetectMetal(World w, Creature holder)
    {
        var found = new List<(GameObject O, double Mass, string Mineral)>();
        foreach (var o in holder.Area?.Objects ?? [])
        {
            if (o == holder || o.IsDestroyed || Vector3.Distance(o.Position, holder.Position) > MetalRange) continue;
            double mass = o is Item ground ? MetalPounds(w, ground) : w.Inventory.AllItems(o).Sum(i => MetalPounds(w, i));
            string mineral = o.Locals.Strings.GetValueOrDefault(MineralLocal) ?? "";
            if (mineral.Length > 0) mass += o.Locals.Ints.GetValueOrDefault(MineralMassLocal);
            if (mass > 0) found.Add((o, mass, mineral));
        }
        var list = found.OrderByDescending(f => f.Mass).Select(f =>
        {
            var d = f.O.Position - holder.Position;
            return new { id = f.O.Id, bearing = (int)Math.Round((Math.Atan2(d.X, d.Y) * 180 / Math.PI + 360) % 360), distance = Math.Round(Vector3.Distance(f.O.Position, holder.Position), 1), mass = Math.Round(f.Mass, 1), mineral = f.Mineral };
        }).ToList();
        w.Output?.Notify("rod-detect", holder, new { kind = "metal", count = list.Count, nearest = list.FirstOrDefault(), list }, holder);
        w.Output?.SendMessage(holder, list.Count == 0 ? "The rod lies still: there is no metal near." : "The rod pulls toward the largest mass of metal.");
        return true;
    }

    // ------------------------------------------------------------------ cancellation

    static Item? Touched(Creature c) =>
        c.Equipment.GetValueOrDefault(EquipSlot.RightHand) ?? c.Equipment.GetValueOrDefault(EquipSlot.LeftHand) ?? c.Equipment.GetValueOrDefault(EquipSlot.Chest);

    /// <summary>The Rod of Cancellation's touch. True when the touch was made (drained or not); false with nothing to touch.</summary>
    public static bool Cancel(World w, Creature user, Item rod, GameObject? target)
    {
        var item = target as Item ?? (target is Creature c ? Touched(c) : null);
        if (item == null || item == rod || item.IsDestroyed) { w.Output?.SendMessage(user, "Touch an item, or a creature that holds one."); return false; }
        var combat = w.System<CombatSystem>();
        var holder = w.Inventory.Owner(item) as Creature;
        if (holder != null && holder != user && combat.TouchAttack(user, holder, ranged: false, feedback: true) == 0) return true;
        bool saved;
        if (ForkItemMagic.IsArtifact(w, item)) saved = true;
        else if (holder != null && holder != user) saved = combat.SavingThrow(holder, NwRules.SaveWill, 23, NwRules.SaveTypeAll, user) != 0;
        else saved = combat.Dice.Roll(20) + 2 + item.Locals.Ints.GetValueOrDefault(ItemClLocal) / 2 >= 23;
        if (saved || item.Properties.Count == 0) { w.Output?.SendMessage(user, "The item resists the rod."); return true; }
        ForkItemMagic.Strip(w, item);
        w.Output?.SendMessage(user, "The rod drains the item of its magic and turns brittle.");
        w.Destroy(rod);
        return true;
    }

    // ------------------------------------------------------------------ rulership

    /// <summary>Uses the Rod of Rulership: rules the creatures near, or lets the ruled go when it is ruling.</summary>
    public static bool Rule(World w, Creature user, Item rod)
    {
        var k = EffectConstants.Of(w);
        int dominated = k["EFFECT_TYPE_DOMINATED"];
        if (rod.Locals.Ints.GetValueOrDefault(RulingLocal) is var since and > 0)
        {
            rod.Locals.Ints[MinutesLocal] = rod.Locals.Ints.GetValueOrDefault(MinutesLocal) + (int)Math.Ceiling(Math.Max(0, w.Time - since) / 60.0);
            rod.Locals.Ints.Remove(RulingLocal);
            rod.Locals.Touch(MinutesLocal); rod.Locals.Touch(RulingLocal);
            foreach (var c in w.AllObjects.OfType<Creature>().ToList())
                foreach (var e in c.Effects.Where(e => e.Type == dominated && e.Creator == user.Id && e.Tag == RulingLocal).ToList()) w.System<EffectSystem>().Remove(c, e);
            w.Output?.SendMessage(user, "You release those you ruled.");
            return true;
        }
        int left = RuleMinutes - rod.Locals.Ints.GetValueOrDefault(MinutesLocal);
        if (left <= 0) { w.Output?.SendMessage(user, "The rod crumbles to dust."); w.Destroy(rod); return false; }
        var combat = w.System<CombatSystem>();
        int hd = 0, ruled = 0;
        foreach (var c in (user.Area?.Objects.OfType<Creature>() ?? []).Where(c => c != user && !c.IsDead && !c.IsDestroyed && Vector3.Distance(c.Position, user.Position) <= RuleRange && !w.Factions.IsFriendOf(c, user))
                     .OrderBy(c => Vector3.Distance(c.Position, user.Position)).ToList())
        {
            int its = Math.Max(1, c.TotalLevel);
            if (hd + its > RuleHitDice) continue;
            hd += its;
            if (CreatureRules.AbilityScore(w, c, NwRules.AbilityInt) >= 12 && combat.SavingThrow(c, NwRules.SaveWill, 16, NwRules.SaveTypeMind, user) != 0) continue;
            w.System<EffectSystem>().Apply(new Effect { Type = dominated, SubType = k.Magical, Creator = user.Id, SpellId = -1, Tag = RulingLocal }, k.Temporary, c, left * 60f);
            ruled++;
        }
        rod.Locals.Ints[RulingLocal] = Math.Max(1, (int)w.Time);
        rod.Locals.Touch(RulingLocal);
        w.Output?.SendMessage(user, $"Creatures bow to your rule: {ruled}.");
        return true;
    }

    // ------------------------------------------------------------------ thunder and lightning

    static bool Spent(World w, Item rod, string power) => rod.Locals.Ints.GetValueOrDefault(DayLocal + power, -1) == (int)w.Clock.DayNumber;

    static void Spend(World w, Item rod, string power)
    {
        if (w.Inventory.Owner(rod) is Creature holder && ForkCheat.NoCost(holder)) return;
        rod.Locals.Ints[DayLocal + power] = (int)w.Clock.DayNumber;
        rod.Locals.Touch(DayLocal + power);
    }

    /// <summary>The chosen power of the Rod of Thunder and Lightning (0 thunder, 1 lightning, 2 thunderclap, 3 thunder and lightning); false when it was spent.</summary>
    public static bool Thunder(World w, Creature user, Item rod, int power, GameObject? target)
    {
        if (rod.IsDestroyed || w.Inventory.Owner(rod) != user) return false;
        string[] keys = ["thunder", "spark", "clap", "clap"];
        if (power is < 0 or > 3 || Spent(w, rod, keys[power])
            || power == 3 && rod.Locals.Ints.GetValueOrDefault(WeekLocal) > (int)w.Clock.DayNumber)
        {
            w.Output?.SendMessage(user, "That power of the rod is spent for now.");
            return false;
        }
        Spend(w, rod, keys[power]);
        if (power < 2)
        {
            rod.Locals.Ints[power == 0 ? ThunderLocal : SparkLocal] = (int)w.Time + 6;
            rod.Locals.Touch(power == 0 ? ThunderLocal : SparkLocal);
            w.Output?.SendMessage(user, power == 0 ? "The rod rumbles: strike within the round." : "The rod crackles: strike within the round.");
            return true;
        }
        var dir = Toward(user, target);
        Clap(w, user, dir);
        if (power == 3)
        {
            rod.Locals.Ints[WeekLocal] = (int)w.Clock.DayNumber + 7;
            rod.Locals.Touch(WeekLocal);
            Bolt(w, user, dir);
        }
        return true;
    }

    static Vector2 Toward(Creature c, GameObject? target)
    {
        var way = target != null && target != c ? new Vector2(target.Position.X - c.Position.X, target.Position.Y - c.Position.Y) : Vector2.Zero;
        double a = c.Facing * Math.PI / 180;
        return way.LengthSquared() > 0.01f ? Vector2.Normalize(way) : new Vector2((float)Math.Cos(a), (float)Math.Sin(a));
    }

    /// <summary>The creatures in a cone (a quarter circle) or a 5-foot line from the creature along the way.</summary>
    static List<Creature> Within(Creature c, Vector2 dir, float length, bool cone)
    {
        var spot = new Vector2(c.Position.X, c.Position.Y);
        return (c.Area?.Objects.OfType<Creature>() ?? []).Where(o =>
        {
            if (o == c || o.IsDead || o.IsDestroyed) return false;
            var rel = new Vector2(o.Position.X, o.Position.Y) - spot;
            float along = Vector2.Dot(rel, dir);
            if (along < -0.3f || along > length + 0.3f) return false;
            return cone ? rel.Length() <= length + 0.3f && (rel.LengthSquared() < 0.01f || Math.Acos(Math.Clamp(along / rel.Length(), -1f, 1f)) <= Math.PI / 4)
                        : Math.Abs(dir.X * rel.Y - dir.Y * rel.X) <= 0.76f + 0.3f;
        }).ToList();
    }

    static void Clap(World w, Creature user, Vector2 dir)
    {
        var combat = w.System<CombatSystem>();
        var k = EffectConstants.Of(w);
        foreach (var t in Within(user, dir, ClapLength, cone: true))
        {
            bool saved = combat.SavingThrow(t, NwRules.SaveFort, 16, NwRules.SaveTypeSonic, user) != 0;
            int damage = combat.Dice.Roll(2, 6);
            HitPoints.Damage(w, t, user.Id, saved ? damage / 2 : damage, CombatK.DamageSonic);
            if (!saved && !t.IsDead)
                w.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_DEAF"], SubType = k.Magical, Creator = user.Id, SpellId = -1 }, k.Temporary, t, combat.Dice.Roll(2, 6) * 6f);
        }
    }

    static void Bolt(World w, Creature user, Vector2 dir)
    {
        var combat = w.System<CombatSystem>();
        foreach (var t in Within(user, dir, BoltLength, cone: false))
        {
            int damage = SpellDefense.ReflexAdjustedDamage(w, combat.Dice.Roll(5, 6), t, 16, NwRules.SaveTypeElectricity, user);
            if (damage > 0) HitPoints.Damage(w, t, user.Id, damage, CombatK.DamageElectrical);
        }
    }

    /// <summary>A blow of the Rod of Thunder and Lightning with Thunder or Lightning armed.</summary>
    static void Strike(World w, AttackContext a, Item rod, Creature t)
    {
        var k = EffectConstants.Of(w);
        if (rod.Locals.Ints.TryGetValue(ThunderLocal, out int thunder) && thunder >= (int)w.Time)
        {
            rod.Locals.Ints.Remove(ThunderLocal); rod.Locals.Touch(ThunderLocal);
            if (w.System<CombatSystem>().SavingThrow(t, NwRules.SaveFort, 16, NwRules.SaveTypeSonic, a.Attacker) == 0)
                w.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_STUNNED"], SubType = k.Magical, Creator = a.Attacker.Id, SpellId = -1 }, k.Temporary, t, 6f);
        }
        if (rod.Locals.Ints.TryGetValue(SparkLocal, out int spark) && spark >= (int)w.Time)
        {
            rod.Locals.Ints.Remove(SparkLocal); rod.Locals.Touch(SparkLocal);
            if (!t.IsDead) HitPoints.Damage(w, t, a.Attacker.Id, a.Dice.Roll(2, 6), CombatK.DamageElectrical);
        }
    }
}
