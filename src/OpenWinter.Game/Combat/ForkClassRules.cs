using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Tabletop class abilities the original rules can't express (a fork addition for restored prestige classes). All of
/// it is driven by data or feats a module adds, and the changes to original behaviour are off with
/// <see cref="SkillSystem.ClassicRulesVariable"/>.
/// </summary>
public static class ForkClassRules
{
    const float MetresPerFoot = 0.3048f;

    /// <summary>
    /// fork_foe.2da: Feat, Group, Race, Bonus, Skills (skills.2da labels, comma separated), Damage (1 = also weapon
    /// damage), RangedFeet (ranged damage only this close). Within a group only the best row counts (a feat series
    /// such as +2/+4/+6); different groups add up. An optional Appearance column (appearance.2da rows, comma separated)
    /// names the foe by looks instead of by race (the Illithid Slayer's mind flayers, who share Aberration with much else).
    /// Optional GoodEvil and LawChaos columns narrow it by alignment (<see cref="Aligned"/>).
    /// </summary>
    static int FoeTotal(World w, Creature c, GameObject? target, Func<TwoDA, int, bool> wanted, string column = "Bonus")
    {
        if (target is not Creature t) return 0;
        var table = w.Resources.TwoDA("fork_foe");
        if (table.RowCount == 0) return 0;
        Dictionary<string, int>? best = null;
        for (int i = 0; i < table.RowCount; i++)
        {
            int feat = table.GetInt(i, "Feat", -1), bonus = table.GetInt(i, column, 0);
            if (feat < 0 || bonus == 0 || !wanted(table, i) || !IsFoe(table, i, t)
                || !CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) continue;
            best ??= new();
            var group = table.Get(i, "Group");
            best[group] = Math.Max(bonus, best.GetValueOrDefault(group));
        }
        return best?.Values.Sum() ?? 0;
    }

    static bool IsFoe(TwoDA table, int row, Creature t) =>
        (table.Get(row, "Appearance") is { Length: > 0 } looks && looks != "****"
            ? looks.Split(',').Any(x => int.TryParse(x, out int a) && a == t.AppearanceType)
            : t.IsRace(table.GetInt(row, "Race", -1)))
        && Aligned(table.Get(row, "GoodEvil"), t.GoodEvil, 'G', 'E') && Aligned(table.Get(row, "LawChaos"), t.LawfulChaotic, 'L', 'C');

    /// <summary>
    /// 接口 227: the optional GoodEvil and LawChaos columns of fork_foe hold the alignments the foe must have, any of
    /// the letters G/N/E (L/N/C), empty or **** for any (the Sacred Exorcist's evil outsiders: GoodEvil E).
    /// </summary>
    static bool Aligned(string wanted, int axis, char high, char low)
    {
        if (wanted.Length == 0 || wanted == "****") return true;
        char at = axis >= 70 ? high : axis <= 30 ? low : 'N';
        return wanted.ToUpperInvariant().Contains(at);
    }

    /// <summary>The bonus on a skill check made about or against this creature.</summary>
    public static int FoeSkillBonus(World w, Creature c, GameObject? target, int skill)
    {
        if (target is not Creature || skill < 0) return 0;
        string label = w.Resources.TwoDA("skills").Get(skill, "Label");
        int hunted = ForkFavoredEnemy.SkillBonus(w, c, target, skill);
        if (hunted > 0) hunted += Rules.ForkBonuses.Extra(w, c, "FavoredSkill");   // request 630: Azure Enmity
        return hunted + TableSkillBonus(w, c, target, label);
    }

    /// <summary>
    /// The bonus on caster level checks to beat this creature's spell resistance: the SpellPen column of fork_foe (the
    /// sacred exorcist's and the like; best row per group, groups add up). Both rule sets.
    /// </summary>
    public static int FoeSpellPenBonus(World w, Creature c, GameObject? target) =>
        FoeTotal(w, c, target, (_, _) => true, "SpellPen");
    /// <summary>The part of it fork_foe.2da gives.</summary>
    public static int TableSkillBonus(World w, Creature c, GameObject? target, string label) =>
        FoeTotal(w, c, target, (t, i) => t.Get(i, "Skills").Split(',').Contains(label, StringComparer.OrdinalIgnoreCase));

    /// <summary>Request 378, tabletop rules only: the attack roll bonus against this creature that fork_foe.2da gives where its Attack column is 1 (the bonus of its Bonus column; groups as for damage).</summary>
    public static int FoeAttackBonus(World w, Creature c, GameObject? target) =>
        Pnp(w) ? FoeTotal(w, c, target, (t, i) => t.GetInt(i, "Attack", 0) == 1) : 0;

    /// <summary>The weapon damage bonus against this creature; the caller has ruled out targets immune to criticals.</summary>
    public static int FoeDamageBonus(World w, Creature c, GameObject target, bool ranged, float distance) =>
        FoeTotal(w, c, target, (t, i) => t.GetInt(i, "Damage", 0) == 1
            && (!ranged || distance <= t.GetInt(i, "RangedFeet", 30) * MetresPerFoot));

    /// <summary>
    /// The classes whose class feat table has given this creature Uncanny Dodge by its level in them: how many, and
    /// their levels added up.
    /// </summary>
    public static (int Classes, int Levels) UncannyDodgeSources(World w, Creature c)
    {
        int count = 0, levels = 0;
        foreach (var cls in c.Classes.Select(x => x.Class).Distinct())
        {
            int level = CreatureRules.EffectiveClassLevel(c, cls);
            var t = CreatureRules.ClassTable(w, cls, "FeatsTable");
            for (int i = 0; i < t.RowCount; i++)
            {
                int feat = t.GetInt(i, "FeatIndex", -1), at = t.GetInt(i, "GrantedOnLevel", -1);
                if (!ProgressionRules.RowApplies(w, t, i)) continue;
                if (at < 1 || at > level || !(feat is CombatK.FeatUncannyDodge1 or ForkDeadFeats.FeatDefensiveAwareness1 || feat is >= CombatK.FeatUncannyDodge2 and <= CombatK.FeatUncannyDodge6)) continue;
                count++;
                levels += level;
                break;
            }
        }
        return (count, levels);
    }

    public static bool Pnp(World w) => w.System<SkillSystem>().PnpRules;

    // ------------------------------------------------------------------ Exotic Weapon Master
    // The stunts are feats a module adds (fixed numbers below). fork_exotic.2da says which base items are exotic weapons:
    // BaseItem, Light (1 = a light weapon), Double (1 = double weapon), Reach (1 = a long weapon).

    public const int FeatCloseQuarters = 27013, FeatDoubleWeaponDefense = 27014, FeatFlurryOfStrikes = 27017,
        FeatStunningBlow = 27020, FeatTwinExotic = 27022, FeatUncannyBlow = 27024, FeatExoticRangedDisarm = 27018, FeatExoticTrip = 27023;

    static int ExoticRow(World w, Item? item)
    {
        if (item == null) return -1;
        var t = w.Resources.TwoDA("fork_exotic");
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "BaseItem", -1) == item.BaseItem) return i;
        return -1;
    }

    public static bool IsExotic(World w, Item? item) => ExoticRow(w, item) >= 0;

    static bool Flag(World w, Item? item, string column) => ExoticRow(w, item) is int i and >= 0 && w.Resources.TwoDA("fork_exotic").GetInt(i, column, 0) == 1;

    static bool Owns(World w, Creature c, int feat) => CreatureRules.HasFeat(w, c, feat, ignoreUses: true);

    /// <summary>Exotic Sunder: 1d6 more damage when sundering with an exotic weapon.</summary>
    public static bool ExoticSunder(World w, Creature c, Item weapon) => IsExotic(w, weapon) && Owns(w, c, FeatExoticSunder);
    const int FeatExoticSunder = 27016;

    /// <summary>Twin Exotic Weapon Fighting: the same light exotic weapon in each hand.</summary>
    public static bool TwinExotic(World w, Creature c, Item? main, Item? off) =>
        main != null && off != null && main.BaseItem == off.BaseItem && Flag(w, main, "Light") && Owns(w, c, FeatTwinExotic);

    /// <summary>Flurry of Strikes: a double exotic weapon (or a long one, the spiked chain) opens the flurry mode.</summary>
    public static bool StrikesFlurry(World w, Creature c, Item? main) =>
        main != null && (Flag(w, main, "Double") || Flag(w, main, "Reach")) && Owns(w, c, FeatFlurryOfStrikes);

    /// <summary>Uncanny Blow: a one-handed exotic melee weapon with the other hand empty is swung in both hands, for double the Strength bonus.</summary>
    public static bool UncannyBlow(World w, Creature c, Item? main, Item? off) =>
        main != null && off == null && IsExotic(w, main) && !Flag(w, main, "Double") && Owns(w, c, FeatUncannyBlow);

    /// <summary>Double Weapon Defense: +1 shield bonus to AC while a double exotic weapon is in hand.</summary>
    public static int DoubleWeaponDefense(World w, Creature c)
    {
        if (!c.Equipment.TryGetValue(EquipSlot.RightHand, out var main) || !Flag(w, main, "Double") || !Owns(w, c, FeatDoubleWeaponDefense)) return 0;
        return 1;
    }

    /// <summary>Trip Attack: knock a foe down with a melee exotic weapon; +2 on the attempt when the weapon is one that trips (the whip).</summary>
    public static bool CanTripWith(World w, Item? weapon) => weapon != null && IsExotic(w, weapon);

    public static int TripWeaponBonus(World w, Item? weapon) => Flag(w, weapon, "Trip") ? 2 : 0;

    /// <summary>Ranged Disarm: a ranged exotic weapon can disarm, and counts as a light weapon for the attempt.</summary>
    public static bool CanDisarmFrom(World w, Item? weapon) => weapon != null && IsExotic(w, weapon);

    // ------------------------------------------------------------------ Invisible Blade
    // fork_blade.2da (BaseItem): the dagger-type weapons the class's sneak attack, defense and feints work with.
    public const int FeatDaggerSneak1 = 27035, FeatDaggerSneak2 = 27036, FeatDaggerSneak3 = 27037, FeatUnfettered = 27038,
        FeatBleeding = 27039, FeatFeintMastery = 27041;
    public const string BleedModeLocal = "OW_BLEED", FeintByLocal = "OW_FEINT_BY", BleedTag = "ZH_Bleed";

    public static bool IsBlade(World w, Item? item)
    {
        if (item == null) return false;
        var t = w.Resources.TwoDA("fork_blade");
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "BaseItem", -1) == item.BaseItem) return true;
        return false;
    }

    /// <summary>Dagger Sneak Attack: 1d6 / 2d6 / 3d6 more sneak damage, only with a dagger-type weapon; it adds to other sneak attack dice.</summary>
    public static int DaggerSneakDice(World w, Creature c, Item? weapon)
    {
        if (!IsBlade(w, weapon)) return 0;
        if (Owns(w, c, FeatDaggerSneak3)) return 3;
        if (Owns(w, c, FeatDaggerSneak2)) return 2;
        return Owns(w, c, FeatDaggerSneak1) ? 1 : 0;
    }

    /// <summary>Unfettered Defense: the Intelligence bonus (if any) as a bonus to AC, with no armour, no shield and only dagger-type weapons in hand.</summary>
    public static int UnfetteredDefense(World w, Creature c)
    {
        if (!Owns(w, c, FeatUnfettered) || CreatureRules.ArmourBaseAC(w, c) != 0) return 0;
        c.Equipment.TryGetValue(EquipSlot.RightHand, out var main);
        c.Equipment.TryGetValue(EquipSlot.LeftHand, out var off);
        if (!IsBlade(w, main) || off != null && !IsBlade(w, off)) return 0;
        int bonus = Math.Max(0, CreatureRules.AbilityModifier(w, c, NwRules.AbilityInt));
        // no more than a point for each level of the class (fork_classfeat.2da)
        return DervishRules.Level(w, c, FeatUnfettered) is > 0 and var level ? Math.Min(bonus, level) : bonus;
    }

    /// <summary>Bleeding Wound: the attacker has chosen to trade 1d6 sneak damage for a bleeding wound, and strikes with a dagger-type weapon.</summary>
    public static bool BleedingChosen(World w, Creature c, Item? weapon) =>
        c.Locals.Ints.GetValueOrDefault(BleedModeLocal) == 1 && Owns(w, c, FeatBleeding) && IsBlade(w, weapon);

    /// <summary>The wound itself: an effect that runs zh_cl_il_bleed every round (1 damage); several wounds add up.</summary>
    public static void StartBleeding(World w, Creature attacker, Creature target)
    {
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k.RunScript, SubType = k.Extraordinary, Creator = attacker.Id, Tag = BleedTag };
        e.Strings[3] = "zh_cl_il_bleed";
        e.Floats[0] = 6f;
        w.System<EffectSystem>().Apply(e, k.Permanent, target, 0);
    }

    /// <summary>Uncanny Feint: the target is denied its Dexterity bonus against this attacker's next attack.</summary>
    public static bool Feinted(Creature attacker, Creature target) => target.Locals.Objects.GetValueOrDefault(FeintByLocal) == attacker.Id;

    // ------------------------------------------------------------------ Dragonkith
    public const string MightyLocal = "OW_MIGHTY";

    /// <summary>
    /// fork_natac.2da (Feat, Bonus): natural armour a feat gives (the Dragonkith's scales; a series replaces itself, the best
    /// counts). It adds to the creature's own natural armour, as the tabletop rules say.
    /// </summary>
    public static int ScaleArmor(World w, Creature c)
    {
        var table = w.Resources.TwoDA("fork_natac");
        int best = 0;
        for (int i = 0; i < table.RowCount; i++)
            if (table.GetInt(i, "Bonus", 0) > best && CreatureRules.HasFeat(w, c, table.GetInt(i, "Feat", -1), ignoreUses: true)) best = table.GetInt(i, "Bonus", 0);
        return best;
    }

    /// <summary>
    /// fork_resist.2da (Feat, Class, Type, MinLevel, Amount): energy resistance a feat gives from a class level on (the
    /// Dragonkith's, chosen by element); like an item's, it counts against every source of that damage type.
    /// </summary>
    public static int FeatResistance(World w, GameObject? o, int damageType)
    {
        if (o is not Creature c) return 0;
        var table = w.Resources.TwoDA("fork_resist");
        int best = 0;
        for (int i = 0; i < table.RowCount; i++)
        {
            // Tabletop rules: a companion's row resists what the bonded dragon breathes, whatever element was picked.
            int type = table.GetInt(i, "Companion", 0) == 1 && Pnp(w) ? ForkCompanion.BreathType(c) : table.GetInt(i, "Type", 0);
            if ((type & damageType) != 0 && table.GetInt(i, "Amount", 0) > best
                && CreatureRules.EffectiveClassLevel(c, table.GetInt(i, "Class", -1)) >= table.GetInt(i, "MinLevel", 1)
                && CreatureRules.HasFeat(w, c, table.GetInt(i, "Feat", -1), ignoreUses: true)) best = table.GetInt(i, "Amount", 0);
        }
        return best;
    }

    /// <summary>Mighty Attack: the dice a prepared one adds to this attack, spent whether it hits or not (0 when none is prepared).</summary>
    public static int TakeMighty(Creature c)
    {
        int dice = c.Locals.Ints.GetValueOrDefault(MightyLocal);
        if (dice > 0) c.Locals.Ints.Remove(MightyLocal);
        return Math.Max(0, dice);
    }

    // ------------------------------------------------------------------ Flight in combat
    /// <summary>
    /// How far apart two objects are in height (m), for reach: a flier above a walker's weapon cannot be hit in melee and
    /// cannot hit a walker below it. Tabletop rules only; the classic switch keeps combat flat as the original is.
    /// </summary>
    public static float VerticalGap(World w, GameObject a, GameObject b)
    {
        float ha = (a as Creature)?.FlightAltitude ?? 0, hb = (b as Creature)?.FlightAltitude ?? 0;
        return ha == hb || !Pnp(w) ? 0 : MathF.Abs(ha - hb);
    }

    // ------------------------------------------------------------------ Uses per class level
    /// <summary>
    /// fork_levelUses.2da (Feat, Class, Mult, Add, Div): a feat whose uses a day are (class level + Add) / Div, times Mult (the
    /// Rainbow Servant's wings: one minute of flight a day per level; without Add and Div the level itself). Returns the feat.2da uses unchanged for any other feat.
    /// </summary>
    public static int LevelUses(World w, Creature c, int feat, int uses)
    {
        var table = w.Resources.TwoDA("fork_levelUses");
        for (int i = 0; i < table.RowCount; i++)
            if (table.GetInt(i, "Feat", -1) == feat)
                return (CreatureRules.EffectiveClassLevel(c, table.GetInt(i, "Class", -1)) + table.GetInt(i, "Add", 0)) / Math.Max(1, table.GetInt(i, "Div", 1)) * Math.Max(1, table.GetInt(i, "Mult", 1));
        return uses;
    }

    // ------------------------------------------------------------------ Extra domains
    /// <summary>
    /// fork_domfeat.2da (Feat, Level): the feats that stand for a bonus domain's spell of one spell level (one use a day, cast as an
    /// innate ability). Such a feat is usable only by a creature that can cast spells of that level, as the domain slot of the
    /// tabletop rules is a slot of that level.
    /// </summary>
    public static bool DomainFeatAllowed(World w, Creature c, int feat)
    {
        var table = w.Resources.TwoDA("fork_domfeat");
        for (int i = 0; i < table.RowCount; i++)
            if (table.GetInt(i, "Feat", -1) == feat)
                return Progression.ProgressionRules.HighestSpellLevel(w, c, arcaneOnly: false) >= table.GetInt(i, "Level", 1);
        return true;
    }

    // ------------------------------------------------------------------ Sacred Exorcist
    public const int FeatConsecratedPresence = 27050;

    /// <summary>
    /// Consecrated Presence: an undead creature within 20 feet of a Sacred Exorcist of level 5+ is under the consecrate
    /// spell's curse: -1 on attack rolls, damage and saving throws. 接口 228: an exorcist who stands in desecrate (or was its
    /// target) gives no -1, and there the two cancel out: an undead creature near only such exorcists loses desecrate's
    /// bonus instead (the attack, damage and save part; its temporary hit points stay). See <see cref="Rules.ForkConsecration"/>.
    /// </summary>
    public static int ConsecratedPenalty(World w, GameObject? subject)
    {
        if (subject is not Creature c || c.Race != NwRules.RacialTypeUndead || c.Area == null) return 0;
        var (consecrating, suppressed) = Rules.ForkConsecration.PresenceNear(w, c.Area, c.Position, c);
        if (consecrating) return -1;
        return suppressed ? -Rules.ForkConsecration.DesecrateBonus(c) : 0;
    }

    // ------------------------------------------------------------------ Grapple (Improved Grab)
    public const string GrabLocal = "OW_GRAB";

    /// <summary>
    /// Improved Grab: a creature whose local OW_GRAB is 1 (the brown and dire bear forms) that hits with a natural weapon
    /// starts a grapple against a smaller creature, with the grapple system's own rules (opposed checks, crushing every round,
    /// escape; tabletop rules only). The two dice are the holder's and the held creature's d20 rolls.
    /// </summary>
    public static bool TryGrab(World w, Creature attacker, Creature target, IDice dice, Item? weapon = null)
    {
        if (w.System<CombatSystem>() is { GrappleReplaced: true } combat) return !target.IsDead && combat.ImprovedGrab(attacker, target, weapon);
        if (attacker.Locals.Ints.GetValueOrDefault(GrabLocal) != 1 || target.IsDead || target == attacker || target.Size >= attacker.Size) return false;
        var grapples = w.System<GrappleSystem>();
        if (grapples.HolderOf(target) != null) return false;
        int mine = dice.Roll(20), theirs = dice.Roll(20);
        return grapples.Begin(attacker, target, mine, theirs);
    }

    // ------------------------------------------------------------------ Elocater
    public const int FeatOpportunistic2 = 27029, FeatOpportunistic4 = 27030, FeatOpportunistic6 = 27031;

    /// <summary>
    /// Opportunistic Strike: +2 (+4, +6) insight to the first attack roll and its damage against a target another creature
    /// has hurt in melee since the start of the attacker's previous round.
    /// </summary>
    public static int OpportunisticBonus(World w, Creature c, Creature target, double since)
    {
        if ((target.LastMeleeHitBy == c.Id ? target.OtherMeleeHitAt : target.LastMeleeHitAt) < since) return 0;
        if (Owns(w, c, FeatOpportunistic6)) return 6;
        if (Owns(w, c, FeatOpportunistic4)) return 4;
        return Owns(w, c, FeatOpportunistic2) ? 2 : 0;
    }

    // ------------------------------------------------------------------ Bear Warrior
    public const int FeatRagePlus = 27028, FeatScent = 4795, FeatBarbarianRage = 293;

    /// <summary>Rage +1/Day: one more use of the barbarian rage (the rage feat and its ranks 326-331).</summary>
    public static int RageUsesBonus(World w, Creature c) => Owns(w, c, FeatRagePlus) ? 1 : 0;

    public static bool HasScent(World w, Creature c) => Pnp(w) && Owns(w, c, FeatScent);

    /// <summary>Scent: a creature with the ability notices any creature in range (30 feet, changed by the wind), hidden or not (PnP rules).</summary>
    public static bool ScentDetects(World w, Creature observer, Creature scented, float distanceMetres) =>
        HasScent(w, observer) && distanceMetres <= ForkScent.RangeFeet(w, observer, scented) * MetresPerFoot;

    /// <summary>
    /// Stunning Fist is for bare hands in the tabletop rules; Stunning Blow lets a melee exotic weapon use it too. (The original
    /// lets any attack carry it, so the restriction is a tabletop-rules change that the classic switch turns off.)
    /// </summary>
    public static bool StunningFistAllowed(World w, Creature c, Item? weapon) =>
        !Pnp(w) || NaturalWeapons.IsUnarmedStrike(w, weapon) || (IsExotic(w, weapon!) && Owns(w, c, FeatStunningBlow));

    /// <summary>
    /// The counter-trip after a failed trip with an exotic weapon (tabletop rules): the target makes an opposed trip check (d20 + base
    /// attack bonus + Strength modifier + size modifier, as in a grapple) against the tripper's, and wins ties. Not against a
    /// tripper more than one size larger.
    /// </summary>
    public static bool CounterTrips(World w, Creature tripper, Creature target, IDice dice)
    {
        if (!Pnp(w) || tripper.IsDead || target.IsDead || tripper.Size > target.Size + 1) return false;
        int theirs = dice.Roll(20) + GrappleSystem.Bonus(w, target), mine = dice.Roll(20) + GrappleSystem.Bonus(w, tripper);   // Bonus counts Shaken
        return theirs >= mine;
    }

    public const string TripDropLocal = "OW_TRIP_DROP", ShakenTag = "ZH_Shaken", EndLocal = "OW_END", OtherEndTag = "ZH_END2";

    /// <summary>
    /// An item property belongs to a double weapon's other end when its tag starts with <see cref="OtherEndTag"/>
    /// (TagItemProperty(ip, "ZH_END2") from a script).
    /// </summary>
    public static bool OnOtherEnd(ItemProperty p) => p.Tag.StartsWith(OtherEndTag, StringComparison.Ordinal);

    /// <summary>
    /// A double weapon's two ends are enchanted separately (tabletop rules; classic uses every property for both ends).
    /// It only matters once some property is on the other end; until then both ends are alike, as in the original.
    /// </summary>
    public static bool EndsDiffer(World w, Item? weapon) =>
        weapon != null && Pnp(w) && Flag(w, weapon, "Double") && weapon.Properties.Any(p => p.Valid && OnOtherEnd(p) && !KensaiRules.IsPower(p));

    /// <summary>
    /// The weapon properties an attack uses: all of them, or, once the ends differ, those of the end that strikes. The
    /// other end is the one an off-hand attack strikes with, and the one an extra attack (Flurry of Strikes) or a throw
    /// uses while the creature's local OW_END is 1.
    /// </summary>
    public static IEnumerable<ItemProperty> EndProperties(World w, Creature attacker, Item weapon, bool offHand, bool extra)
    {
        bool differ = EndsDiffer(w, weapon), other = OtherEndStrikes(w, attacker, weapon, offHand, extra);
        bool signature = KensaiRules.IsSignature(w, attacker, weapon);
        foreach (var p in weapon.Properties)
        {
            if (!p.Valid || !Inventory.ItemPropertyEffects.Active(p)) continue;
            // A signature weapon's powers work for its owner only, and each end has its own.
            if (KensaiRules.IsPower(p) ? signature && (!Pnp(w) || OnOtherEnd(p) == other) : !differ || OnOtherEnd(p) == other) yield return p;
        }
    }

    /// <summary>The attack strikes with a double weapon's other end.</summary>
    public static bool OtherEndStrikes(World w, Creature attacker, Item weapon, bool offHand, bool extra) =>
        (offHand || (extra && attacker.Locals.Ints.GetValueOrDefault(EndLocal) == 1)) && Pnp(w) && Flag(w, weapon, "Double");

    /// <summary>
    /// Turns a double weapon round: each permanent property moves to the other end, keeping whatever else its tag says.
    /// Enchanting works on any property, so turning, enchanting and turning back enchants the other end. Temporary
    /// properties stay where their spells put them. Returns how many properties each end then has.
    /// </summary>
    public static (int First, int Other) SwapEnds(World w, Item weapon)
    {
        const int Permanent = 2;
        int first = 0, other = 0;
        foreach (var p in weapon.Properties)
        {
            if (!p.Valid) continue;
            if (p.DurationType == Permanent) p.Tag = OnOtherEnd(p) ? p.Tag[OtherEndTag.Length..].TrimStart(':') : p.Tag.Length == 0 ? OtherEndTag : OtherEndTag + ":" + p.Tag;
            if (OnOtherEnd(p)) other++; else first++;
        }
        KensaiRules.SwapEnds(weapon);
        w.MarkChanged(weapon);
        return (first, other);
    }

    /// <summary>The turn-the-weapon-round action, on the double weapon in the right hand.</summary>
    public static bool TurnDoubleWeapon(World w, Creature c)
    {
        var weapon = c.Equipment.GetValueOrDefault(EquipSlot.RightHand);
        string message;
        bool turned = false;
        if (!Pnp(w)) message = "The classic rules don't tell a weapon's two ends apart.";
        else if (weapon == null || !Flag(w, weapon, "Double")) message = "You aren't holding a double weapon.";
        else
        {
            var (first, other) = SwapEnds(w, weapon);
            message = $"Weapon turned round: this end has {first} properties, the other {other}.";
            turned = true;
        }
        if (c.HasPlayer) w.Output?.SendMessage(c, message);
        return turned;
    }

    public const int FeatTurnDoubleWeapon = 27077;

    /// <summary>
    /// The fork's actions that happen at once, outside the action queue, when their feat is used: the 5-foot step and
    /// turning a double weapon round. False for any other feat.
    /// </summary>
    public static bool UseInstantFeat(World w, Creature c, int feat, uint target, Location location)
    {
        if (feat == FiveFootStep.Feat) FiveFootStep.Take(w, c, w.Get(target) is { } at ? at.Position : location.Position);
        else if (feat == FeatTurnDoubleWeapon) TurnDoubleWeapon(w, c);
        else if (feat == ForkCombatFocus.FeatStrike && ForkCombatFocus.Strike(w, c)) { }   // PHB2 Combat Strike, the new version
        else if (feat == ForkCompanion.FeatKnack && Pnp(w) && ForkCompanion.KnackSpell(c) < 0) w.Scripts?.Run(ForkCompanion.KnackPickScript, c.Id);
        else return ForkManeuvers.Use(w, c, feat, target);
        return true;
    }

    /// <summary>
    /// The creature local that says a character is psionically focused. The module's psionics own it (PRC8's Psionic
    /// Focus feat sets it after a Concentration check, and its psionic feats and resting clear it); the rules here only
    /// read it, so a character has one focus.
    /// </summary>
    public const string PsionicFocusLocal = "PRC_PsionicFocus";

    public const int FeatCerebralBlind = 27078, FeatBreachPowerResistance = 27079, FeatCerebralImmunity = 27080;

    /// <summary>Focused, and awake and alive to hold it.</summary>
    public static bool PsionicallyFocused(Creature c) =>
        c.Locals.Ints.GetValueOrDefault(PsionicFocusLocal) != 0 && !c.IsDead && !c.Effects.Any(e => e.Type == CombatK.EffectSleep);

    /// <summary>Cerebral Immunity: while focused, nothing that affects the mind does, unless it is let through.</summary>
    public static bool CerebralImmunity(World w, Creature c, int immunity) =>
        immunity == NwRules.ImmunityMind && c.Locals.Ints.GetValueOrDefault(ForkPsiClassRules.OpenMindLocal) == 0 && PsionicallyFocused(c) && CreatureRules.HasFeat(w, c, FeatCerebralImmunity, ignoreUses: true);

    /// <summary>Breach Power Resistance: while focused, a melee hit, or a ranged one within 30 feet, wears the target's resistance down.</summary>
    public static bool BreachesResistance(World w, Creature attacker, bool ranged, float distance) =>
        PsionicallyFocused(attacker) && (!ranged || distance <= 30 * MetresPerFoot)
        && CreatureRules.HasFeat(w, attacker, FeatBreachPowerResistance, ignoreUses: true);

    /// <summary>
    /// fork_commonfeat.2da (Feat): feats every creature with a class level has (the tabletop's actions that need no feat, such as
    /// sunder). Added when a creature is built, so they show up on its sheet and bar.
    /// </summary>
    public static void AddCommonFeats(World w, Creature c)
    {
        if (c.Classes.Count == 0) return;
        var table = w.Resources.TwoDA("fork_commonfeat");
        for (int i = 0; i < table.RowCount; i++)
            if (table.GetInt(i, "Feat", -1) is >= 0 and var feat && !c.Feats.Contains(feat)) c.Feats.Add(feat);
    }

    /// <summary>Shaken (the SHAKEN condition of <see cref="Rules.ForkConditions"/>, or a ZH_Shaken effect; Show Off, fear auras, Frighten): -2 on ability checks: here opposed Strength and grapple checks, initiative, the Strength swim and the drowning checks.</summary>
    public static int AbilityCheckPenalty(Creature c) => (Rules.ForkConditions.IsShaken(c) ? -2 : 0) + Rules.ForkConditions.AbilityCheckPenalty(c);

    /// <summary>
    /// What a creature adds to a check of one ability besides the ability's own modifier (request 64): the shaken
    /// penalty and what scripts granted to "Check:Str" … "Check:Cha" and "Check:All" (tabletop rules). With
    /// <paramref name="rolled"/> the die is being thrown now: what was declared for one roll (Devil's Favor,
    /// <see cref="Rules.ForkOnceBonus.CheckBonus"/>) is added and spent. The engine's own ability checks ask here:
    /// initiative, the opposed Strength or Dexterity checks of trip, bull rush and overrun, the Strength swim, and the
    /// Constitution checks for breath. A grapple check is not an ability check and only takes the penalty.
    /// </summary>
    public static int AbilityCheck(World w, Creature c, int ability, bool rolled = false) =>
        AbilityCheckPenalty(c) + Rules.ForkBonuses.ToCheck(w, c, ability) + Rules.ForkRelicEffects.Check(w, c, ability)   // request 651
        + Rules.ForkTemplateCond.CheckBonus(c)   // request 780
        + (rolled ? Rules.ForkRaceFeats.TakeFavor(w, c, Rules.ForkRaceFeats.FavorCheck) + Rules.ForkOnceBonus.TakeCheck(w, c, ability) + Rules.ForkLuck.TakeLuck(w, c, Rules.ForkLuck.Check) : 0);

    /// <summary>The tripper's choice after a failed trip (a feat on the bar toggles it): drop the weapon, or fall.</summary>
    public static bool DropsWeaponToAvoidFall(Creature tripper) =>
        tripper.Locals.Ints.GetValueOrDefault(TripDropLocal) == 1 && tripper.Equipment.GetValueOrDefault(EquipSlot.RightHand) is { Plot: false };

    /// <summary>Close-Quarters Combat: shooting an exotic ranged weapon provokes no attack of opportunity.</summary>
    public static bool NoShotProvocation(World w, Creature shooter, Item? weapon) =>
        weapon != null && IsExotic(w, weapon) && Owns(w, shooter, FeatCloseQuarters) || SoulbowRules.NoShotProvocation(w, shooter, weapon);
}
