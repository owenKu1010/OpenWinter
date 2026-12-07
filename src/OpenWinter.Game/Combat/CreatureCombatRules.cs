using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Combat;

/// <summary>What baseitems.2da says about a weapon (or the unarmed strike, BaseItem -1).</summary>
public sealed record WeaponStats
{
    public int BaseItem = -1;
    /// <summary>The row of fork_weapons.2da the item is of (request 480; its figures are already in the dice, critical and type), or -1.</summary>
    public int KindRow = -1;
    /// <summary>Which of a weapon's "a或b" choices the wielder uses (the item int OW_WEAPON_MODE, 0 the first); -1 the last, the strongest.</summary>
    public int Mode = -1;
    public int NumDice, Die;
    /// <summary>Threat range size (1 = 20 only, 2 = 19-20, ...).</summary>
    public int CritThreat = 1;
    public int CritMult = 2;
    /// <summary>baseitems WeaponType: 1 piercing, 2 bludgeoning, 3 slashing, 4 piercing+slashing, 5 bludgeoning+piercing (6 bludgeoning+slashing, only from fork_weapons).</summary>
    public int Type = 2;
    public int Size;
    public int Wield;
    public bool Ranged, Thrown, Creature, Unarmed;
    /// <summary>baseitems AmmunitionType: 1 arrow, 2 bolt, 3 bullet, 4 dart, 5 shuriken, 6 throwing axe.</summary>
    public int AmmoType;
    /// <summary>Base item of the ammunition a launcher fires (baseitems RangedWeapon).</summary>
    public int AmmoBaseItem = -1;
    public int Focus = -1, EpicFocus = -1, Spec = -1, EpicSpec = -1, ImprovedCritical = -1, Overwhelming = -1, Devastating = -1, OfChoice = -1;
    public float PreferredDistance = 1.0f;
    public int[] ProficiencyFeats = Array.Empty<int>();
    /// <summary>baseitems WeaponFinesseMinimumCreatureSize (-1 when blank); <see cref="FinesseColumn"/> says whether the table has it.</summary>
    public int FinesseSize = -1;
    public bool FinesseColumn;
    /// <summary>baseitems IsMonkWeapon.</summary>
    public bool Monk;
    public bool IsCrossbow => Wield == CombatK.WieldCrossbow;
    public bool IsBow => Wield == CombatK.WieldBow;
    public bool IsDouble => Wield == CombatK.WieldDouble;
}

/// <summary>
/// The D&amp;D 3.x rules of the original engine for weapon attacks: attack bonus, armour class against
/// an attacker, concealment, critical hits and damage. Numbers come from baseitems.2da, feat.2da,
/// ruleset.2da and the item property tables, so modules that change those see the change here.
/// </summary>
public sealed partial class CreatureCombatRules : ICombatRules
{
    readonly World _w;
    static readonly ConditionalWeakTable<TwoDA, Dictionary<int, WeaponStats>> StatsCache = new();
    readonly Dictionary<string, Item?> _virtualAmmo = new(StringComparer.OrdinalIgnoreCase);

    public CreatureCombatRules(World world) { _w = world; }

    WeaponRuleOverrides? _overrides;
    /// <summary>Weapon rules changed at run time (NWNX_Weapon).</summary>
    public WeaponRuleOverrides Overrides => _overrides ??= _w.System<CombatSystem>().WeaponOverrides;

    /// <summary>The feat baseitems.2da names for a weapon, or -1.</summary>
    static int TableFeat(WeaponStats s, WeaponFeat kind) => kind switch
    {
        WeaponFeat.Focus => s.Focus,
        WeaponFeat.EpicFocus => s.EpicFocus,
        WeaponFeat.Specialization => s.Spec,
        WeaponFeat.EpicSpecialization => s.EpicSpec,
        WeaponFeat.ImprovedCritical => s.ImprovedCritical,
        WeaponFeat.OverwhelmingCritical => s.Overwhelming,
        WeaponFeat.DevastatingCritical => s.Devastating,
        WeaponFeat.WeaponOfChoice => s.OfChoice,
        _ => -1,
    };

    /// <summary>
    /// The creature has a weapon feat for this weapon: the baseitems.2da one or any other the module gave the base
    /// item. Several count once (parity suite nwnx_weapon: Weapon Focus twice is +1).
    /// </summary>
    public bool HasWeaponFeat(Creature c, WeaponStats s, WeaponFeat kind)
    {
        if (Has(c, TableFeat(s, kind))) return true;
        if (s.Unarmed) return false;
        foreach (int f in Overrides.Feats(s.BaseItem, kind)) if (Has(c, f)) return true;
        return SoulbowRules.HasMindBladeFeat(_w, c, s.BaseItem, kind) || SoulknifeRules.HasBladeFeat(_w, c, s.BaseItem, kind);
    }

    TwoDA BaseItems => _w.Resources.TwoDA("baseitems");
    int RI(string label, int fallback) => Ruleset.Int(_w, label, fallback);
    float RF(string label, float fallback) => Ruleset.Float(_w, label, fallback);
    bool Has(Creature c, int feat) => feat >= 0 && CreatureRules.HasFeat(_w, c, feat, ignoreUses: true);
    static bool HasEffect(GameObject o, int type) => CombatVision.Has(o, type);
    int Mod(Creature c, int ability) => CreatureRules.AbilityModifier(_w, c, ability);

    /// <summary>Strength behind a blow: an unarmed one by a creature with arcane hands is the hands' (Rules.ForkBeholder).</summary>
    int StrMod(AttackContext a) => a.Unarmed && !a.Ranged
        && Rules.ForkBeholder.HandStrengthModifier(_w, a.Attacker) is int hands ? hands : Mod(a.Attacker, NwRules.AbilityStr);

    // ------------------------------------------------------------------ weapons

    static readonly WeaponStats UnarmedStats = new()
    {
        BaseItem = -1, Unarmed = true, Type = 2, CritThreat = 1, CritMult = 2, Size = 0, PreferredDistance = 1.0f,
        Focus = CombatK.FeatWeaponFocusUnarmed, EpicFocus = CombatK.FeatEpicWeaponFocusUnarmed,
        Spec = CombatK.FeatWeaponSpecializationUnarmed, EpicSpec = CombatK.FeatEpicWeaponSpecializationUnarmed,
        ImprovedCritical = CombatK.FeatImprovedCriticalUnarmed, Overwhelming = CombatK.FeatEpicOverwhelmingCriticalUnarmed,
        Devastating = CombatK.FeatEpicDevastatingCriticalUnarmed,
    };

    /// <summary>baseitems.2da data for a weapon; the unarmed strike for null.</summary>
    public WeaponStats Stats(Item? weapon) => weapon == null ? UnarmedStats : ForkArmorSpikes.Is(_w, weapon) ? ForkArmorSpikes.Stats() : ForkShieldBash.Stats(_w, ForkWeaponStats.Of(_w, weapon, Stats(weapon.BaseItem)), weapon);

    public WeaponStats Stats(int baseItem)
    {
        if (baseItem < 0) return UnarmedStats;
        var bi = BaseItems;
        var cache = StatsCache.GetValue(bi, _ => new Dictionary<int, WeaponStats>());
        lock (cache)
        {
            if (cache.TryGetValue(baseItem, out var s)) return ForkShieldBash.Stats(_w, s);
            int Feat(string col) => bi.ColumnIndex(col) >= 0 && !bi.IsEmpty(baseItem, col) ? bi.GetInt(baseItem, col, -1) : -1;
            int wield = bi.GetInt(baseItem, "WeaponWield", 0);
            bool ranged = !bi.IsEmpty(baseItem, "RangedWeapon");
            var prof = new List<int>();
            for (int i = 0; i < 5; i++) { int f = Feat("ReqFeat" + i); if (f >= 0) prof.Add(f); }
            s = new WeaponStats
            {
                BaseItem = baseItem,
                NumDice = bi.GetInt(baseItem, "NumDice", 0),
                Die = bi.GetInt(baseItem, "DieToRoll", 0),
                CritThreat = Math.Max(1, bi.GetInt(baseItem, "CritThreat", 1)),
                CritMult = Math.Max(1, bi.GetInt(baseItem, "CritHitMult", 2)),
                Type = bi.GetInt(baseItem, "WeaponType", 2),
                Size = bi.GetInt(baseItem, "WeaponSize", 0),
                Wield = wield,
                Ranged = ranged,
                Thrown = ranged && wield == CombatK.WieldThrown,
                Creature = wield == CombatK.WieldCreature,
                AmmoType = bi.GetInt(baseItem, "AmmunitionType", 0),
                AmmoBaseItem = ranged ? bi.GetInt(baseItem, "RangedWeapon", -1) : -1,
                Focus = Feat("WeaponFocusFeat"), EpicFocus = Feat("EpicWeaponFocusFeat"),
                Spec = Feat("WeaponSpecializationFeat"), EpicSpec = Feat("EpicWeaponSpecializationFeat"),
                ImprovedCritical = Feat("WeaponImprovedCriticalFeat"), Overwhelming = Feat("EpicWeaponOverwhelmingCriticalFeat"),
                Devastating = Feat("EpicWeaponDevastatingCriticalFeat"), OfChoice = Feat("WeaponOfChoiceFeat"),
                PreferredDistance = bi.GetFloat(baseItem, "PrefAttackDist", 1.0f),
                ProficiencyFeats = prof.ToArray(),
                FinesseColumn = bi.ColumnIndex("WeaponFinesseMinimumCreatureSize") >= 0,
                FinesseSize = bi.ColumnIndex("WeaponFinesseMinimumCreatureSize") >= 0 && !bi.IsEmpty(baseItem, "WeaponFinesseMinimumCreatureSize")
                    ? bi.GetInt(baseItem, "WeaponFinesseMinimumCreatureSize", -1) : -1,
                Monk = bi.ColumnIndex("IsMonkWeapon") >= 0 ? bi.GetInt(baseItem, "IsMonkWeapon", 0) != 0 : baseItem == CombatK.BaseKama,
            };
            cache[baseItem] = s;
            return ForkShieldBash.Stats(_w, s);
        }
    }

    /// <summary>A held item that attacks: a ranged weapon or anything with a weapon type (shields and torches have type 0).</summary>
    public bool IsWeapon(Item? item) => item != null && (Stats(item).Ranged || BaseItems.GetInt(item.BaseItem, "WeaponType", 0) > 0);

    /// <summary>Request 553: the weapons a four-armed creature holds in its second pair of hands that it can strike with (a shooter only when one hand holds it).</summary>
    List<Item> ExtraHeld(Creature c) =>
        ForkArms.Held(_w, c).Where(i => IsWeapon(i) && (!Stats(i).Ranged || ForkWeaponRange.OneHanded(_w, i.BaseItem))).ToList();

    /// <summary>Request 553: the second pair's weapons besides the one the creature fights with in its main hand: each strikes once a round, as an off-hand attack.</summary>
    public List<Item> Extras(Creature c)
    {
        var (main, off, _) = Weapons(c);
        return ExtraHeld(c).Where(i => i != main && i != off).ToList();
    }

    /// <summary>The creature's weapons: main hand (null = unarmed), off hand (a second weapon, a double weapon's other end, or a shield that bashes), creature weapons.</summary>
    public (Item? Main, Item? Off, List<Item> CreatureWeapons) Weapons(Creature c)
    {
        var right = c.Equipment.GetValueOrDefault(EquipSlot.RightHand);
        var left = c.Equipment.GetValueOrDefault(EquipSlot.LeftHand);
        Item? main = IsWeapon(right) ? right : null;
        Item? off = null;
        // A shooter held in one hand (ForkWeaponRange) goes in either, beside a weapon or another of its kind.
        bool leftArmed = IsWeapon(left) && (!Stats(left!).Ranged || ForkWeaponRange.OneHanded(_w, left!.BaseItem));
        if (main != null && (!Stats(main).Ranged || ForkWeaponRange.OneHanded(_w, main.BaseItem)))
        {
            if (Stats(main).IsDouble) off = main;
            else if (leftArmed) off = left;
            else if (ForkShieldBash.Bashing(_w, c, left)) off = left;
        }
        else if (main == null && leftArmed) main = left; // weapon only in the left hand
        else if (main == null && right == null && ForkShieldBash.Bashing(_w, c, left)) off = left; // a bare hand and a shield that bashes
        // Request 632: armour spikes take the off hand's attack when nothing else has it (a melee weapon or a bare right hand in front).
        if (off == null && (main != null ? !Stats(main).Ranged : right == null) && ForkArmorSpikes.OffHand(_w, c) is { } spikes) off = spikes;
        // Request 553: a four-armed creature with nothing in its first pair of hands fights with the second pair's first weapon.
        if (main == null && off == null && ExtraHeld(c) is { Count: > 0 } held) main = held[0];
        if (ForkHiddenBlade.StandIn(_w, c, main) is { } blade) main = blade;   // request 516: a blade got out of its hiding place
        var creature = new List<Item>();
        if (main == null && c.Locals.Ints.GetValueOrDefault(Rules.ForkForms.NoNaturalLocal) == 0 && !Rules.ForkTemplates.NoOldNatural(c))   // request 446: a form without its own claws and bite; 780: a template
            foreach (int slot in new[] { EquipSlot.CreatureRight, EquipSlot.CreatureLeft, EquipSlot.CreatureBite })
                // A creature that sang a spell this round can't bite (Rules.ForkBeholder).
                if (c.Equipment.TryGetValue(slot, out var cw) && !(slot == EquipSlot.CreatureBite && Rules.ForkBeholder.Sang(_w, c))) creature.Add(cw);
        return (main, off, creature);
    }

    /// <summary>
    /// Monks fighting unarmed (or with a monk weapon: baseitems IsMonkWeapon, or a base item a module named) without
    /// armour or shield use the monk attack progression.
    /// </summary>
    public bool MonkProgression(Creature c, Item? main)
    {
        if (CreatureRules.EffectiveClassLevel(c, NwRules.ClassMonk) <= 0) return false;
        if (main != null && !Stats(main).Monk && !Overrides.MonkWeapons.Contains(main.BaseItem)) return false;
        return CreatureRules.ArmourBaseAC(_w, c) == 0 && CreatureRules.ShieldBaseAC(_w, c) == 0;
    }

    bool InMode(Creature c, int mode) => c.ActionModes.Contains(mode);

    public bool FlurryActive(Creature c, Item? main) =>
        InMode(c, CombatK.ModeFlurry)
        && ((Has(c, CombatK.FeatFlurryOfBlows) && MonkProgression(c, main)) || ForkClassRules.StrikesFlurry(_w, c, main));

    public bool RapidShotActive(Creature c, Item? main) =>
        InMode(c, CombatK.ModeRapidShot) && Has(c, CombatK.FeatRapidShot) && main != null && Stats(main).Ranged && !Stats(main).IsCrossbow;

    public bool DirtyFightingActive(Creature c) => InMode(c, CombatK.ModeDirtyFighting) && Has(c, CombatK.FeatDirtyFighting);

    /// <summary>Iterative attack penalty per extra attack (ruleset.2da; 0 = none). The 传奇攻击次数 mod drops the monk progression.</summary>
    public int IterativePenalty(Creature c, Item? main) => !_w.EpicAttackProgression && MonkProgression(c, main)
        ? RI("MULTIPLE_ATTACKS_BAB_PENALTY_MULTIPLIER_MONK", 3)
        : RI("MULTIPLE_ATTACKS_BAB_PENALTY_MULTIPLIER", 5);

    // ------------------------------------------------------------------ the round

    /// <summary>Creature local int: attacks a round it has beyond its base attack bonus, haste and the rest (request 393, E19; tabletop rules only).</summary>
    public const string ExtraAttackLocal = "OW_EXTRA_ATTACK";

    public IReadOnlyList<PlannedAttack> PlanRound(Creature c)
    {
        var plan = PlanBaseRound(c);
        // Natural weapons that are one or the other (request 376): the target is the one it is fighting.
        if (plan.Any(p => p.Weapon != null && p.Weapon.Locals.Ints.ContainsKey(NaturalWeapons.AltLocal)))
        {
            uint t = _w.System<CombatSystem>().AttemptedTarget(c);
            plan = NaturalWeapons.Alternatives(_w, c, plan.ToList(), t != GameObject.InvalidId ? _w.Get(t) as Creature : null);
        }
        // Rake (request 340): the grappler's two hind-claw attacks come after the round's own.
        if (NaturalWeapons.Rake(_w, c, onlyHolding: true) is { Count: > 0 } rake) return plan.Concat(rake).ToList();
        return plan;
    }

    IReadOnlyList<PlannedAttack> PlanBaseRound(Creature c)
    {
        CreatureRules.EnsureInit(_w, c);
        var list = new List<PlannedAttack>();
        if (InMode(c, CombatK.ModeParry)) return list; // parrying: only ripostes
        var (main, off, cw) = Weapons(c);
        var ms = Stats(main);
        int count = CreatureRules.AttacksPerRound(_w, c);
        int step = Math.Max(0, IterativePenalty(c, main));
        if (ms.IsCrossbow && !Has(c, CombatK.FeatRapidReload)) count = Math.Min(count, Math.Max(1, RI("CROSSBOW_ATTACKS", 1)));
        // Tabletop rules: loading as a move or full-round action leaves one shot a round, with Rapid Reload or without.
        if (ForkWeapons.ReloadCost(_w, c, main) >= ForkWeapons.ReloadMove) count = Math.Min(count, 1);

        // Haste (effect or item property) and slow cancel each other out; slowed creatures attack once (SLOWED_ATTACKS is a count).
        bool hasted = CreatureRules.IsHasted(c), slowed = CreatureRules.IsSlowed(c);
        int extra = 0;
        if (hasted) extra += RI("HASTED_BONUS_ATTACKS", 1);
        else if (KensaiRules.Speed(_w, c, main) || SoulbowRules.Speed(_w, c, main) || OpenWinter.Game.Rules.ForkRelicEffects.Speed(_w, c, main)) extra++;   // request 598: SpeedHalf
        if (slowed) count = Math.Max(1, RI("SLOWED_ATTACKS", 1));
        int modify = 0;
        foreach (var e in c.Effects) if (e.Type == CombatK.EffectModifyAttacks) modify += e.Ints[0];
        // EffectModifyAttacks gives at most five, or the creature's own limit (NWNX_Creature_SetMaximumBonusAttacks).
        int maxBonus = c.Overrides?.MaxBonusAttacks ?? 5;
        // A negative one takes extra attacks away (nwserver nwnx_creature_combat: -1 beside haste leaves one attack).
        extra += Math.Min(modify, maxBonus);
        if (main == null) extra += BrawlerRules.ExtraAttacks(_w, c, cw.Count(x => !NaturalWeapons.IsUnarmedStrike(_w, x)));
        if (RapidShotActive(c, main)) extra++;
        if (FlurryActive(c, main)) extra++;
        // Request 393 (E19): the creature local int OW_EXTRA_ATTACK gives that many more attacks a round (tabletop rules), at the extra attacks' penalties.
        if (ForkClassRules.Pnp(_w)) extra += Math.Max(0, c.Locals.Ints.GetValueOrDefault(ExtraAttackLocal));
        extra += ForkRage.ExtraAttacks(_w, c);                              // request 401: fork_rage ExtraAttack
        bool dirty = DirtyFightingActive(c);
        if (dirty) { count = Math.Max(1, RI("DIRTY_FIGHTING_NUM_ATTACKS_PER_ROUND", 1)); extra = 0; }
        // Request 776: without Quick Draw the next thrown weapon has to be drawn, which a round of attacks has no time for.
        bool drawLimited = ms.Thrown && ForkQuickDraw.OneThrowARound(_w, c, main);
        if (drawLimited) { count = 1; extra = 0; }
        // A phase arrow takes the whole round.
        if (SoulbowRules.Phasing(_w, c, main)) { count = 1; extra = 0; }
        // A mind blade is thrown as a standard action, until Multiple Throw.
        bool oneThrow = SoulknifeRules.OneThrow(_w, c, main);
        if (oneThrow) { count = 1; extra = 0; off = null; }
        // With Multiple Throw a blade shaped as two throws from the off hand too.
        if (SoulknifeRules.PairedThrow(_w, c, main)) off = main;

        if (NaturalWeapons.Round(_w, this, c, Math.Clamp(extra, 0, Math.Max(5, maxBonus)), single: slowed || dirty || oneThrow) is { } natural) return natural;
        var fist = NaturalWeapons.Fist(_w, this, c);                      // a slam struck like a weapon
        if (NaturalWeapons.Slots(_w, c, cw, Math.Clamp(extra, 0, Math.Max(5, maxBonus)), single: slowed || dirty) is { } slots) return slots;
        Item? Pick(int i) => cw.Count > 0 ? cw[i % cw.Count] : main ?? fist;
        for (int i = 0; i < count; i++) list.Add(new PlannedAttack { Weapon = Pick(i), Penalty = i * step });
        if (cw.Count > 0 && !slowed && !dirty && !oneThrow)
        {
            NaturalWeapons.Again(_w, c, list, cw[0]);   // 280
            NaturalWeapons.Limbs(_w, c, list);          // 719
            NaturalWeapons.BesideSlots(_w, c, list);    // 735-4
        }
        // Extra attacks (haste, EffectModifyAttacks, flurry, rapid shot) have their own iterative penalties and come after
        // the normal ones, as in the original (nwnx_damage: a hasted fighter's third swing is its extra attack).
        list.AddRange(Enumerable.Range(0, Math.Clamp(extra, 0, Math.Max(5, maxBonus)))
            .Select(i => new PlannedAttack { Weapon = Pick(i), Extra = true, Penalty = i * step }));
        if (off != null && !dirty)
        {
            // A crossbow without Rapid Reload is shot as often as CROSSBOW_ATTACKS says, in either hand.
            bool often = !Stats(off).IsCrossbow || Has(c, CombatK.FeatRapidReload) || RI("CROSSBOW_ATTACKS", 1) > 1;
            int offCount = often && Has(c, CombatK.FeatImprovedTwoWeaponFighting) ? 2 : 1;
            bool matched = false;
            if (often) (offCount, matched) = ForkTwoWeapon.OffAttacks(_w, c, offCount, count);     // request 272
            if (Stats(off).Thrown && ForkQuickDraw.OneThrowARound(_w, c, off)) offCount = 1;     // request 776
            for (int i = 0; i < offCount; i++)
                list.Add(new PlannedAttack { Weapon = off, OffHand = true, Penalty = i * (matched ? step : Math.Max(step, 5)) });
        }
        if (!dirty && !oneThrow)
            foreach (var more in Extras(c))   // request 553: each weapon of the second pair of hands strikes once
                list.Add(new PlannedAttack { Weapon = more, OffHand = true });
        if (!slowed && !dirty && !oneThrow && !FlurryActive(c, main))
        {
            list.AddRange(NaturalWeapons.SlotsBesideHeld(_w, this, c));
            list.AddRange(NaturalWeapons.Beside(_w, this, c));
        }
        return list;
    }

    // ------------------------------------------------------------------ context

    public AttackContext Context(Creature attacker, GameObject target, Item? weapon, bool offHand, IDice dice)
    {
        var s = Stats(weapon);
        var a = new AttackContext
        {
            World = _w, Attacker = attacker, Target = target, Dice = dice, Weapon = weapon, OffHand = offHand,
            Ranged = s.Ranged, Thrown = s.Thrown, CreatureWeapon = s.Creature,
        };
        if (a.Ranged && !a.Thrown && weapon != null) a.Ammo = AmmoFor(attacker, weapon);
        Prepare(a);
        return a;
    }

    /// <summary>Equipment slot a launcher's ammunition goes in (0 for thrown weapons, which are their own ammunition).</summary>
    public static int AmmoSlot(int ammoType) => ammoType switch
    {
        1 => EquipSlot.Arrows,
        2 => EquipSlot.Bolts,
        3 => EquipSlot.Bullets,
        _ => 0,
    };

    /// <summary>The ammunition a launcher would fire: the Unlimited Ammunition blueprint, else the equipped stack of the right kind.</summary>
    public Item? AmmoFor(Creature c, Item launcher)
    {
        var s = Stats(launcher);
        if (UnlimitedAmmo(launcher) is { } unlimited) return unlimited;
        int slot = AmmoSlot(s.AmmoType);
        if (slot == 0) return null;
        var ammo = c.Equipment.GetValueOrDefault(slot);
        if (ammo == null || ammo.IsDestroyed) return null;
        return s.AmmoBaseItem < 0 || ammo.BaseItem == s.AmmoBaseItem ? ammo : null;
    }

    /// <summary>Unlimited Ammunition: the iprp_ammocost.2da blueprint for the launcher's ammunition (cached, not in the world).</summary>
    public Item? UnlimitedAmmo(Item launcher)
    {
        var prop = launcher.Properties.FirstOrDefault(p => p.Type == CombatK.IpUnlimitedAmmo);
        if (prop == null) return null;
        var s = Stats(launcher);
        string column = s.AmmoType switch { 1 => "Arrow", 2 => "Bolt", 3 => "Bullet", _ => "" };
        if (column.Length == 0) return null;
        var resref = _w.Resources.TwoDA("iprp_ammocost").Get(Math.Max(1, prop.CostTableValue), column);
        if (resref.Length == 0) resref = _w.Resources.TwoDA("iprp_ammocost").Get(1, column);
        if (resref.Length == 0) return null;
        if (!_virtualAmmo.TryGetValue(resref, out var item)) _virtualAmmo[resref] = item = _w.Items.FromBlueprint(resref.ToLowerInvariant());
        return item;
    }

    public bool HasUnlimitedAmmo(Item launcher) => launcher.Properties.Any(p => p.Type == CombatK.IpUnlimitedAmmo);

    public void Prepare(AttackContext a)
    {
        var att = a.Attacker;
        // Request 456 item 33: a weapon marked OW_NATURAL_TOUCH (an item integer) strikes as a touch attack (a familiar's tentacle).
        if (a.Weapon is { } marked && ForkClassRules.Pnp(_w) && marked.Locals.Ints.GetValueOrDefault(ForkTouchWeapon.Local) != 0) a.Touch = true;
        if (!a.Ranged && ForkTouchWeapon.IsBlade(_w, a.Weapon)) a.Touch = true;   // request 684: a flame blade
        if (ForkNextAttack.Touches(att, a.Target, _w)) a.Touch = true;   // request 596 item 1: OW_NEXT_ATTACK|TOUCH
        a.Distance = Vector2.Distance(new(att.Position.X, att.Position.Y), new(a.Target.Position.X, a.Target.Position.Y));
        a.TargetUnseen = !CombatHooks.CanSee(_w, att, a.Target);
        if (a.Target is not Creature t) { a.AttackerUnseen = false; a.TargetDeniedDex = true; a.FlatFooted = false; a.Flanked = false; return; }
        // An attacker in darkness isn't "unseen" for the +2 and the target's Dexterity, as on nwserver.
        a.AttackerUnseen = !CombatHooks.CanSee(_w, t, att) && !(HasEffect(att, CombatK.EffectDarkness) && CombatVision.CanSee(_w, t, att, darkness: false));
        // As in the original, what the target is attacking decides: nothing (flat-footed), someone else (flanked).
        uint theirTarget = _w.System<CombatSystem>().TargetOf(t);
        a.FlatFooted = (theirTarget == GameObject.InvalidId || ForkRaceFeats.FlatFooted(_w, t)) && !LegacyAbilities.NeverFlatFooted(t);
        if (a.FlatFooted && ForkSharedWatch.Warned(_w, t)) a.FlatFooted = false;   // request 719: a mind link
        a.TargetDeniedDex = DeniedDex(t, a.AttackerUnseen, a.FlatFooted) && !CombatVision.ReadsMind(_w, t, att) || ForkClassRules.Feinted(att, t) || _w.System<CombatSystem>().GrappleDeniesDex(t, att)
            || ForkRun.LosesDex(_w, t) || ForkClimb.LosesDex(_w, t) || ForkBalance.LosesDex(_w, t) || ForkDeniedDex.Denied(_w, t);
        // Tabletop rules: by where everyone stands (ForkFlanking), melee only; the original: whom the target attacks.
        a.Flanked = ForkClassRules.Pnp(_w) && _w.Pnp(PnpRule.Positioning)
            ? !a.Ranged && FlanksByPosition(att, t) && IsFlanked(a)
            : theirTarget != GameObject.InvalidId && theirTarget != att.Id && IsFlanked(a);
        // Request 719: those mind linked aren't flanked unless every one of them is.
        if (a.Flanked && !ForkSharedWatch.Others(_w, t).All(Beset)) a.Flanked = false;
    }

    /// <summary>Whether some enemy of the creature flanks it as it stands.</summary>
    bool Beset(Creature c)
    {
        if (c.Area == null) return false;
        var combat = _w.System<CombatSystem>();
        var foes = c.Area.Objects.OfType<Creature>().Where(o => o != c && !o.IsDead && _w.Factions.IsEnemy(o, c));
        if (_w.Pnp(PnpRule.Positioning)) return foes.Any(o => combat.Threatens(o, c) && FlanksByPosition(o, c));
        uint theirs = combat.TargetOf(c);
        return theirs != GameObject.InvalidId && foes.Any(o => o.Id != theirs && combat.TargetOf(o) == c.Id);
    }

    /// <summary>
    /// Creature local location: a square beside the creature that counts as one it stands on for flanking (Improved
    /// Flanking's designated square). It counts only while in the same area, within <see cref="FlankSpotReach"/> metres of
    /// the creature and within its reach of the target.
    /// </summary>
    public const string FlankSpotLocal = "OW_FLANK_SPOT";
    public const float FlankSpotReach = 2.5f;

    static Vector2 Flat(Vector3 v) => new(v.X, v.Y);

    /// <summary>The creature's designated flanking square (<see cref="FlankSpotLocal"/>) as it can use it against the target, or null.</summary>
    Vector2? FlankSpot(Creature c, Creature target, CombatSystem combat)
    {
        if (!c.Locals.Locations.TryGetValue(FlankSpotLocal, out var spot) || c.Area == null || spot.Area != c.Area.Id) return null;
        var p = Flat(spot.Position);
        if (Vector2.Distance(p, Flat(c.Position)) > FlankSpotReach || Vector2.Distance(p, Flat(target.Position)) > combat.MeleeReach(c, target)) return null;
        return p;
    }

    /// <summary>
    /// Whether a melee attacker flanks the target by position: another creature that threatens the target stands (or has
    /// its designated square) opposite where the attacker stands, or opposite the attacker's own designated square.
    /// </summary>
    public bool FlanksByPosition(Creature att, Creature t)
    {
        if (t.Area == null) return false;
        var combat = _w.System<CombatSystem>();
        var friends = new List<ForkFlanking.Flanker>();
        foreach (var o in t.Area.Objects.OfType<Creature>())
        {
            if (o == t || o == att || o.IsDead || !combat.Threatens(o, t)) continue;
            friends.Add(new(Flat(o.Position), 1, true));
            if (FlankSpot(o, t, combat) is { } spot) friends.Add(new(spot, 1, true));
        }
        return ForkFlanking.Flanks(Flat(att.Position), 1, Flat(t.Position), friends)
            || FlankSpot(att, t, combat) is { } own && ForkFlanking.Flanks(own, 1, Flat(t.Position), friends);
    }

    /// <summary>Request 617 (MoI Rilkan Rogue's Improved Flanking: "other scale-kin who flank the same target with the rogue also get +4 instead of +2"): creature local int, how much more the flank
    /// bonus is for an ally of the same race that flanks with this creature (the number the creature's own <see cref="FlankExtraLocal"/> gives itself; 2 = +4). Tabletop rules, flanking by position only.</summary>
    public const string FlankAllyExtraLocal = "OW_FLANK_ALLY_EXTRA";

    /// <summary>The extra flank bonus the attacker gets from a same-race creature that flanks the target with it and has <see cref="FlankAllyExtraLocal"/> (the largest; 0: none).</summary>
    public int AllyFlankExtra(Creature att, Creature t)
    {
        if (t.Area == null || !ForkClassRules.Pnp(_w) || !_w.Pnp(PnpRule.Positioning)) return 0;
        var combat = _w.System<CombatSystem>();
        int race = ForkRaceOverlay.TraitRace(att), best = 0;
        foreach (var o in t.Area.Objects.OfType<Creature>())
        {
            if (o == t || o == att || o.IsDead || ForkRaceOverlay.TraitRace(o) != race || !combat.Threatens(o, t)) continue;
            int extra = o.Locals.Ints.GetValueOrDefault(FlankAllyExtraLocal);
            if (extra > best && ForkFlanking.Flanks(Flat(att.Position), 1, Flat(t.Position), [new ForkFlanking.Flanker(Flat(o.Position), 1, true)])) best = extra;
        }
        return best;
    }

    /// <summary>
    /// The target loses its Dexterity bonus to AC: it can't see the attacker, or it's flat-footed (not attacking
    /// anyone, even while being attacked). Uncanny Dodge keeps it. Being paralysed, stunned or asleep doesn't matter
    /// in the original.
    /// </summary>
    public bool DeniedDex(Creature t, bool attackerUnseen, bool flatFooted)
    {
        if (ForkTurning.Cowering(t)) return true;   // rebuked undead cower (PH p.159), Uncanny Dodge or not
        if (!attackerUnseen && !flatFooted) return false;
        return !CombatVision.UncannyDodge(_w, t);
    }

    /// <summary>
    /// Flanking, for a target attacking someone else: wherever that is, as in the original. Ranged attacks only
    /// within MAX_RANGED_FLANK_ATTACK_DISTANCE. Improved Uncanny Dodge prevents it unless the attacker has
    /// FLANK_LEVEL_RANGE more rogue levels.
    /// </summary>
    /// <summary>Creature local int: 1 = can't be flanked (no flanking bonus, no sneak attack for flanking).</summary>
    public const string NoFlankLocal = "OW_NO_FLANK";

    /// <summary>Request 617 (improved flanking): creature local int, points added to the flanking bonus it gets when it attacks a flanked foe (+2 more makes the +4). Tabletop rules only.</summary>
    public const string FlankExtraLocal = "OW_FLANK_EXTRA";

    public bool IsFlanked(AttackContext a)
    {
        if (a.Target is not Creature t) return false;
        if (a.Ranged && a.Distance > RF("MAX_RANGED_FLANK_ATTACK_DISTANCE", 10f)) return false;
        if (t.Locals.Ints.GetValueOrDefault(NoFlankLocal) != 0) return false;   // Ubiquitous Vision: never flanked
        if (CombatVision.ImprovedUncannyDodge(_w, t))
        {
            // Tabletop rules: the levels of every class that gave Uncanny Dodge count; the original counts rogue and barbarian.
            int theirs = ForkClassRules.Pnp(_w) && ForkClassRules.UncannyDodgeSources(_w, t).Levels is > 0 and var stacked
                ? stacked : CreatureRules.EffectiveClassLevel(t, NwRules.ClassRogue) + CreatureRules.EffectiveClassLevel(t, NwRules.ClassBarbarian)
                    + CreatureRules.EffectiveClassLevel(t, NwRules.ClassDwarvenDefender);
            if (CreatureRules.EffectiveClassLevel(a.Attacker, NwRules.ClassRogue) < theirs + RI("FLANK_LEVEL_RANGE", 4)) return false;
        }
        return true;
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>Numeric value of an item property's cost table row ("Value" column, else the row).</summary>
    int Value(ItemProperty ip) => CreatureRules.PropertyValue(_w, ip);

    static IEnumerable<ItemProperty> Props(Item? item)
    {
        if (item == null) yield break;
        foreach (var p in item.Properties) if (p.Valid && Inventory.ItemPropertyEffects.Active(p)) yield return p;
    }

    /// <summary>A weapon's properties as this attack uses them (one end of a double weapon whose ends differ).</summary>
    public IEnumerable<ItemProperty> Props(AttackContext a, Item? item) =>
        (item == null ? [] : ForkClassRules.EndProperties(_w, a.Attacker, item, a.OffHand, a.ExtraAttack)).Concat(KensaiRules.FistProperties(a)).Concat(OpenWinter.Game.Rules.ForkMagicFang.Properties(a)).Concat(SoulbowRules.Properties(a, item)).Concat(SoulknifeRules.Properties(a, item));

    /// <summary>The item whose weapon properties (enhancement, attack and damage bonuses, keen) an attack uses: the weapon, or gloves for an unarmed strike.</summary>
    public Item? WeaponItem(AttackContext a) => a.Weapon ?? (a.Attacker.Equipment.GetValueOrDefault(EquipSlot.Arms) is { BaseItem: CombatK.BaseGloves } g ? g : null);

    /// <summary>Best enhancement bonus of the attack's weapon against the target (enhancement and enhancement-versus properties) less decreases.</summary>
    public int Enhancement(AttackContext a)
    {
        int best = 0, penalty = 0;
        foreach (var p in Props(a, WeaponItem(a)))
        {
            switch (p.Type)
            {
                case CombatK.IpEnhancement: best = Math.Max(best, Value(p)); break;
                case CombatK.IpEnhancementVsAlignGroup or CombatK.IpEnhancementVsRace or CombatK.IpEnhancementVsAlign:
                    if (ItemPropertyVersus.Applies(_w, p, a.Target)) best = Math.Max(best, Value(p));
                    break;
                case CombatK.IpDecreasedEnhancement: penalty += Math.Abs(Value(p)); break;
            }
        }
        if (ForkArmorSpikes.Is(_w, a.Weapon)) best = Math.Max(best, a.Weapon!.Locals.Ints.GetValueOrDefault(ForkArmorSpikes.EnhanceLocal));   // 632: the spikes' own enchantment
        // Defending: what the Kensai moved to AC comes off.
        return best - penalty + SoulbowRules.BladeBonus(a) - KensaiRules.Defended(a, best - penalty);
    }

    /// <summary>Highest arcane archer Enchant Arrow bonus (applies to arrows from bows).</summary>
    public int EnchantArrow(AttackContext a)
    {
        if (!Stats(a.Weapon).IsBow) return 0;
        int best = 0;
        foreach (var (from, to, first) in CombatK.EnchantArrowChains)
            for (int f = to; f >= from; f--)
                if (Has(a.Attacker, f)) { best = Math.Max(best, RI($"PRESTIGE_ENCHANT_ARROW_{first + f - from}_BONUS", first + f - from)); break; }
        return best;
    }

    /// <summary>The target is a favoured enemy of the attacker (ranger favoured enemy feats).</summary>
    public bool FavoredEnemy(Creature attacker, GameObject target)
    {
        if (ForkClassRules.Pnp(_w)) return ForkFavoredEnemy.Bonus(_w, attacker, target) > 0;
        // One whose type a class changed (ForkCreatureType) is the enemy of those who hunt what it became.
        return target is Creature t && FavoredEnemy(attacker, ForkCreatureType.Of(_w, t) is >= 0 and var now ? now : t.Race);
    }

    /// <summary>The race is a favoured enemy of the creature.</summary>
    public bool FavoredEnemy(Creature attacker, int targetRace)
    {
        // A race with a parent race (NWNX_Race) counts as either; races can have their own favoured enemy feat.
        int parent = Nwnx.Plugins.RulesModifiers.ParentRace(_w, targetRace);
        foreach (var (feat, race) in CombatK.FavoredEnemies)
            if ((race == targetRace || race == parent) && Has(attacker, feat)) return true;
        if (Nwnx.Plugins.RulesModifiers.FavoredEnemyFeat(_w, targetRace) is >= 0 and var own && Has(attacker, own)) return true;
        return parent != targetRace && Nwnx.Plugins.RulesModifiers.FavoredEnemyFeat(_w, parent) is >= 0 and var inherited && Has(attacker, inherited);
    }

    /// <summary>The weapon of choice (weapon master) is this weapon.</summary>
    bool WeaponOfChoice(Creature c, WeaponStats s) => HasWeaponFeat(c, s, WeaponFeat.WeaponOfChoice);

    /// <summary>A feat id by its feat.2da LABEL (for feats some content adds), or -1.</summary>
    public int FeatByLabel(string label)
    {
        var feats = _w.Resources.TwoDA("feat");
        return feats.Find("LABEL", label);
    }
}
