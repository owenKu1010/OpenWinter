using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Derived creature statistics computed from 2DA data, the creature's base values, its
/// effects and the item properties of its equipped items: ability scores, BAB, saves,
/// armour class, skills, hit points, spell resistance, arcane spell failure, attacks.
/// Everything is computed on demand; nothing here is cached except template-derived state.
/// </summary>
public static partial class CreatureRules
{
    // ------------------------------------------------------------------ effects and item properties

    /// <summary>
    /// Every effect currently on an object, including linked children that weren't
    /// applied as separate entries.
    /// </summary>
    public static IEnumerable<Effect> Effects(GameObject o)
    {
        if (o.Effects.Count == 0) yield break;
        HashSet<Effect>? top = null;
        foreach (var e in o.Effects.ToArray())
        {
            if (e.Type > 0) yield return e;
            if (e.Linked.Count == 0) continue;
            top ??= new HashSet<Effect>(o.Effects, ReferenceEqualityComparer.Instance);
            foreach (var child in Linked(e, top, 0)) yield return child;
        }
    }

    static IEnumerable<Effect> Linked(Effect e, HashSet<Effect> top, int depth)
    {
        if (depth > 16) yield break;
        foreach (var l in e.Linked)
        {
            if (top.Contains(l)) continue;
            if (l.Type > 0) yield return l;
            foreach (var x in Linked(l, top, depth + 1)) yield return x;
        }
    }

    /// <summary>Item properties of every equipped item, with the slot bit the item is in.</summary>
    public static IEnumerable<(Item Item, int Slot, ItemProperty Prop)> EquippedProperties(Creature c)
    {
        // Polymorphed, only the form's items are equipped (the creature's own are put away).
        foreach (var (slot, item) in c.Equipment.ToArray())
            foreach (var p in item.Properties.ToArray())
                if (p.Valid && Inventory.ItemPropertyEffects.Active(p)) yield return (item, slot, p);
    }

    /// <summary>The numeric value an item property's cost table row stands for (its "Value" column, else the row number).</summary>
    public static int PropertyValue(World w, ItemProperty ip)
    {
        var table = CostTable(w, ip);
        if (table == null || table.ColumnIndex("Value") < 0) return ip.CostTableValue;
        var v = table.Get(ip.CostTableValue, "Value");
        if (v.Length == 0) return ip.CostTableValue;
        return table.GetInt(ip.CostTableValue, "Value", ip.CostTableValue);
    }

    /// <summary>Float "Value" of an item property's cost table row (weight reductions are fractions).</summary>
    public static float PropertyValueFloat(World w, ItemProperty ip) =>
        CostTable(w, ip)?.GetFloat(ip.CostTableValue, "Value", ip.CostTableValue) ?? ip.CostTableValue;

    static TwoDA? CostTable(World w, ItemProperty ip)
    {
        int table = ip.CostTable;
        if (table <= 0) table = w.Resources.TwoDA("itempropdef").GetInt(ip.Type, "CostTableResRef", -1);
        if (table < 0) return null;
        var name = w.Resources.TwoDA("iprp_costtable").Get(table, "Name");
        return name.Length == 0 ? null : w.Resources.TwoDA(name.ToLowerInvariant());
    }

    static int Clamp(int bonus, int penalty, int bonusLimit, int penaltyLimit) =>
        Math.Min(bonus, bonusLimit) - Math.Min(penalty, penaltyLimit);

    // ------------------------------------------------------------------ template-derived state

    /// <summary>Reads rules state from the creature's template the first time rules touch it.</summary>
    public static void EnsureInit(World w, Creature c)
    {
        if (c.RulesInitialised) return;
        c.RulesInitialised = true;
        var t = c.Template;
        foreach (var f in t.GetList("FeatList"))
            if (f.Has("Uses")) c.FeatUses[(int)f.GetInt("Feat")] = (int)f.GetInt("Uses");
        c.FootstepOverride = (int)t.GetInt("FootstepType", -1);
        if (c.FootstepOverride == 65535) c.FootstepOverride = -1;
        c.StartingPackage = (int)t.GetInt("StartingPackage", 255);
        c.FamiliarType = t.Has("FamiliarType") ? (int)t.GetInt("FamiliarType") : 255;
        c.CompanionType = t.Has("CompanionType") ? (int)t.GetInt("CompanionType") : 255;
        c.FamiliarName = t.GetString("FamiliarName");
        c.CompanionName = t.GetString("CompanionName");
        // A blueprint's Lootable tick also makes the body selectable (and not raiseable, CreatureStats) unless the
        // creature says otherwise, as a saved one does (nwserver corpse_drops: lootf, lootfi).
        c.SelectableWhenDead = t.Has("DeadSelectable") ? t.GetInt("DeadSelectable") != 0 : t.GetInt("Lootable") != 0;
        if (!t.Has("CreatureSize")) c.Size = AppearanceSize(w, c.AppearanceType);
        ForkSizeChange.Sync(w, c);                                       // a loaded creature still under a size change
        // OverrideBAB holds the SetBaseAttackBonus attack count (0 = none).
        c.BaseAttackOverride = t.GetInt("OverrideBAB") > 0 ? (int)t.GetInt("OverrideBAB") : -1;
        if (c.StealthMode) c.ActionModes.Add(ActionModeStealth);
        if (c.DetectMode) c.ActionModes.Add(ActionModeDetect);

        foreach (var s in t.GetList("SpecAbilityList"))
            c.SpellAbilities.Add(new SpellAbility
            {
                Spell = (int)s.GetInt("Spell"),
                CasterLevel = (int)s.GetInt("SpellCasterLevel"),
                Ready = !s.Has("SpellFlags") || (s.GetInt("SpellFlags") & 1) != 0,
            });

        ForkGrisgol.Prepare(w, c);                                       // request 438

        var classes = t.GetList("ClassList");
        for (int ci = 0; ci < classes.Count && ci < c.Classes.Count; ci++)
        {
            var perDay = classes[ci].GetList("SpellsPerDayList");
            for (int lvl = 0; lvl < perDay.Count && lvl < 10; lvl++)
                if (perDay[lvl].Has("NumSpellsLeft")) c.SpellSlotsLeft[(ci, lvl)] = (int)perDay[lvl].GetInt("NumSpellsLeft");
            for (int lvl = 0; lvl < 10; lvl++)
            {
                var mem = classes[ci].GetList($"MemorizedList{lvl}");
                for (int k = 0; k < mem.Count; k++)
                    if (mem[k].GetInt("SpellDomain") != 0) c.DomainSlots.Add((ci, lvl, k));
            }
        }

        // Hit points: the rolled hit dice (HitPoints) plus the Constitution and feat bonus; the stored MaxHitPoints is
        // not consulted (parity suite hp_blueprints, 831 blueprints: nw_beggmale stores 4 and reads 3, its 2 rolled
        // plus Toughness; nw_gnthill stores 110 and reads 102). Only a template without HitPoints keeps its stored
        // maximum. Equipment and effects add their Constitution on top (hp_items: boots of +2 Constitution add 8
        // to an 8th-level henchman, current hit points with them).
        int max = c.MaxHitPoints;
        int bonus = HitPointBonus(w, c, effects: false, items: false);
        c.BaseHitPoints = t.Has("HitPoints") ? (int)t.GetInt("HitPoints") : max - bonus;
        c.HitPointOffset = t.Has("HitPoints") ? 0 : max - (c.BaseHitPoints + bonus);
        int full = Math.Max(1, c.BaseHitPoints + HitPointBonus(w, c) + c.HitPointOffset);
        // Templates store current hit points without the Constitution and feat bonus; character
        // files also keep the real value in PregameCurrent.
        // A blueprint's current hit points aren't held to the maximum (tm_cr_dragblksml stores 150 of 104 rolled and
        // reads 202/156); a copy's are (the bandit copied at 14/14 with an effect's Constitution reads 12/12).
        bool stored = c.CurrentHitPoints == (int)t.GetInt("CurrentHitPoints", 1);
        if (stored && !t.Has("PregameCurrent")) c.CurrentHitPoints += full - c.BaseHitPoints - c.HitPointOffset;
        else
        {
            if (stored) c.CurrentHitPoints = (int)t.GetInt("PregameCurrent");
            if (!c.IsDead) c.CurrentHitPoints = Math.Min(c.CurrentHitPoints, full);
        }
        if (!c.IsDead) c.MaxHitPoints = full;
    }

    /// <summary>
    /// The maximum hit points a blueprint, copy or character file stores: without the Constitution that equipment
    /// and effects add (the original's CopyObject of a bandit with +4 Constitution from an effect reads 12/12, its
    /// own maximum, and a henchman copied with its Constitution boots on keeps their 8).
    /// </summary>
    public static int StoredMaxHitPoints(World w, Creature c, int max) =>
        Math.Max(1, max - (HitPointBonus(w, c) - HitPointBonus(w, c, effects: false, items: false)));

    public const int ActionModeDetect = 0, ActionModeStealth = 1;

    // ------------------------------------------------------------------ classes and levels

    /// <summary>Level in a class (0 if none).</summary>
    public static int ClassLevel(Creature c, int cls) => c.Classes.Where(x => x.Class == cls).Sum(x => x.Level);

    /// <summary>The class level its class features go by: the real one and what <see cref="ForkClassAdvance"/> added (request 693).</summary>
    public static int EffectiveClassLevel(Creature c, int cls) => ClassLevel(c, cls) is > 0 and var level ? level + ForkClassAdvance.Given(c, cls) : 0;

    /// <summary>A class's progression table named by a classes.2da column (AttackBonusTable, SavingThrowTable, ...).</summary>
    public static TwoDA ClassTable(World w, int cls, string column)
    {
        var name = w.Resources.TwoDA("classes").Get(cls, column);
        return name.Length == 0 ? TwoDA.Empty : w.Resources.TwoDA(name.ToLowerInvariant());
    }

    /// <summary>
    /// Class levels taken before character level 21 (which use the class tables), and the
    /// number of epic levels after them. The level history (LvlStatList) decides which
    /// classes were taken first; without one, classes fill the first 20 levels in order.
    /// A history with an entry for every level counts levels by its classes, and an entry for a class the creature
    /// no longer has counts for nothing (nwserver nwnx_creature_levels: a fighter 1 / bard 2 whose fighter position
    /// became cleric, the history kept, has a bard's saves only).
    /// </summary>
    public static (List<(int Class, int Level)> PreEpic, int Epic) LevelSplit(Creature c)
    {
        int total = c.TotalLevel;
        var pre = new List<(int Class, int Level)>();
        var history = c.Template.Field("LvlStatList")?.Value as List<GffStruct>;
        if (total <= 20 && (history?.Count ?? 0) != total)
        {
            foreach (var cc in c.Classes) pre.Add((cc.Class, cc.Level));
            return (pre, 0);
        }
        var counts = new Dictionary<int, int>();
        if (history != null && history.Count >= Math.Min(20, total))
        {
            for (int i = 0; i < Math.Min(20, total); i++)
            {
                int cls = (int)history[i].GetInt("LvlStatClass");
                counts[cls] = counts.GetValueOrDefault(cls) + 1;
            }
        }
        else
        {
            int left = 20;
            foreach (var cc in c.Classes)
            {
                int take = Math.Min(left, cc.Level);
                counts[cc.Class] = counts.GetValueOrDefault(cc.Class) + take;
                left -= take;
            }
        }
        foreach (var cc in c.Classes)
            if (counts.TryGetValue(cc.Class, out int n) && n > 0) { pre.Add((cc.Class, Math.Min(n, cc.Level))); counts[cc.Class] = 0; }
        return (pre, Math.Max(0, total - 20));
    }

    // ------------------------------------------------------------------ abilities

    /// <summary>
    /// Bonuses (or penalties) from effects: those of one spell don't stack (the largest counts), the rest add up.
    /// </summary>
    sealed class SpellBonuses
    {
        int _loose;
        Dictionary<int, int>? _bySpell;
        // NWNX_NoStack's rule for this kind of bonus, when one is set.
        readonly Nwnx.Plugins.NoStackPlugin.Rules? _rules;
        readonly List<(int SpellId, uint Creator, int Value)>? _entries;
        // 3.5：装备的属性加值都是增强加值，同类只取最高（RulesToggles.PnpItemNoStack）。
        readonly bool _bestItem;
        int _item;
        // Request 76: bonuses with a type (an effect marked, a spell in fork_bonus_type, an item's property) count by it; null off the tabletop rules.
        readonly World _w;
        readonly string _stat;
        public readonly ForkBonusTypes.Pool? Typed;

        public SpellBonuses(World w, Nwnx.Plugins.NoStackPlugin.Category category, bool penalty, bool bestItem = false)
        {
            _rules = Nwnx.Plugins.NoStackPlugin.For(w, category, penalty);
            if (_rules != null) _entries = new();
            _bestItem = bestItem;
            _w = w;
            _stat = category switch { Nwnx.Plugins.NoStackPlugin.Category.Ability => ForkBonusTypes.Ability, Nwnx.Plugins.NoStackPlugin.Category.Skill => ForkBonusTypes.Skill,
                Nwnx.Plugins.NoStackPlugin.Category.SavingThrow => ForkBonusTypes.Save, _ => ForkBonusTypes.Attack };
            Typed = ForkBonusTypes.NewPool(w, penalty, _rules != null);
        }

        /// <summary>Pacified: morale bonuses don't count (request 578 item 7).</summary>
        public bool Calm;

        public void Add(Effect e, int value)
        {
            if (Calm && ForkBonusTypes.OfEffect(_w, e, _stat) == ForkBonusTypes.Morale) return;
            if (Typed != null && ForkBonusTypes.OfEffect(_w, e, _stat) is { } type) { Typed.Add(type, ForkBonusTypes.SourceOf(e), value); return; }
            if (_entries != null) { _entries.Add((e.SpellId, e.Creator, value)); return; }
            if (e.SpellId < 0) { _loose += value; return; }
            _bySpell ??= new Dictionary<int, int>();
            _bySpell[e.SpellId] = _bySpell.TryGetValue(e.SpellId, out int best) ? Math.Max(best, value) : value;
        }

        /// <summary>An equipped item's property: these all add up, unless a NoStack rule says otherwise.</summary>
        /// <param name="slot">装备栏位；生物栏位（PRC 皮肤、生物武器）上的是种族/职业的固有加值，开关下照旧相加。</param>
        public void AddItem(Item item, int value, int slot = 0, ItemProperty? prop = null)
        {
            if (Typed != null && prop != null && slot < EquipSlot.CreatureLeft && ForkBonusTypes.OfProperty(_w, prop, _bestItem) is { } type) { Typed.Add(type, "i" + item.Id, value); return; }
            if (_entries != null) _entries.Add((-1, item.Id, value));
            else if (_bestItem && slot < EquipSlot.CreatureLeft) _item = Math.Max(_item, value);
            else _loose += value;
        }

        public int Total => _rules != null ? _rules.Total(_entries!) : _loose + _item + (_bySpell?.Values.Sum() ?? 0) + (Typed?.Total ?? 0);
    }

    /// <summary>Total item and effect adjustments to an ability: (bonus, penalty), both positive.</summary>
    /// <summary>
    /// A form that adds to the creature's own scores instead of replacing them (the Bear Warrior's Bear Form): the
    /// creature local <c>OW_FORM_ADD</c> = 1 under a polymorph, with the bonuses in OW_FORM_STR / OW_FORM_DEX / OW_FORM_CON.
    /// The Barbarian Rage's own Strength and Constitution bonus (spells.2da 307, request 781) is replaced by the form's.
    /// </summary>
    public const string FormAddLocal = "OW_FORM_ADD";
    public const int BarbarianRageSpell = 307;

    static bool AddingForm(World w, Creature c) => Polymorph(w, c) != null && c.Locals.Ints.GetValueOrDefault(FormAddLocal) == 1;

    /// <summary>
    /// What the creature skin adds to an ability (PRC8 gives a template's, race's or class's scores that way). The
    /// character sheet counts it as the character's own: only what differs from base plus this shows green or red.
    /// </summary>
    public static int SkinAbility(World w, Creature c, int ability) =>
        EquippedProperties(c).Where(e => e.Slot == EquipSlot.CreatureArmour && e.Prop.SubType == ability).Sum(e =>
            e.Prop.Type == NwRules.IpAbilityBonus ? PropertyValue(w, e.Prop)
            : e.Prop.Type == NwRules.IpDecreasedAbility ? -Math.Abs(PropertyValue(w, e.Prop)) : 0);

    public static (int Bonus, int Penalty) AbilityAdjustments(World w, Creature c, int ability, bool effects = true, bool items = true) =>
        AbilityAdjustments(w, c, ability, effects, items, out _);

    /// <summary>As above, with the bonuses that have a type (request 76), for a script's Grant bonuses to count against.</summary>
    internal static (int Bonus, int Penalty) AbilityAdjustments(World w, Creature c, int ability, bool effects, bool items, out ForkBonusTypes.Pool? typed)
    {
        int dec = 0;
        bool formAdds = effects && ability is NwRules.AbilityStr or NwRules.AbilityCon && AddingForm(w, c);
        var bonuses = new SpellBonuses(w, Nwnx.Plugins.NoStackPlugin.Category.Ability, penalty: false, bestItem: Combat.RulesToggles.PnpItemNoStack);
        bonuses.Calm = Combat.ForkPacified.Is(c);
        var penalties = new SpellBonuses(w, Nwnx.Plugins.NoStackPlugin.Category.Ability, penalty: true);
        foreach (var e in effects ? Effects(c) : Enumerable.Empty<Effect>())
        {
            switch (e.Type)
            {
                case NwRules.EffectAbilityIncrease when e.Ints[0] == ability:
                    if (formAdds && e.SpellId == BarbarianRageSpell) break;     // the form's bonus replaces the rage's
                    bonuses.Add(e, e.Ints[1]);
                    break;
                case NwRules.EffectAbilityDecrease when e.Ints[0] == ability && !(e.Tag.Length > 0 && ForkFatigue.IsFatigueEffect(e) && ForkFatigue.Ignoring(w, c)): penalties.Add(e, e.Ints[1]); break;
                // A curse's Constitution loss sets in a moment after it is applied.
                case NwRules.EffectCurse when (e.CurseBlockedAbilities & (1 << ability)) == 0
                    && (ability != NwRules.AbilityCon || e.AppliedAt < w.Time):
                    dec += e.Ints[ability]; break;
            }
        }
        foreach (var (item, slot, p) in items ? EquippedProperties(c) : Enumerable.Empty<(Item, int, ItemProperty)>())
        {
            if (p.SubType != ability) continue;
            if (p.Type == NwRules.IpAbilityBonus) bonuses.AddItem(item, PropertyValue(w, p), slot, p);
            else if (p.Type == NwRules.IpDecreasedAbility) penalties.AddItem(item, Math.Abs(PropertyValue(w, p)));
        }
        int inc = bonuses.Total;
        // Request 582: a finesse elemental's enhancement to Dexterity (the better of it and the other enhancements counts).
        if (items && ability == NwRules.AbilityDex && ForkElemBound.Dexterity(w, c) is > 0 and var bound)
            inc += Math.Max(0, bound - (bonuses.Typed?.Have("enhancement") ?? 0));
        dec += penalties.Total;
        typed = bonuses.Typed;
        return (Math.Max(0, inc), Math.Max(0, dec));
    }

    /// <summary>
    /// Base ability score: the stored score plus the racial adjustment (racialtypes.2da). Character
    /// and creature files store scores before racial adjustments; the engine applies them at runtime.
    /// </summary>
    public static int BaseAbility(World w, Creature c, int ability)
    {
        // Request 533a (fork_template SetAbility): a template's undead have no Constitution or Intelligence (a modifier of 0) and a Wisdom of 10, a Charisma of 1.
        if (ForkTemplates.AbilityOverride(c, ability) is { } fixedScore) return fixedScore < 0 ? 10 : fixedScore;
        // Requests 657 and 683: a body that is another's has its scores outright.
        if (ForkBodyScores.Of(w, c, ability) is { } body) return body;
        // A polymorphed creature has its form's Strength, Constitution and Dexterity; the racial adjustments are
        // the form's race's either way (a drow form has the elf's +2 Dexterity and -2 Constitution).
        int score = ForkAging.Adjust(w, c, ability, c.Abilities[ability] + ForkDragons.AbilityGrowth(w, c, ability) + ForkMonsterClass.AbilityGrowth(w, c, ability) + ForkFeatTables.AbilityGrowth(w, c, ability));
        if (ability is NwRules.AbilityStr or NwRules.AbilityCon or NwRules.AbilityDex && Polymorph(w, c) is { } p
            && !(ForkBodyScores.OwnConstitution && ability == NwRules.AbilityCon && p.Shift != null))
        {
            int v = ability == NwRules.AbilityStr ? p.Str : ability == NwRules.AbilityCon ? p.Con : p.Dex;
            if (AddingForm(w, c))
                score += c.Locals.Ints.GetValueOrDefault(ability == NwRules.AbilityStr ? "OW_FORM_STR" : ability == NwRules.AbilityCon ? "OW_FORM_CON" : "OW_FORM_DEX");
            else if (v > 0) score = v;
        }
        score += (ForkReincarnate.Adjustment(c, ability) ?? Progression.ProgressionRules.RacialAdjustment(w, c.Race, ability)) + ForkRaceOverlay.Adjustment(w, c, ability);
        return ability == NwRules.AbilityInt ? FamiliarStats.Intelligence(w, c, score) : score;
    }

    /// <summary>The polymorph a creature is under (EffectPolymorph), or null.</summary>
    public static PolymorphState? Polymorph(World w, Creature c) => c.PolymorphForm;

    /// <summary>GetAbilityScore: base score plus item and effect adjustments within the bonus/penalty limits (never below 3).</summary>
    /// <param name="helpless">Whether a helpless creature's Dexterity counts as 3 (combat leaves that to entanglement).</param>
    public static int AbilityScore(World w, Creature c, int ability, bool baseOnly = false, bool effects = true, bool helpless = true, bool items = true)
    {
        if ((uint)ability > 5) return 0;
        EnsureInit(w, c);
        // Magic jar (request 98): the possessor's own Intelligence, Wisdom and Charisma, in the host's body.
        if (ability >= NwRules.AbilityInt && Players.ForkPossession.JarredMind(w, c) is { } owner && owner != c) return AbilityScore(w, owner, ability, baseOnly, effects, helpless, items);
        int b = BaseAbility(w, c, ability);
        if (baseOnly) return Math.Min(b, ForkTemplates.AbilityCeiling(c, ability));
        if (ForkTemplates.AbilityOverride(c, ability) is < 0) return b;   // no such score (request 533a): nothing adds to it
        // A helpless creature (held, stunned, asleep, entangled, petrified) has a Dexterity of 3.
        if (effects && helpless && ability == NwRules.AbilityDex && IsHelpless(c) && !Nwnx.Plugins.NwnxTweaks.Of(w).AlwaysReturnFullDexStat) return 3;
        var (inc, dec) = AbilityAdjustments(w, c, ability, effects, items, out var typed);
        int total = b + Clamp(inc, dec, w.Limits.AbilityBonus, w.Limits.AbilityPenalty) + ForkTemplates.SizeAbility(c, ability);
        if (effects) total += ForkBonuses.ToAbility(w, c, ability, ForkBonusTypes.HaveFn(typed));
        total = Math.Min(total, ForkTemplates.AbilityCeiling(c, ability));   // request 731: AbilityMax
        return Math.Max(ForkTemplates.AbilityFloor(c, ability), Math.Max(ForkTemplates.AbilityOverride(c, ability) is > 0 and var set ? Math.Min(3, set) : 3, total));   // a template's own Charisma 1 isn't lifted to 3
    }

    /// <summary>Effects that leave a creature helpless (Dexterity 3).</summary>
    public static bool IsHelpless(Creature c)
    {
        foreach (var e in c.Effects)
            if (e.Type is NwRules.EffectParalyze or NwRules.EffectStunned or NwRules.EffectSleep or NwRules.EffectEntangle
                or NwRules.EffectPetrify or NwRules.EffectCutsceneParalyze or NwRules.EffectCutsceneImmobilize)
                return true;
        return false;
    }

    /// <summary>
    /// How fast effects let a creature move, as a factor of its normal speed (measured on the original,
    /// parity suites fx_misc and movement_speed): increases multiply (haste counts as +50%) up to at most
    /// MOVEMENT_SPEED_BONUS_DEFAULT_CAP, decreases multiply (slow counts as -50%, and also stops running, see
    /// Movement), and the result is at least MOVEMENT_SPEED_PENALTY_CAP: +20% twice is 1.44, -30% and -40% is
    /// 0.42, +50% with -90% is 0.15, -90% alone 0.125. Entangled, held, stunned, asleep or petrified creatures
    /// don't move at all.
    /// </summary>
    public static float MovementSpeedFactor(World w, Creature c) => IsHelpless(c) ? 0f : MovementRateFactor(w, c);

    /// <summary>
    /// The movement rate factor speed effects give (or one a script set, which stands until the speed effects
    /// change: nwserver nwnx_creature_move), not counting conditions that stop the creature.
    /// </summary>
    public static float MovementRateFactor(World w, Creature c)
    {
        var o = c.Overrides;
        if (o?.MovementFactor is float set)
        {
            if (o.MovementFactorEffects == CreatureOverrides.EffectStamp(c, CreatureOverrides.IsSpeedEffect)) return set;
            // A speed effect taken away changes the factor at the next update, not in the same moment (nwserver
            // nwnx_creature_move: 0.8 read right after removing haste, 1.0 a tenth of a second later); one applied
            // changes it at once.
            if (c.Effects.Count(e => CreatureOverrides.IsSpeedEffect(e.Type)) < o.MovementFactorEffectCount)
            {
                o.MovementFactorRemovedAt ??= w.Time;
                if (w.Time <= o.MovementFactorRemovedAt) return set;
            }
            o.MovementFactor = null;
            o.MovementFactorRemovedAt = null;
        }
        float up = 1f, down = 1f;
        var typedSpeed = ForkBonusTypes.NewPool(w, penalty: false, ruled: false);   // request 76: speed bonuses with a type (a percent over the base)
        bool ownSpeedOfThought = ForkPsionics.On(w);         // the engine gives that feat's speed itself (ForkPsionics)
        foreach (var e in c.Effects)
        {
            if (ownSpeedOfThought && e.SpellId == ForkPsionics.SpellSpeedOfThought) continue;
            if (e.Type == NwRules.EffectMovementSpeedIncrease && ForkBonusTypes.Calmed(w, c, e, ForkBonusTypes.Speed)) continue;
            if (e.Type == NwRules.EffectMovementSpeedIncrease && typedSpeed != null && ForkBonusTypes.OfEffect(w, e, ForkBonusTypes.Speed) is { } speedType)
                typedSpeed.Add(speedType, ForkBonusTypes.SourceOf(e), MovementIncreasePercent(e.Ints[0]) - 100);
            else if (e.Type == NwRules.EffectMovementSpeedIncrease) up *= MovementIncreasePercent(e.Ints[0]) / 100f;
            else if (e.Type == NwRules.EffectMovementSpeedDecrease)
            {
                if (e.Tag.Length > 0 && ForkFatigue.IsFatigueEffect(e) && ForkFatigue.Ignoring(w, c)) continue;   // PRC8's fatigue slows too; a creature that ignores fatigue is not slowed
                down *= 1f - Math.Clamp(e.Ints[0], 0, 100) / 100f;
            }
        }
        var (hasted, slowed) = Speed(c);
        if (hasted) up *= 1.5f;
        if (slowed) down *= 0.5f;
        up *= ClassicClassSpeed(w, c);
        if (typedSpeed != null && !typedSpeed.Empty) up *= Math.Max(0.1f, 1f + typedSpeed.Total / 100f);
        if (ForkBonuses.ToSpeed(w, c, typedSpeed == null ? null : t => typedSpeed.Have(t) * 3 / 10) is not 0 and var feet) up *= Math.Max(0.1f, 1f + feet / 30f);   // 30 feet is 100 percent
        up = Math.Min(up, MovementRateFactorCap(w, c));
        return Math.Max(up * down, Ruleset.Float(w, "MOVEMENT_SPEED_PENALTY_CAP", 0.125f));
    }

    /// <summary>The highest movement rate factor: the creature's own cap, else MOVEMENT_SPEED_BONUS_DEFAULT_CAP.</summary>
    public static float MovementRateFactorCap(World w, Creature c)
    {
        float cap = c.Overrides is { MovementFactorCap: > 0 } o ? o.MovementFactorCap : Ruleset.Float(w, "MOVEMENT_SPEED_BONUS_DEFAULT_CAP", 1.5f);
        // Request 343: while a Sprint charge runs, the run-up goes at the sprint's multiple of the speed, past the usual cap.
        return c.Effects.Any(e => e.Tag == SprintRunTag) ? Math.Max(cap, Math.Max(1, c.Locals.Ints.GetValueOrDefault(Combat.CombatSystem.SprintLocal))) : cap;
    }

    /// <summary>Tag of the speed effect a Sprint charge gives for its run-up (request 343).</summary>
    public const string SprintRunTag = "OW_SPRINT_RUN";

    // Native speed_payload/speed_absolute: below 100 is an additive percentage; 100+ is absolute.
    public static int MovementIncreasePercent(int amount) => amount < 100 ? 100 + amount : amount;

    /// <summary>Slowed (and not hasted, which cancels it).</summary>
    public static bool IsSlowed(Creature c) => Speed(c).Slowed;

    /// <summary>Hasted, by an effect or an equipped Haste item property (and not slowed, which cancels it).</summary>
    public static bool IsHasted(Creature c) => Speed(c).Hasted;

    /// <summary>Haste (effect or item property) and slow cancel each other out.</summary>
    static (bool Hasted, bool Slowed) Speed(Creature c)
    {
        bool haste = false, slow = false;
        foreach (var e in c.Effects)
        {
            if (e.Type == NwRules.EffectHaste) haste = true;
            else if (e.Type == NwRules.EffectSlow) slow = true;
        }
        if (!haste)
            foreach (var (_, _, p) in EquippedProperties(c))
                if (p.Type == NwRules.IpHaste) { haste = true; break; }
        return (haste && !slow, slow && !haste);
    }

    public static int Modifier(int score) => (int)Math.Floor((score - 10) / 2.0);

    public static int AbilityModifier(World w, Creature c, int ability) => Modifier(AbilityScore(w, c, ability));

    // ------------------------------------------------------------------ attack

    /// <summary>
    /// A base attack bonus a script lifts the creature to for a while (the local <c>OW_BAB_FLOOR</c>, e.g. the War Chanter's
    /// Inspire Legion: allies fight with the best base attack bonus among them). It only raises; the attacks per round follow it.
    /// </summary>
    public const string BabFloorLocal = "OW_BAB_FLOOR";

    static int BabFloor(Creature c) => c.Locals.Ints.GetValueOrDefault(BabFloorLocal);

    /// <summary>Base attack bonus from the class attack tables (pre-epic levels) plus +1 per two epic levels.</summary>
    public static int BaseAttackBonus(World w, Creature c)
    {
        // Magic jar (PHB): the possessor keeps its own base attack bonus in the host's body.
        if (Players.ForkPossession.JarredMind(w, c) is { } owner && owner != c) return BaseAttackBonus(w, owner);
        if (c.Overrides is { BaseAttackBonus: > 0 } o) return o.BaseAttackBonus;
        if (FamiliarStats.BondMaster(w, c) is { } master) return BaseAttackBonus(w, master);
        var (pre, epic) = LevelSplit(c);
        int bab = 0;
        foreach (var (cls, lvl) in pre)
            if (lvl > 0) bab += ClassTable(w, cls, "AttackBonusTable").GetInt(lvl - 1, "BAB") + Progression.ForkVariants.Bonus(w, c, cls, lvl, "Bab");
        return Math.Max(bab + ForkTemplates.BabShift(w, c) + (epic + 1) / 2, BabFloor(c)) + Combat.KensaiRules.Instilled(c, 0);
    }

    /// <summary>GetAttacksPerRound: attacks from the pre-epic BAB (monks unarmed use their faster progression; the nwn2-epic-attacks mod counts epic BAB and drops the monk progression).</summary>
    public static int AttacksPerRound(World w, Creature c, bool checkOverride = true)
    {
        EnsureInit(w, c);
        if (checkOverride && c.BaseAttackOverride > 0) return Math.Clamp(c.BaseAttackOverride, 1, 10);
        var (pre, epic) = LevelSplit(c);
        int bab = 0;
        foreach (var (cls, lvl) in pre)
            if (lvl > 0) bab += ClassTable(w, cls, "AttackBonusTable").GetInt(lvl - 1, "BAB") + Progression.ForkVariants.Bonus(w, c, cls, lvl, "Bab");
        bab += ForkTemplates.BabShift(w, c);
        // 选装 mod「传奇攻击次数」（选项 → 便利性调整，默认关）：按无冬之夜 2 的成长方式算——
        // 传奇等级给的 BAB 也计入迭代，武僧不再走 3 点的快速进程，与所有人一样按 ruleset 的步长迭代。
        // 没开时传奇 BAB 只加命中、不加攻击次数，与无冬之夜 1 一致。
        bool nwn2 = w.EpicAttackProgression;
        if (nwn2) bab += (epic + 1) / 2;
        // A base attack bonus set by script counts for the attacks too (nwserver nwnx_creature_attack: 11 gives three).
        if (c.Overrides is { BaseAttackBonus: > 0 } o) bab = o.BaseAttackBonus;
        else bab = Math.Max(bab, Math.Min(BabFloor(c), 20)) + Combat.KensaiRules.Instilled(c, 0);
        int monk = EffectiveClassLevel(c, NwRules.ClassMonk);
        bool unarmed = !c.Equipment.ContainsKey(EquipSlot.RightHand) || c.Equipment[EquipSlot.RightHand].BaseItem == 40; // kama
        if (!nwn2 && monk > 0 && unarmed && ArmourBaseAC(w, c) == 0 && ShieldBaseAC(w, c) == 0)
        {
            // The ruleset value is the penalty per extra attack; 0 (no iterative penalty) keeps the standard steps.
            int monkStep = Ruleset.Int(w, "MULTIPLE_ATTACKS_BAB_PENALTY_MULTIPLIER_MONK", 3);
            if (monkStep <= 0) monkStep = 3;
            return Math.Clamp((bab - 1) / monkStep + 1, 1, 10);
        }
        int step = Ruleset.Int(w, "MULTIPLE_ATTACKS_BAB_PENALTY_MULTIPLIER", 5);
        if (step <= 0) step = 5;
        // DND3R：不再卡 4 次上限，BAB 每 +5 继续迭代（epic 也照算）
        return Math.Clamp((bab - 1) / step + 1, 1, 10);
    }

    // ------------------------------------------------------------------ saving throws

    static readonly string[] SaveColumns = { "", "FortSave", "RefSave", "WillSave" };
    static readonly int[] SaveAbility = { 0, NwRules.AbilityCon, NwRules.AbilityDex, NwRules.AbilityWis };

    /// <summary>IP_CONST_SAVEVS_* (iprp_saveelement row) to SAVING_THROW_TYPE_*; -1 for rows no save type matches.</summary>
    static readonly int[] SaveVsToType = { 0, 6, -1, 12, 11, 3, 13, 8, 4, 7, -1, 1, 10, 2, 9, 5, 14, 15, 18, 19, 16, 17 };

    /// <summary>Saving throw from the class tables only (pre-epic levels) plus +1 per two epic levels.</summary>
    public static int BaseSave(World w, Creature c, int save)
    {
        if (save < 1 || save > 3) return 0;
        // Magic jar (PHB): the possessor keeps its own base save bonuses in the host's body.
        if (Players.ForkPossession.JarredMind(w, c) is { } owner && owner != c) return BaseSave(w, owner, save);
        var (pre, epic) = LevelSplit(c);
        int total = 0;
        foreach (var (cls, lvl) in pre)
            if (lvl > 0) total += ClassTable(w, cls, "SavingThrowTable").GetInt(lvl - 1, SaveColumns[save]) + Progression.ForkVariants.Bonus(w, c, cls, lvl, save switch { 1 => "Fort", 2 => "Ref", _ => "Will" });
        total += ForkTemplates.SaveShift(w, c, save, SaveColumns[save]) + epic / 2 + Combat.KensaiRules.Instilled(c, save);
        if (ForkMountShare.MasterOf(w, c) is { } paladin && paladin != c) total = Math.Max(total, BaseSave(w, paladin, save));   // request 737
        return FamiliarStats.BondMaster(w, c) is { } master ? Math.Max(total, BaseSave(w, master, save)) : total;
    }

    /// <summary>
    /// The save a cls_pres_* SAVE row compares: the class save plus the feats' save bonuses (Great Fortitude counts;
    /// the Constitution modifier and an EffectSavingThrowIncrease don't: parity suite prog_prereq).
    /// </summary>
    public static int PrerequisiteSave(World w, Creature c, int save) =>
        save is < 1 or > 3 ? 0 : BaseSave(w, c, save) + FeatSaveBonus(w, c, save, NwRules.SaveTypeAll);

    const int FeatSacredDefense = 904, ClassChampionOfTorm = 32;

    /// <summary>Save bonus from feats; with a save type, only the bonuses specific to that type.</summary>
    static int FeatSaveBonus(World w, Creature c, int save, int saveType)
    {
        bool Has(int feat) => HasFeat(w, c, feat, ignoreUses: true);
        int R(string rule, int fallback) => Ruleset.Int(w, rule, fallback);
        int b = 0;
        if (saveType == NwRules.SaveTypeAll)
        {
            if (save == NwRules.SaveFort)
            {
                if (Has(NwRules.FeatGreatFortitude)) b += R("GREAT_FORTITUDE_SAVE_BONUS", 2);
                if (Has(NwRules.FeatEpicFortitude)) b += R("EPIC_FORTITUDE_SAVE_BONUS", 4);
            }
            if (save == NwRules.SaveReflex)
            {
                if (Has(NwRules.FeatLightningReflexes)) b += R("LIGHTNING_REFLEXES_SAVE_BONUS", 2);
                if (Has(NwRules.FeatEpicReflexes)) b += R("EPIC_REFLEXES_REFLEX_BONUS", 4);
                if (Has(NwRules.FeatSnakeblood)) b += R("SNAKE_BLOOD_REFLEX_BONUS", 1);
            }
            if (save == NwRules.SaveWill)
            {
                if (Has(NwRules.FeatIronWill)) b += R("IRON_WILL_SAVE_BONUS", 2);
                if (Has(NwRules.FeatEpicWill)) b += R("EPIC_WILL_SAVE_BONUS", 4);
                if (Has(NwRules.FeatBullheaded)) b += R("BULLHEADED_WILL_SAVE_BONUS", 1);
            }
            if ((save == NwRules.SaveFort || save == NwRules.SaveWill) && Has(NwRules.FeatStrongSoul)) b += R("STRONG_SOUL_SAVE_BONUS", 1);
            if (Has(FeatSacredDefense)) b += EffectiveClassLevel(c, ClassChampionOfTorm) / 2;   // 接口 350: +1 to every save per 2 levels (feat 904; 905-908 are deleted rows)
            if (Has(NwRules.FeatLuckOfHeroes)) b += R("LUCKOFHEROES_SAVE_BONUS", 1);
            if (Has(NwRules.FeatLucky)) b += R("LUCKY_SAVE_BONUS", 1);
            if (Has(NwRules.FeatDivineGrace) || Has(NwRules.FeatDarkBlessing))
                b += Math.Max(0, AbilityModifier(w, c, NwRules.AbilityCha));
            b += ForkFeatTables.Bonus(w, c, save switch { NwRules.SaveFort => ForkFeatTables.Fortitude, NwRules.SaveReflex => ForkFeatTables.Reflex, _ => ForkFeatTables.Will });
            if (save == NwRules.SaveFort) b += ForkDeadFeats.FortitudeSave(w, c);
            return b;
        }
        switch (saveType)
        {
            case NwRules.SaveTypePoison:
                if (Has(NwRules.FeatHardinessPoisons)) b += R("HARDINESS_SAVE_BONUS", 2);
                if (save == NwRules.SaveFort && Has(NwRules.FeatResistPoison)) b += R("RESIST_POISON_BONUS", 4);
                if (save == NwRules.SaveFort && Has(NwRules.FeatSnakeblood)) b += R("SNAKE_BLOOOD_POISON_BONUS", 2);
                b += ForkDeadFeats.PoisonSave(w, c);
                break;
            case NwRules.SaveTypeDisease:
                if (save == NwRules.SaveFort && Has(NwRules.FeatResistDisease)) b += R("RESIST_DISEASE_BONUS", 4);
                break;
            case NwRules.SaveTypeSpell:
                if (Has(NwRules.FeatHardinessSpells)) b += R("HARDINESS_SAVE_BONUS", 2);
                break;
            case NwRules.SaveTypeMind:
                if (Has(NwRules.FeatHardinessEnchantments)) b += R("HARDINESS_SAVE_BONUS", 2);
                if (Has(NwRules.FeatStillMind)) b += R("STILL_MIND_COMPETANCE_BONUS", 2);
                b += ForkDeadFeats.MindSave(w, c);
                break;
            case NwRules.SaveTypeFear:
                if (Has(NwRules.FeatFearless)) b += R("FEARLESS_MORALE_BONUS", 2);
                b += ForkDeadFeats.FearSave(w, c) + ForkDeadFeats.MindSave(w, c);
                break;
            case NwRules.SaveTypeDeath:
                if (Has(NwRules.FeatStrongSoul)) b += R("STRONG_SOUL_SAVE_VS_DEATH_BONUS", 1);
                break;
            case NwRules.SaveTypeNegative:
                if (Has(NwRules.FeatStrongSoul)) b += R("STRONG_SOULD_SAVE_VS_NEG_BONUS", 1);
                break;
            case NwRules.SaveTypeTrap:
                if (Has(NwRules.FeatDeneirsEye)) b += R("DENEIRS_EYE_SAVE_BONUS", 2);
                if (save == NwRules.SaveReflex) b += Combat.ForkRogueClassRules.TrapSave(w, c) + ForkClassCounts.TrapSense(w, c) + ForkDeadFeats.TrapSense(w, c);
                b += Progression.ForkVariantEffects.TrapGuard(w, c);      // DS-06: every save against a trap
                break;
        }
        return b;
    }

    /// <summary>Item and effect save adjustments (bonus, penalty) for a save; a save type adds the bonuses specific to it.</summary>
    /// <summary>Request 734 item 6: a saving throw effect with this tag counts only against whoever made it (or an area of effect of theirs).</summary>
    public const string SaveVersusCreatorTag = "OW_SAVE_VS_CREATOR";

    static bool FromCreator(Effect e, GameObject? versus) =>
        versus != null && e.Creator != GameObject.InvalidId && (versus.Id == e.Creator || versus is AreaOfEffect area && area.Creator == e.Creator);

    internal static (int Bonus, int Penalty) SaveAdjustments(World w, Creature c, int save, int saveType, GameObject? versus) =>
        SaveAdjustments(w, c, save, saveType, versus, out _);

    internal static (int Bonus, int Penalty) SaveAdjustments(World w, Creature c, int save, int saveType, GameObject? versus, out ForkBonusTypes.Pool? typed)
    {
        int dec = 0;
        var bonuses = new SpellBonuses(w, Nwnx.Plugins.NoStackPlugin.Category.SavingThrow, penalty: false, bestItem: Combat.RulesToggles.PnpItemNoStack);
        bonuses.Calm = Combat.ForkPacified.Is(c);
        var penalties = new SpellBonuses(w, Nwnx.Plugins.NoStackPlugin.Category.SavingThrow, penalty: true);
        bool frightened = false, grace = HasUnearthlyGrace(w, c), pacified = Combat.ForkPacified.Is(c);
        bool Applies(int effSave, int effType) =>
            (effSave == NwRules.SaveAll || effSave == save) && (effType == NwRules.SaveTypeAll || (saveType != NwRules.SaveTypeAll && effType == saveType));
        foreach (var e in Effects(c))
        {
            // Saves versus a race or alignment count only against a matching object (WillSave's oSaveVersus).
            if (ForkSaveVersus.Kinds(e) != null) continue;   // request 596 item 2: only against some kinds of spell (SpellSaveBonus)
            if (e.Type is NwRules.EffectSavingThrowIncrease or NwRules.EffectSavingThrowDecrease && !EffectQueries.AppliesVersus(e, versus)) continue;
            if (grace && e.SpellId == SpellUnearthlyGrace) continue;   // UnearthlyGrace
            if (e.Tag == SaveVersusCreatorTag && !FromCreator(e, versus)) continue;   // request 734 item 6
            if (e.Type == NwRules.EffectSavingThrowIncrease && Applies(e.Ints[0], e.Ints[2])) bonuses.Add(e, e.Ints[1]);
            else if (e.Type == NwRules.EffectSavingThrowDecrease && Applies(e.Ints[0], e.Ints[2])) penalties.Add(e, e.Ints[1]);
            else if (e.Type == NwRules.EffectNegativeLevel) dec += e.Ints[0];
            else if (e.Type == NwRules.EffectTurned || e.Type == NwRules.EffectFrightened && !pacified) frightened = true;   // pacified: fear held off
        }
        // Fear and turning: -2 on all saves. Slow: -2 on reflex.
        if (frightened) dec += 2;
        if (save == NwRules.SaveReflex && Speed(c).Slowed) dec += 2;
        foreach (var (item, slot, p) in EquippedProperties(c))
        {
            switch (p.Type)
            {
                case NwRules.IpSaveBonus or NwRules.IpDecreasedSaves:
                {
                    int type = p.SubType >= 0 && p.SubType < SaveVsToType.Length ? SaveVsToType[p.SubType] : -1;
                    if (type < 0 || !Applies(NwRules.SaveAll, type)) continue;
                    if (p.Type == NwRules.IpSaveBonus) bonuses.AddItem(item, PropertyValue(w, p), slot, p); else penalties.AddItem(item, Math.Abs(PropertyValue(w, p)));
                    break;
                }
                case NwRules.IpSaveBonusSpecific or NwRules.IpDecreasedSavesSpecific:
                {
                    // IP_CONST_SAVEBASETYPE: 1 fortitude, 2 will, 3 reflex.
                    int s = p.SubType switch { 1 => NwRules.SaveFort, 2 => NwRules.SaveWill, 3 => NwRules.SaveReflex, 0 => NwRules.SaveAll, _ => -1 };
                    if (s < 0 || !Applies(s, NwRules.SaveTypeAll)) continue;
                    if (p.Type == NwRules.IpSaveBonusSpecific) bonuses.AddItem(item, PropertyValue(w, p), slot, p); else penalties.AddItem(item, Math.Abs(PropertyValue(w, p)));
                    break;
                }
            }
        }
        int inc = bonuses.Total;
        dec += penalties.Total;
        typed = bonuses.Typed;
        return (Math.Max(0, inc), Math.Max(0, dec));
    }

    /// <summary>
    /// Total saving throw (Get*SavingThrow): class base + ability + template bonus + feats + capped
    /// item/effect adjustments. With a save type, type-specific bonuses (vs. poison, fear, ...) are included.
    /// Doors and placeables use their template values.
    /// </summary>
    public static int SavingThrow(World w, GameObject o, int save, int saveType = NwRules.SaveTypeAll, GameObject? versus = null)
    {
        if (save < 1 || save > 3) return 0;
        if (o is not Creature c) return StaticSave(o, save);
        EnsureInit(w, c);
        int total = BaseSave(w, c, save) + AbilityModifier(w, c, ForkTemplates.SaveAbilityOf(w, c, save) is >= 0 and var instead ? instead : SaveAbility[save]);   // request 696
        total += save switch { NwRules.SaveFort => c.FortBonus, NwRules.SaveReflex => c.RefBonus, _ => c.WillBonus };
        total += FeatSaveBonus(w, c, save, NwRules.SaveTypeAll) + UnearthlyGrace(w, c);
        if (saveType != NwRules.SaveTypeAll) total += FeatSaveBonus(w, c, save, saveType);
        if (save == NwRules.SaveWill) total += Combat.KensaiRules.WarlordBonus(w, c) + Combat.ForkCombatFocus.Will(w, c);
        total += ForkMaterial.SaveBonus(w, c, save, saveType);   // request 581: material SaveBonus
        total += ForkLuckFeats.LowSave(w, c, save);              // request 736-5
        if (save == NwRules.SaveReflex) total += Combat.UltimateRangerRules.Grace(w, c) - ForkMaterial.ColdPenalty(w, c);   // request 580: blue ice
        if (save == NwRules.SaveReflex && saveType != NwRules.SaveTypeTrap && IsTerrainHazard(w, versus)) total += Combat.ForkRogueClassRules.TrapSave(w, c) + ForkClassCounts.TrapSense(w, c) + ForkDeadFeats.TrapSense(w, c);   // 380 E28: trap sense also against lava, quicksand, avalanche
        var (inc, dec) = SaveAdjustments(w, c, save, saveType, versus, out var typed);
        return total + Clamp(inc, dec, w.Limits.SavingThrowBonus, w.Limits.SavingThrowBonus) + ForkBonuses.ToSave(w, c, save, ForkBonusTypes.HaveFn(typed))
            + FamiliarTables.MasterBonus(w, c, "sv", save) - ForkLegacyCost.Save(c, save);   // 697
    }

    public const string TerrainHazardLocal = "OW_TERRAIN_HAZARD";

    /// <summary>Request 380 E28: whether the source of a save is a natural hazard (lava, quicksand, an avalanche: the object's integer OW_TERRAIN_HAZARD is not 0), which a character with trap sense also resists. Tabletop rules only.</summary>
    public static bool IsTerrainHazard(World w, GameObject? versus) =>
        versus != null && versus.Locals.Ints.GetValueOrDefault(TerrainHazardLocal) != 0 && ForkRaceGaps.Tabletop(w);

    static readonly string[] StaticSaveFields = { "", "Fort", "Ref", "Will" };

    /// <summary>A door's or placeable's saving throw (template Fort/Ref/Will).</summary>
    public static int StaticSave(GameObject o, int save) => o switch
    {
        Door d => (int)d.Template.GetInt(StaticSaveFields[save]),
        Placeable p => (int)p.Template.GetInt(StaticSaveFields[save]),
        _ => 0,
    };

    public static void SetStaticSave(GameObject o, int save, int value)
    {
        value = Math.Clamp(value, 0, 250);
        if (o is Door d) d.Template.SetByte(StaticSaveFields[save], value);
        else if (o is Placeable p) p.Template.SetByte(StaticSaveFields[save], value);
    }

    // ------------------------------------------------------------------ armour class

    /// <summary>
    /// The parts of a creature's armour class. AC decreases come off their own type: dodge and deflection are net of
    /// theirs (combat drops the whole dodge part when the creature is flat-footed, as the original does); the others'
    /// are in <see cref="Penalty"/>.
    /// </summary>
    public record struct ArmorClassParts(int Armour, int ArmourEnchant, int Shield, int ShieldEnchant, int Dex, int Size,
        int Natural, int Deflection, int Dodge, int Penalty)
    {
        public int Total => 10 + Armour + ArmourEnchant + Shield + ShieldEnchant + Dex + Size + Natural + Deflection + Dodge - Penalty;
    }

    /// <summary>
    /// Base AC of a piece of body armour: what its kind says in fork_armor.2da when the item names one, and otherwise
    /// the ACBONUS of its torso part in parts_chest.2da.
    /// </summary>
    public static int ArmourItemAC(World w, Item item)
    {
        if (ForkArmor.Ac(w, item) is var kind && kind != ForkArmor.Unknown) return kind;
        if (item.Template.Has("ArmorPart_Torso") || item.Template.Has("xArmorPart_Torso"))
            return w.Resources.TwoDA("parts_chest").GetInt((int)CreatureFactory.Wide(item.Template, "ArmorPart_Torso"), "ACBONUS");
        return 0;
    }

    public static int ArmourBaseAC(World w, Creature c) =>
        c.Equipment.TryGetValue(EquipSlot.Chest, out var armour) ? ForkMithral.LighterAC(w, armour, ArmourItemAC(w, armour)) : 0;   // category: mithral one lighter (request 419)

    public static int ShieldBaseAC(World w, Creature c) =>
        c.Equipment.TryGetValue(EquipSlot.LeftHand, out var shield) ? ShieldBaseAC(w, shield) : 0;

    /// <summary>
    /// The AC one shield gives: its fork_shield.2da kind when the table names one (the book's tower shield is +4 where the
    /// base item's is +3), and otherwise the base item's BaseAC.
    /// </summary>
    public static int ShieldBaseAC(World w, Item shield)
    {
        int said = ForkShield.Ac(w, shield);
        return said != ForkShield.Unknown ? said : w.Resources.TwoDA("baseitems").GetInt(shield.BaseItem, "BaseAC");
    }

    /// <summary>The check penalty one shield gives (a negative number, or 0): its fork_shield.2da kind, else baseitems.</summary>
    public static int ShieldCheckPenalty(World w, Item shield)
    {
        int said = ForkShield.CheckPenalty(w, shield);
        return said != ForkShield.Unknown ? said : w.Resources.TwoDA("baseitems").GetInt(shield.BaseItem, "ArmorCheckPen");
    }

    /// <summary>The arcane spell failure one shield gives: its fork_shield.2da kind, else baseitems.</summary>
    public static int ShieldSpellFailure(World w, Item shield)
    {
        int said = ForkShield.SpellFailure(w, shield);
        return said != ForkShield.Unknown ? said : w.Resources.TwoDA("baseitems").GetInt(shield.BaseItem, "ArcaneSpellFailure");
    }

    /// <summary>Which AC type an item's AC bonus property gives, by where it is worn.</summary>
    static int ItemAcType(World w, Item item, int slot) => slot switch
    {
        EquipSlot.Chest => NwRules.AcArmour,
        EquipSlot.LeftHand when ShieldBaseAC(w, item) > 0 => NwRules.AcShield,
        EquipSlot.Neck => NwRules.AcNatural,
        EquipSlot.Boots => NwRules.AcDodge,
        EquipSlot.Arms when item.BaseItem == 78 => NwRules.AcArmour, // bracers
        _ => NwRules.AcDeflection,
    };

    /// <summary>
    /// Tumble's AC bonus: the classic rules give +1 dodge AC per 5 base ranks, as NWN does; by the book
    /// (the default rules) Tumble gives no passive AC.
    /// </summary>
    public static int TumbleAcBonus(World w, Creature c)
    {
        if (w.Pnp(PnpRule.Tumble)) return 0;
        return SkillRankBase(c, NwRules.SkillTumble) / SkillBonusStep(w, "TUMBLE_NUM_RANKS_PER_AC_BONUS");
    }

    /// <summary>
    /// Ranks per +1 for a skill bonus. PRC8's ruleset.2da writes 99 into these keys as its way of turning the bonus
    /// off (prc8_2das.hak: TUMBLE_NUM_RANKS_PER_AC_BONUS / SPELLCRAFT_NUM_RANKS_PER_SAVE_BONUS = 99). That choice now
    /// belongs to the classic/PnP rules, so PRC's "pretend it's off" value is intercepted and read as the NWN 5; a
    /// module's other deliberate values (e.g. 10) still count.
    /// </summary>
    public static int SkillBonusStep(World w, string key)
    {
        int step = Ruleset.Int(w, key, 5);
        return step is <= 0 or >= 50 ? 5 : step;
    }

    /// <summary>
    /// Armour class parts. Without <paramref name="versus"/> only unconditional bonuses count (GetAC);
    /// combat passes the attacker and its weapon's DAMAGE_TYPE_* bits so versus-alignment/race effects and
    /// item properties and AC-versus-damage-type bonuses apply.
    /// </summary>
    /// <param name="helplessDex">Whether a helpless creature's Dexterity of 3 counts (GetAC); combat passes false.</param>
    public static ArmorClassParts ArmorClass(World w, Creature c, GameObject? versus = null, int damageType = 0, bool helplessDex = true, bool versusTrap = false)
        => ArmorClassCore(w, c, versus, damageType, helplessDex, versusTrap);

    /// <summary>The effect tag (TagEffect on EffectACIncrease) of an insight bonus to AC: the best one counts, and not while denied Dexterity.</summary>
    public const string InsightArmorTag = "OW_AC_INSIGHT";

    /// <summary>
    /// A bonus for the next attack only (request 297): the effect tagged one of these on EffectACIncrease is removed
    /// once an attack, of any kind, has met the bearer's AC. <see cref="NextArmorTag"/> counts as its own AC type;
    /// <see cref="NextInsightTag"/> is an insight bonus that counts even while denied Dexterity and against touches.
    /// </summary>
    public const string NextArmorTag = "OW_AC_NEXT", NextInsightTag = "OW_AC_NEXT_INSIGHT";

    /// <summary>The best insight bonus to AC from effects (<see cref="InsightArmorTag"/>, <see cref="NextInsightTag"/>) that applies against <paramref name="versus"/>.</summary>
    public static int InsightArmor(World w, Creature c, GameObject? versus, bool deniedDex = false, bool versusTrap = false)
    {
        int best = 0;
        foreach (var e in Effects(c))
            if (e.Type == NwRules.EffectAcIncrease && (e.Tag == NextInsightTag || !deniedDex && e.Tag == InsightArmorTag)
                && EffectQueries.AppliesVersus(e, versus, versusTrap)) best = Math.Max(best, e.Ints[0]);
        return best;
    }

    /// <summary>An attack by <paramref name="versus"/> has met this creature's AC: its next-attack bonuses are used up.</summary>
    public static void UseUpNextArmor(World w, Creature c, GameObject? versus) =>
        UseUp(w, c, e => (e.Tag == NextArmorTag || e.Tag == NextInsightTag || e.Tag == AttackOrSaveTag) && EffectQueries.AppliesVersus(e, versus));

    /// <summary>
    /// Request 768 (protective aura): effects tagged this, and what is linked to them, end at the first attack that meets the bearer's
    /// AC or the first saving throw it rolls, whichever comes first; that attack or save still has them.
    /// </summary>
    public const string AttackOrSaveTag = "OW_UNTIL_ATTACK_OR_SAVE";

    /// <summary>A saving throw has been rolled: what lasts until the next one is used up.</summary>
    public static void UseUpNextSave(World w, Creature c) => UseUp(w, c, e => e.Tag == AttackOrSaveTag);

    static void UseUp(World w, Creature c, Func<Effect, bool> spent)
    {
        List<Effect>? used = null;
        foreach (var e in c.Effects)
            if (spent(e)) (used ??= new()).Add(e);
        if (used == null) return;
        var links = used.Select(e => e.LinkId).Where(l => l.Length > 0).ToHashSet();
        w.System<EffectSystem>().RemoveWhere(c, e => used.Contains(e) || links.Contains(e.LinkId));
    }

    /// <summary>An effect with this tag: the creature's natural armour doesn't count while it lasts (接口 305).</summary>
    public const string NoNaturalArmorTag = "OW_NO_NATURAL_ARMOR";

    static ArmorClassParts ArmorClassCore(World w, Creature c, GameObject? versus, int damageType, bool helplessDex, bool versusTrap = false)
    {
        EnsureInit(w, c);
        var p = new ArmorClassParts();
        // Polymorphed: the armour and shield are put away and size doesn't count; the form's natural armour does.
        var poly = Polymorph(w, c);
        var armour = c.Equipment.GetValueOrDefault(EquipSlot.Chest);
        p.Armour = armour != null ? Math.Max(0, ArmourItemAC(w, armour) + ForkMaterial.AcMod(w, armour) - (ForkDonning.Hasty(armour) ? 1 : 0)) : 0;   // request 579: put on in a hurry, 1 less; request 581: AcMod (wildwood -1)
        bool bashed = Combat.ForkShieldBash.Lowered(w, c);
        p.Shield = bashed ? 0 : ShieldBaseAC(w, c);
        if (p.Shield == 0) p.Shield = Combat.ForkClassRules.DoubleWeaponDefense(w, c);

        int dex = Modifier(AbilityScore(w, c, NwRules.AbilityDex, helpless: helplessDex));
        if (armour != null)
        {
            int limit = ForkArmor.MaxDex(w, armour);
            if (limit == ForkArmor.Unknown)
            {
                var cap = w.Resources.TwoDA("armor").Get(p.Armour, "DEXBONUS");
                if (cap.Length > 0 && int.TryParse(cap, out int max)) limit = max;
            }
            if (limit >= 0) dex = Math.Min(dex, ForkMithral.MaxDex(w, armour, limit));
        }
        // A shield may cap Dexterity too (PHB: the tower shield, +2); the lower of the two caps applies.
        if (c.Equipment.TryGetValue(EquipSlot.LeftHand, out var capShield) && ForkShield.MaxDex(w, capShield) is var shieldCap and >= 0)
            dex = Math.Min(dex, ForkMithral.MaxDex(w, capShield, shieldCap));
        p.Dex = dex + Combat.ForkClassRules.UnfetteredDefense(w, c);       // Invisible Blade: lost with the Dexterity bonus
        p.Size = poly == null || c.Locals.Ints.ContainsKey(ForkSizeChange.FormShiftLocal) ? SizeACModifier(w, c.Size) : 0;   // request 742: a form that changes the size

        // Bonuses of one type don't stack (best applies) except dodge; so do penalties. Each comes off its own type.
        int[] best = new int[5], worst = new int[5];
        int dodge = 0, dodgePenalty = 0;
        var typedAc = ForkBonusTypes.NewPool(w, penalty: false, ruled: false);   // request 76: the bonus types AC has no slot for (insight, luck, morale, …)
        bool grace = HasUnearthlyGrace(w, c);
        bool pnpArmour = Combat.RulesToggles.PnpArmorBonus && !w.ClassicRules;   // the original adds them
        foreach (var e in Effects(c))
        {
            if (e.Type != NwRules.EffectAcIncrease && e.Type != NwRules.EffectAcDecrease) continue;
            if (e.Ints[2] != 0 && e.Ints[2] != NwRules.AcVsDamageTypeAll && (e.Ints[2] & damageType) == 0) continue; // only versus some damage types
            if (!EffectQueries.AppliesVersus(e, versus, versusTrap)) continue;
            if (grace && e.SpellId == SpellUnearthlyGrace) continue;   // UnearthlyGrace
            if (e.Type == NwRules.EffectAcIncrease && e.Tag is InsightArmorTag or NextInsightTag) continue;   // counted by the attack (InsightArmor)
            if (e.Type == NwRules.EffectAcIncrease && ForkBonusTypes.Calmed(w, c, e, ForkBonusTypes.ArmorClass)) continue;
            if (typedAc != null && e.Type == NwRules.EffectAcIncrease && ForkBonusTypes.OfEffect(w, e, ForkBonusTypes.ArmorClass) is { } acType && !ForkBonusTypes.NativeAc(acType))
            { typedAc.Add(acType, ForkBonusTypes.SourceOf(e), e.Ints[0]); continue; }
            int type = Math.Clamp(e.Ints[1], 0, 4);
            if (e.Type == NwRules.EffectAcDecrease)
            {
                if (type == NwRules.AcDodge) dodgePenalty += e.Ints[0];
                else worst[type] = Math.Max(worst[type], e.Ints[0]);
            }
            else if (type == NwRules.AcDodge) dodge += e.Ints[0];
            else best[type] = Math.Max(best[type], e.Ints[0]);
        }
        // Haste: +4; slow: -2 (they cancel each other out). Touch attacks ignore it, like natural armour.
        var (hasted, slowed) = Speed(c);
        int speedAc = hasted ? 4 : slowed ? -2 : 0;
        foreach (var (item, slot, ip) in EquippedProperties(c))
        {
            if (ip.Type == NwRules.IpAcBonus)
            {
                int type = ItemAcType(w, item, slot), v = PropertyValue(w, ip);
                if (typedAc != null && slot < EquipSlot.CreatureLeft && ForkBonusTypes.OfProperty(w, ip, false) is { } itemType && !ForkBonusTypes.NativeAc(itemType))
                { typedAc.Add(itemType, "i" + item.Id, v); continue; }
                if (bashed && slot == EquipSlot.LeftHand && type == NwRules.AcShield) continue;   // the shield is out of the way
                // DND3R：装备自身的基础 AC 和它的附魔是**同一个**护甲（盾牌）加值。
                // 比如 +1 全身甲 = 8 基础 + 1 附魔 = 护甲加值 9（而不是 8 和 1 两个池子）。
                if (pnpArmour && slot == EquipSlot.Chest && type == NwRules.AcArmour) { if (item == armour) { p.Armour += v; continue; } }
                if (pnpArmour && slot == EquipSlot.LeftHand && type == NwRules.AcShield
                    && c.Equipment.TryGetValue(EquipSlot.LeftHand, out var sh) && item == sh) { p.Shield += v; continue; }
                if (type == NwRules.AcDodge) dodge += v; else best[type] = Math.Max(best[type], v);
            }
            else if (ip.Type == NwRules.IpDecreasedAc)
            {
                int type = Math.Clamp(ip.SubType, 0, 4), v = Math.Abs(PropertyValue(w, ip));
                if (type == NwRules.AcDodge) dodgePenalty += v; else worst[type] = Math.Max(worst[type], v);
            }
            else if (versus != null && ip.Type is >= NwRules.IpAcBonusVsAlignmentGroup and <= NwRules.IpAcBonusVsSpecificAlignment
                && ItemPropertyVersus.Applies(w, ip, versus, damageType))
            {
                int type = ItemAcType(w, item, slot), v = PropertyValue(w, ip);
                if (type == NwRules.AcDodge) dodge += v; else best[type] = Math.Max(best[type], v);
            }
        }

        int natural = poly?.NaturalAC ?? c.NaturalAC;
        bool Has(int feat) => HasFeat(w, c, feat, ignoreUses: true);
        if (Has(NwRules.FeatEpicArmorSkin)) natural += Ruleset.Int(w, "EPIC_ARMOR_SKIN_NATURAL_AC_BONUS", 2);
        if (Has(NwRules.FeatBoneSkin6)) natural += 6; else if (Has(NwRules.FeatBoneSkin4)) natural += 4; else if (Has(NwRules.FeatBoneSkin2)) natural += 2;
        int rdd = EffectiveClassLevel(c, NwRules.ClassDragonDisciple);
        natural += Combat.ForkClassRules.ScaleArmor(w, c) + ForkDragons.NaturalArmor(w, c) + ForkMonsterClass.NaturalArmor(w, c) + ForkRaceFeats.NaturalArmor(w, c) + FamiliarStats.NaturalArmor(w, c)
            + Combat.AlagharRules.NaturalArmor(w, c);
        if (rdd > 0 && Has(NwRules.FeatDragonArmor)) natural += rdd >= 10 ? 4 + (rdd - 10) / 5 : rdd >= 8 ? 3 : rdd >= 5 ? 2 : 1;
        natural = BaelnornRules.NaturalArmor(c, ForkAboleth.NaturalArmor(c, natural));

        if (Has(NwRules.FeatShouDodge3)) dodge += Ruleset.Int(w, "SHOU_DISCIPLE_DODGE_AC_BONUS_3", 3);
        else if (Has(NwRules.FeatShouDodge2)) dodge += Ruleset.Int(w, "SHOU_DISCIPLE_DODGE_AC_BONUS_2", 2);
        // The Dodge feat only counts against the creature's current opponent; combat rounds apply it.
        dodge += TumbleAcBonus(w, c) + ForkFeatTables.Bonus(w, c, ForkFeatTables.Dodge);
        dodge += Combat.ManAtArmsRules.ArmorClass(w, c);   // Legendary Prowess
        dodge += Combat.UltimateRangerRules.DodgeAgainst(w, c, versus);
        int monk = ForkRelicEffects.AbilityLevel(w, c, NwRules.ClassMonk);   // request 598
        if ((monk > 0 || Has(NwRules.FeatMonkAcBonus)) && p.Armour == 0 && p.Shield == 0)
            dodge += Math.Max(0, AbilityModifier(w, c, NwRules.AbilityWis)) + (Progression.ForkVariantEffects.MonkAcScaleLost(w, c) ? 0 : monk / 5);   // 453 (2b): a variant may give up the part that grows with levels

        p.Natural = natural + best[NwRules.AcNatural] + speedAc;
        if (c.Effects.Any(e => e.Tag == NoNaturalArmorTag)) p.Natural = speedAc;
        if (pnpArmour)
        {
            // 同类型只取最高：护甲加值 = max(装备自带的基础+附魔, 其它护甲加值)，盾牌同理
            p.Armour = Math.Max(p.Armour, best[NwRules.AcArmour]);
            p.ArmourEnchant = 0;
            p.Shield = Math.Max(p.Shield, best[NwRules.AcShield]);
            p.ShieldEnchant = 0;
        }
        else
        {
            p.ArmourEnchant = best[NwRules.AcArmour];
            p.ShieldEnchant = best[NwRules.AcShield];
        }
        // A feat's shield bonus with two weapons (request 272); like other shield bonuses, only the best counts.
        if (Combat.ForkTwoWeapon.ShieldBonus(w, c) is > 0 and var twin) p.Shield = Math.Max(p.Shield, twin - p.ShieldEnchant);
        p.Shield = Math.Max(p.Shield, Combat.BrawlerRules.Block(w, c));
        if (ForkClimb.Climbing(w, c)) p.Shield = p.ShieldEnchant = 0;     // both hands on the wall
        int deflection = Math.Max(Math.Max(best[NwRules.AcDeflection], ForkDragons.Deflection(w, c)), UnearthlyGrace(w, c));
        // Request 581, hydraulic crystal: half the armour or shield bonus is a deflection bonus instead (like others, only the best counts).
        if (armour != null && ForkMaterialMore.DeflectsHalf(w, armour)) { int half = p.Armour / 2; p.Armour -= half; deflection = Math.Max(deflection, half); }
        if (ForkMaterialMore.DeflectsHalf(w, c.Equipment.GetValueOrDefault(EquipSlot.LeftHand))) { int half = p.Shield / 2; p.Shield -= half; deflection = Math.Max(deflection, half); }
        // A script's Grant to AC is typed too: it counts against what the same type already gives (request 76).
        Func<string, int>? have = typedAc == null ? null : t => t switch
        {
            "deflection" => deflection, "armor" => p.Armour + p.ArmourEnchant, "shield" => p.Shield + p.ShieldEnchant, "natural" => p.Natural, _ => typedAc.Have(t),
        };
        p.Deflection = deflection - worst[NwRules.AcDeflection] + Combat.DervishRules.ArmorBonus(w, c) + ForkBonuses.ToArmorClass(w, c, have, versus) + (typedAc?.Total ?? 0);   // like it, kept against touch and when flat-footed
        p.Dodge = Math.Min(dodge, Ruleset.Int(w, "MAX_AC_DODGE_MOD", 20)) - dodgePenalty + Combat.ForkRogueClassRules.DodgeBonus(w, c);
        p.Penalty = worst[NwRules.AcNatural] + worst[NwRules.AcArmour] + worst[NwRules.AcShield];
        return p;
    }

    /// <summary>AC modifier for a CREATURE_SIZE_* (ruleset.2da, else creaturesize.2da).</summary>
    public static int SizeACModifier(World w, int size) => size switch
    {
        1 => Ruleset.Int(w, "CREATURE_SIZE_TINY_AC_BONUS", 2),
        2 => Ruleset.Int(w, "CREATURE_SIZE_SMALL_AC_BONUS", 1),
        4 => Ruleset.Int(w, "CREATURE_SIZE_LARGE_AC_PENALTY", -1),
        5 => Ruleset.Int(w, "CREATURE_SIZE_HUGE_AC_PENALTY", -2),
        _ => w.Resources.TwoDA("creaturesize").GetInt(size, "ACATTACKMOD", size >= 7 ? -8 : size == 6 ? -4 : 0),   // PHB table 8-1
    };

    // ------------------------------------------------------------------ hit points

    /// <summary>
    /// Hit points from Constitution and feats (Toughness, Epic Toughness) on top of the rolled hit dice. Without
    /// effects and items it is the part a blueprint's or character file's MaxHitPoints holds (parity suite hp_items:
    /// nw_hen_bod_05 stores 54 and reads 62 with its boots of +2 Constitution, 54 without them).
    /// </summary>
    public static int HitPointBonus(World w, Creature c, bool effects = true, bool items = true)
    {
        // Requests 657 and 683 (MM, alternate form): a changed shape keeps its hit points, whatever the form's Constitution.
        if (!ForkBodyScores.OwnConstitution && ForkBodyScores.HasConstitution(c))
        {
            ForkBodyScores.OwnConstitution = true;
            try { return HitPointBonus(w, c, effects, items); }
            finally { ForkBodyScores.OwnConstitution = false; }
        }
        int hd = c.TotalLevel - ForkTemplateClass.EmptyDice(w, c);
        // 接口 222: an effect's undead traits take the Constitution away (3.5 undead have none).
        int bonus = effects && ForkUndeadTraits.Has(c, ForkUndeadTraits.NoConstitution) ? 0
            : hd * Modifier(AbilityScore(w, c, NwRules.AbilityCon, effects: effects, items: items));
        if (HasFeat(w, c, NwRules.FeatToughness, ignoreUses: true)) bonus += hd * Ruleset.Int(w, "FEAT_TOUGHNESS_HP_BONUS", 1);
        for (int f = NwRules.FeatEpicToughness10; f >= NwRules.FeatEpicToughness1; f--)
        {
            if (!HasFeat(w, c, f, ignoreUses: true)) continue;
            int rank = f - NwRules.FeatEpicToughness1 + 1;
            bonus += Ruleset.Int(w, $"FEAT_EPIC_TOUGHNESS_HP_BONUS_{rank}", 20 * rank);
            break;
        }
        bonus += ForkFeatTables.Bonus(w, c, ForkFeatTables.HitPoints) + ForkFeatTables.HitPointsPerLevel(w, c) + ForkIncarnum.FeatHitPoints(w, c) + ForkDraconicFeats.HitPoints(w, c) + ForkDeadFeats.HitPoints(w, c);
        if (effects && items) bonus += ForkRaceFeats.HitPoints(w, c) - ForkGraft.HitPointCost(w, c);
        return bonus + ForkDragons.HitPoints(w, c) + BaelnornRules.HitPoints(w, c) + ForkTemplates.HitPoints(c) + ForkBonuses.ToHitPoints(w, c) + ForkTemplateVampire.HitDiceBonus(w, c);   // request 550: a template's extra hit points; 675: granted "HP"
    }

    /// <summary>GetMaxHitPoints for a creature: rolled hit dice + Constitution and feat bonuses (never below 1).</summary>
    public static int MaxHitPoints(World w, Creature c)
    {
        EnsureInit(w, c);
        if (FamiliarStats.BondMaster(w, c) is { } master) return Math.Max(1, MaxHitPoints(w, master) / 2);
        return Math.Max(1, c.BaseHitPoints + HitPointBonus(w, c) + c.HitPointOffset + FamiliarTables.MasterBonus(w, c, "hp") - ForkLegacyCost.HitPoints(c));
    }

    /// <summary>Current hit points (without temporary ones), once the template's bonus is applied.</summary>
    public static int CurrentHitPoints(World w, Creature c)
    {
        EnsureInit(w, c);
        return c.CurrentHitPoints;
    }

    /// <summary>Temporary hit points from effects.</summary>
    public static int TemporaryHitPoints(GameObject o) =>
        Effects(o).Where(e => e.Type == NwRules.EffectTemporaryHitpoints).Sum(e => Math.Max(0, e.Ints[0]));

    /// <summary>
    /// Brings MaxHitPoints in line with the rules; when the maximum moves (Constitution change, level
    /// loss) current hit points move with it, like the original, down to death if they reach 0. The
    /// dead keep the maximum they died with.
    /// </summary>
    public static void SyncHitPoints(World w, Creature c)
    {
        if (c.IsDead) return;
        if (FamiliarStats.BondMaster(w, c) != null) { FamiliarStats.SyncHitPoints(w, c); return; }
        int max = MaxHitPoints(w, c);
        if (max == c.MaxHitPoints) return;
        int delta = max - c.MaxHitPoints;
        int before = c.CurrentHitPoints;
        if (before > 0 && before + delta <= 0)
        {
            // Killed by the change: like the original, the creature keeps the maximum it had.
            c.CurrentHitPoints = before + delta;
            HitPoints.CheckDeath(w, c, GameObject.InvalidId, before);
        }
        else
        {
            c.MaxHitPoints = max;
            if (before > 0) c.CurrentHitPoints = Math.Min(before + delta, max);
        }
        w.MarkChanged(c);
        if (FamiliarTables.IsPnp(w, c) && FamiliarStats.Of(w, c) is { } familiar) FamiliarStats.SyncHitPoints(w, familiar);
        if (ForkPsicrystal.Of(w, c) is { } crystal) FamiliarStats.SyncHitPoints(w, crystal);
    }

    // ------------------------------------------------------------------ skills

    public static int SkillRankBase(Creature c, int skill) => skill >= 0 && skill < c.Skills.Length && !ForkTemplates.NoSkills(c) ? c.Skills[skill] : ForkTemplates.PoolRanks(c, skill);   // request 780: SkillPool   // request 533a: a template that leaves no skills

    /// <summary>GetHasSkill: the skill exists and is usable untrained or the creature has ranks in it.</summary>
    public static bool HasSkill(World w, Creature c, int skill)
    {
        var skills = w.Resources.TwoDA("skills");
        if (skill < 0 || skill >= skills.RowCount || skills.Get(skill, "Label").Length == 0) return false;
        return skills.GetInt(skill, "Untrained") != 0 || SkillRankBase(c, skill) > 0 || ForkBonuses.Trained(w, c, skill)
            || c.Locals.Ints.Count > 0 && c.Locals.Ints.GetValueOrDefault(ForkTemplates.UntrainedPrefix + skill) != 0;   // request 685
    }

    /// <summary>
    /// Skill bonus from feats (<see cref="SkillFeatTable"/>): Skill Focus and Epic Skill Focus, racial, background and
    /// class feats whose area and time conditions hold, with their class level parts.
    /// </summary>
    public static int FeatSkillBonus(World w, Creature c, int skill) => FeatSkillBonus(w, c, skill, AllFeats(w, c).ToHashSet());

    static int FeatSkillBonus(World w, Creature c, int skill, HashSet<int> owned)
    {
        int b = 0;
        foreach (var f in SkillFeatTable.Of(w).ForSkill(skill))
            if ((owned.Contains(f.Feat) || f.Feat == NwRules.FeatAlertness && Combat.ForkStack.Alert(w, c)) && SkillFeatTable.Applies(w, c, f))
                b += f.Modifier + SkillFeatTable.ClassLevelBonus(c, f);
        return b;
    }

    /// <summary>
    /// The ability modifier a skill uses: its skills.2da KeyAbility, unless a skill feat the creature has names
    /// abilities and how to combine them (the first such feat counts): the least, the greatest, the average or the sum
    /// of their modifiers.
    /// </summary>
    static int SkillAbilityModifier(World w, Creature c, int skill, int ability, HashSet<int> owned)
    {
        foreach (var f in SkillFeatTable.Of(w).ForSkill(skill))
        {
            if (f.KeyAbilityMask == 0 || !owned.Contains(f.Feat)) continue;
            var mods = new List<int>();
            for (int a = 0; a < 6; a++) if ((f.KeyAbilityMask & (1 << a)) != 0) mods.Add(AbilityModifier(w, c, a));
            if (mods.Count == 0) break;
            int calc = f.KeyAbilityMask & (64 | 128 | 256 | 512);
            if ((calc & 64) != 0) return mods.Min();
            if ((calc & 128) != 0) return mods.Max();
            if ((calc & 256) != 0) return (int)Math.Floor(mods.Average());
            if ((calc & 512) != 0) return mods.Sum();
            return mods[0];
        }
        return ability >= 0 ? AbilityModifier(w, c, ability) : 0;
    }

    /// <summary>
    /// The check penalty one piece of armour gives (a negative number, or 0): what its fork_armor.2da kind says, and
    /// otherwise the armor.2da row its AC points at.
    /// </summary>
    public static int ArmourCheckPenaltyOf(World w, Item armour)
    {
        int said = ForkArmor.CheckPenalty(w, armour);
        return said != ForkArmor.Unknown ? said : w.Resources.TwoDA("armor").GetInt(ArmourItemAC(w, armour), "ACCHECK");
    }

    /// <summary>The armour's check penalty as a positive number, after the mithral cut (the table's figure is the source; mithral applies once, here).</summary>
    public static int ArmourCheck(World w, Item armour) => ForkMithral.Check(w, armour, Math.Abs(ArmourCheckPenaltyOf(w, armour))) + ForkDonning.CheckAdd(w, armour);

    /// <summary>The shield's check penalty as a positive number, after the mithral cut.</summary>
    public static int ShieldCheck(World w, Item shield) => ForkMithral.Check(w, shield, Math.Abs(ShieldCheckPenalty(w, shield)));

    /// <summary>The armour's arcane spell failure after the mithral cut: its fork_armor.2da kind, else the armor.2da row.</summary>
    public static int ArmourFailure(World w, Item armour)
    {
        int said = ForkArmor.SpellFailure(w, armour);
        return ForkMithral.Failure(w, armour, said != ForkArmor.Unknown ? said : w.Resources.TwoDA("armor").GetInt(ArmourItemAC(w, armour), "ARCANEFAILURE%"));
    }

    /// <summary>The shield's arcane spell failure after the mithral cut.</summary>
    public static int ShieldFailure(World w, Item shield) => ForkMithral.Failure(w, shield, ShieldSpellFailure(w, shield));

    /// <summary>Armour check penalty (positive number) from worn armour and shield.</summary>
    public static int ArmourCheckPenalty(World w, Creature c)
    {
        if (Polymorph(w, c) is { GearLocked: true }) return 0;
        int penalty = 0;
        if (c.Equipment.TryGetValue(EquipSlot.Chest, out var armour))
            penalty += ArmourCheck(w, armour);
        if (c.Equipment.TryGetValue(EquipSlot.LeftHand, out var shield))
            penalty += ShieldCheck(w, shield);
        return penalty;
    }

    /// <summary>
    /// GetSkillRank: ranks + key ability + feats + capped item/effect adjustments - armour check
    /// penalty (for skills that take it) - negative levels. -1 when the creature can't use the skill.
    /// </summary>
    public static int SkillRank(World w, Creature c, int skill, bool baseOnly = false) => SkillRank(w, c, skill, baseOnly, null);

    /// <summary>
    /// The rank for a check made for <paramref name="purpose"/> (request 113): skill effects tagged
    /// <see cref="VersusTag"/>+purpose count only in such a check, and are left out of every other.
    /// </summary>
    public static int SkillRank(World w, Creature c, int skill, string? purpose) => SkillRank(w, c, skill, false, purpose);

    /// <summary>Effect tag prefix of a skill bonus or penalty that counts only in checks made for the purposes after it (comma-separated).</summary>
    public const string VersusTag = "OW_VS:";

    /// <summary>Whether a skill effect counts in a check made for <paramref name="purpose"/> (null: an ordinary check).</summary>
    public static bool CountsFor(Effect e, string? purpose)
    {
        if (!e.Tag.StartsWith(VersusTag, StringComparison.Ordinal)) return true;
        if (string.IsNullOrEmpty(purpose)) return false;
        foreach (var p in e.Tag.AsSpan(VersusTag.Length).ToString().Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            if (string.Equals(p, purpose, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>
    /// Only the skill effects tagged for <paramref name="purpose"/> on <paramref name="skill"/> (or all skills), bonuses less
    /// penalties: for a check the engine has no skill row for (Sense Motive).
    /// </summary>
    public static int PurposeSkillBonus(World w, Creature c, int skill, string purpose)
    {
        int total = 0;
        foreach (var e in Effects(c))
        {
            if (e.Type is not (NwRules.EffectSkillIncrease or NwRules.EffectSkillDecrease) || !e.Tag.StartsWith(VersusTag, StringComparison.Ordinal)
                || !CountsFor(e, purpose) || (e.Ints[0] != skill && e.Ints[0] != NwRules.SkillAll)) continue;
            total += e.Type == NwRules.EffectSkillIncrease ? e.Ints[1] : -e.Ints[1];
        }
        return total;
    }

    static int SkillRank(World w, Creature c, int skill, bool baseOnly, string? purpose)
    {
        EnsureInit(w, c);
        if (baseOnly) return HasSkill(w, c, skill) || SkillRankBase(c, skill) > 0 ? SkillRankBase(c, skill) : 0;
        if (!HasSkill(w, c, skill)) return -1;
        var skills = w.Resources.TwoDA("skills");
        var table = SkillFeatTable.Of(w);
        var owned = AllFeats(w, c).ToHashSet();
        int total = FamiliarStats.Ranks(w, c, skill, SkillRankBase(c, skill));
        int ability = NwRules.AbilityFromLabel(skills.Get(skill, "KeyAbility"));
        total += SkillAbilityModifier(w, c, skill, ability, owned);
        total += FeatSkillBonus(w, c, skill, owned) + ForkRaceFeats.SkillBonus(w, c, skill) + Combat.KensaiRules.SkillBonus(w, c, skill)
            + Combat.ForkRogueClassRules.SkillBonus(w, c, skill) + ForkFavored.SkillBonus(w, c, skill, owned);
        total += ForkRaceSkill.Bonus(w, c, skill);
        total += ForkMaterial.SkillBonus(w, c, skill);     // request 508
        total += ForkMaterialMore.DimSkillBonus(w, c, skill);   // request 581: thistledown
        total += ForkGear.SkillBonus(w, c, skill);         // request 516
        total += ForkFeatTables.SkillBonus(w, c, skill);   // request 378
        total += ForkSkillIf.Bonus(w, c, skill);           // request 382
        total += ForkWallMaterial.SkillBonus(w, c, skill);         // request 706: search among stonework
        total += c.Locals.Ints.Count == 0 ? 0 : c.Locals.Ints.GetValueOrDefault(Progression.ForkChoice.SkillLocal + skill);   // request 654: a chosen skill bonus
        if (skills.GetInt(skill, "ArmorCheckPenalty") != 0)
        {
            bool bypass = false;
            foreach (var f in table.ForSkill(skill)) if (f.BypassArmorCheckPenalty && owned.Contains(f.Feat)) { bypass = true; break; }
            if (!bypass)
            {
                int penalty = ArmourCheckPenalty(w, c);
                total -= penalty - Math.Min(Math.Max(0, penalty), ForkMaterialMore.HideFree(w, c, skill));   // request 581: bronzewood, wildwood
            }
        }
        else if (ability is NwRules.AbilityStr or NwRules.AbilityDex) total -= ForkArmor.UnfamiliarPenalty(w, c);   // 586-1: the skills the check penalty does not already reach
        if (c.Area != null) total += table.AreaModifier(c.Area.Id, skill) + ForkPlaneAlignment.Penalty(w, c, ability);

        int dec = 0;
        var bonuses = new SpellBonuses(w, Nwnx.Plugins.NoStackPlugin.Category.Skill, penalty: false, bestItem: Combat.RulesToggles.PnpItemNoStack);
        bonuses.Calm = Combat.ForkPacified.Is(c);
        var penalties = new SpellBonuses(w, Nwnx.Plugins.NoStackPlugin.Category.Skill, penalty: true);
        bool blind = false;
        foreach (var e in Effects(c))
        {
            // Skill effects versus a race or alignment don't count in the plain rank.
            if (e.Type is NwRules.EffectSkillIncrease or NwRules.EffectSkillDecrease && (!EffectQueries.AppliesVersus(e, null) || !CountsFor(e, purpose))) continue;
            if (e.Type == NwRules.EffectSkillIncrease && (e.Ints[0] == skill || e.Ints[0] == NwRules.SkillAll)) bonuses.Add(e, e.Ints[1]);
            else if (e.Type == NwRules.EffectSkillDecrease && (e.Ints[0] == skill || e.Ints[0] == NwRules.SkillAll)) penalties.Add(e, e.Ints[1]);
            // Each negative level costs two points on skills.
            else if (e.Type == NwRules.EffectNegativeLevel) dec += 2 * e.Ints[0];
            else if (e.Type is NwRules.EffectBlindness or NwRules.EffectDarkness) blind = true;
        }
        // Blind: a penalty (4 unless a module changed it) on Dexterity skills; Discipline keeps its rank (nwnx_skillranks).
        if (blind && ability == NwRules.AbilityDex) dec += table.BlindnessPenalty;
        foreach (var (item, slot, p) in EquippedProperties(c))
        {
            if (p.SubType != skill && p.SubType != NwRules.SkillAll) continue;
            if (p.Type == NwRules.IpSkillBonus) bonuses.AddItem(item, PropertyValue(w, p), slot, p);
            else if (p.Type == NwRules.IpDecreasedSkill) penalties.AddItem(item, Math.Abs(PropertyValue(w, p)));
        }
        int inc = bonuses.Total;
        dec += penalties.Total;
        return total + Clamp(Math.Max(0, inc), Math.Max(0, dec), w.Limits.SkillBonus, w.Limits.SkillBonus) + ForkBonuses.ToSkill(w, c, skill, ForkBonusTypes.HaveFn(bonuses.Typed))
            + FamiliarTables.MasterBonus(w, c, "sk", skill) - ForkLegacyCost.Skill(c);   // 697
    }

    // ------------------------------------------------------------------ spell resistance, spell failure

    /// <summary>GetSpellResistance: best of effects, item properties and feats, less decreases.</summary>
    /// <param name="descriptors">Those of the spell asked about, for resistance that counts only against some (接口 288).</param>
    public static int SpellResistance(World w, Creature c, int descriptors = 0)
    {
        int best = FamiliarStats.SpellResistance(w, c), dec = 0;
        foreach (var e in Effects(c))
        {
            if (e.Type == NwRules.EffectSpellResistanceIncrease)
            {
                if (ForkDescriptorResistance.Limit(e) is var limit && (limit == 0 || (limit & descriptors) != 0)) best = Math.Max(best, e.Ints[0]);
            }
            else if (e.Type == NwRules.EffectSpellResistanceDecrease && !(e.Tag == ForkPowerResistance.BreachTag && ForkPowerResistance.On(w))) dec += e.Ints[0];   // request 467: Breach Power Resistance wears the power resistance only
        }
        foreach (var (_, _, p) in EquippedProperties(c))
            if (p.Type == NwRules.IpSpellResistance) best = Math.Max(best, PropertyValue(w, p));
        int monk = EffectiveClassLevel(c, NwRules.ClassMonk);
        int feat = 0;
        if (HasFeat(w, c, NwRules.FeatDiamondSoul, ignoreUses: true)) feat = Ruleset.Int(w, "DIAMOND_SOUL_SPELL_RESISTANCE_BASE", 10) + monk;
        for (int f = NwRules.FeatEpicImprovedSr10; f >= NwRules.FeatEpicImprovedSr1; f--)
        {
            if (!HasFeat(w, c, f, ignoreUses: true)) continue;
            int rank = f - NwRules.FeatEpicImprovedSr1 + 1;
            feat += Ruleset.Int(w, $"EPIC_SPELL_RESISTANCE_{rank}", 2 * rank);
            break;
        }
        best = Math.Max(Math.Max(Math.Max(Math.Max(best, feat), ForkDragons.SpellResistance(w, c)), Combat.ForkStack.SpellResistance(w, c)), ForkMonsterClass.SpellResistance(w, c));
        best = Math.Max(best, ForkAbsorbSR.Value(w, c));
        best = Math.Max(best, ForkSpellResTable.Value(w, c));   // request 470 item 2: fork_spellres, PnP
        // A spell resistance a script set stands until the creature's spell resistance effects change, and then is
        // gone (nwserver nwnx_creature_spells: 15 set, 20 from an effect, 0 once it ended).
        if (c.Overrides?.SpellResistance is int set)
        {
            if (c.Overrides.SpellResistanceEffects == CreatureOverrides.EffectStamp(c, CreatureOverrides.IsSpellResistanceEffect)) best = Math.Max(best, set);
            else c.Overrides.SpellResistance = null;
        }
        best = ForkTemplates.AdjustSpellResistance(w, c, best);   // request 696: SRAdd, SRMin
        return Math.Max(0, best - dec);
    }

    /// <summary>GetArcaneSpellFailure: armour and shield failure plus item adjustments, 0-100.</summary>
    public static int ArcaneSpellFailure(World w, Creature c, bool skipArmour = false)
    {
        int asf = 0;
        if (!skipArmour && c.Equipment.TryGetValue(EquipSlot.Chest, out var armour) && ArmourItemAC(w, armour) is var ac
            && !Combat.ForkStack.IgnoresArmourFailure(w, c, armour, ForkMithral.LighterAC(w, armour, ac)) && !Combat.MinstrelEdgeRules.IgnoresArmourFailure(w, c, ForkMithral.LighterAC(w, armour, ac)))
            asf += Math.Max(0, ArmourFailure(w, armour) - ForkMaterial.DimAsfCut(w, c, armour));   // request 508: shadowsilk in the dim
        if (c.Equipment.TryGetValue(EquipSlot.LeftHand, out var shield))
            asf += Math.Max(0, ShieldFailure(w, shield) - ForkMaterial.DimAsfCut(w, c, shield));
        foreach (var (_, _, p) in EquippedProperties(c))
            if (p.Type == NwRules.IpArcaneSpellFailure) asf += PropertyValue(w, p);
        foreach (var e in Effects(c))
            if (e.Type == NwRules.EffectArcaneSpellFailure) asf += e.Ints[0];
        return Math.Clamp(asf, 0, 100);
    }

    // ------------------------------------------------------------------ weight

    /// <summary>GetWeight of an item in tenths of pounds (see ItemRules.WeightTenths).</summary>
    public static int ItemWeight(World w, Item item) => w.Inventory.Rules.WeightTenths(item);

    /// <summary>Total weight a creature carries (equipped and inventory), in tenths of pounds.</summary>
    public static int CarriedWeight(World w, Creature c) => w.Inventory.Rules.CarriedTenths(c);
}
