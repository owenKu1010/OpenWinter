using System.Numerics;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The Incantatrix (a fork addition, Player's Guide to Faerûn): metamagic used on the fly. Its abilities are feats a
/// module adds (fixed ids below). Those that need a metamagic offer the ones the character has as the feat's sub-radial,
/// and happen at once, outside the action queue. All of it is off under the classic switch.
/// </summary>
public static class ForkIncantatrix
{
    public const int FeatCooperative = 27610, FeatMetamagicEffect = 27611, FeatSpellTrigger = 27612,
        FeatInstant1 = 27613, FeatInstant2 = 27614, FeatSnatchSpell = 27615, FeatImprovedMetamagic = 27616;

    const int CraftWand = 946, CraftStaff = 2928;
    const int MagicStaff = 45, MagicWand = 46, EnchantedWand = 106;
    const int WizardClass = 10;
    internal const float Adjacent = 2.5f, SnatchRange = 9.144f;
    internal const float AreaReach = 3f;
    const float CooperativeSeconds = 6f;
    const int Extend = 2, Silent = 16, Still = 32, Quicken = 8;

    /// <summary>A sub-radial id that names a metamagic value instead of a spell.</summary>
    public const int SubMeta = 0x40000000;

    /// <summary>Creature locals: the metamagic armed for the next wand or staff use, and the cooperative metamagic waiting on an ally.</summary>
    public const string TriggerLocal = "OW_TRIGGER_META", CoopMetaLocal = "OW_COOP_META", CoopByLocal = "OW_COOP_BY", CoopUntilLocal = "OW_COOP_UNTIL";

    public static bool NeedsMetamagic(int feat) => feat is FeatCooperative or FeatMetamagicEffect or FeatSpellTrigger or FeatInstant1 or FeatInstant2;

    static bool Pnp(World w) => ForkClassRules.Pnp(w);

    static bool Has(World w, Creature c, int feat) => CreatureRules.HasFeat(w, c, feat, ignoreUses: true);

    /// <summary>The metamagic values the creature has the feats for (the original six and the module's added ones).</summary>
    public static IEnumerable<(int Meta, int Feat, string Suffix)> Owned(World w, Creature c)
    {
        foreach (var (meta, feat) in new[] { (1, 11), (Extend, 12), (4, 25), (Quicken, 29), (Silent, 33), (Still, 37) })
            if (Has(w, c, feat)) yield return (meta, feat, "");
        foreach (var m in ForkMetaMagic.Listed(w))
            if (Has(w, c, m.Feat)) yield return m;
    }

    /// <summary>The metamagic an ability offers this creature.</summary>
    public static IEnumerable<(int Meta, int Feat, string Suffix)> Choices(World w, Creature c, int ability) => Owned(w, c).Where(m => ability switch
    {
        // Cooperative metamagic can't give Silent, Still or Quicken Spell.
        FeatCooperative => m.Meta is not (Silent or Still or Quicken),
        // On a spell already in effect only the ones that change how long it lasts can still act.
        FeatMetamagicEffect => m.Meta == Extend || m.Meta == ForkMetaMagic.Persistent,
        // Still Spell does nothing for a wand or staff.
        FeatSpellTrigger => m.Meta != Still,
        _ => true,
    });

    /// <summary>The ability used with its chosen sub-radial (a metamagic, or none for Snatch Spell). False for any other feat.</summary>
    public static bool Use(World w, Creature c, int feat, int sub, uint target, Location location)
    {
        if (!NeedsMetamagic(feat) && feat != FeatSnatchSpell) return false;
        if (!Pnp(w)) { Say(w, c, "The classic rules don't have this ability."); return true; }
        if (!CreatureRules.HasFeat(w, c, feat)) { Say(w, c, "You have no uses of it left."); return true; }
        if (feat == FeatSnatchSpell) { Snatch(w, c, w.Get(target) as Creature); return true; }
        int meta = sub >= SubMeta ? sub - SubMeta : 0;
        if (meta == 0 || !Choices(w, c, feat).Any(m => m.Meta == meta)) { Say(w, c, "Choose one of your metamagic feats."); return true; }
        bool spent = feat switch
        {
            FeatInstant1 or FeatInstant2 => ArmInstant(w, c, meta),
            FeatCooperative => ArmCooperative(w, c, w.Get(target) as Creature, meta),
            FeatMetamagicEffect => ApplyToEffect(w, c, w.Get(target), location, meta),
            _ => ArmTrigger(w, c, meta),
        };
        if (spent) CreatureRules.AdjustFeatUses(w, c, feat, -1);
        return true;
    }

    static void Say(World w, Creature c, string text)
    {
        if (c.HasPlayer) w.Output?.SendMessage(c, text);
    }

    // ------------------------------------------------------------------ instant metamagic

    static bool ArmInstant(World w, Creature c, int meta)
    {
        c.Locals.Ints[InstantLocal] = meta;
        Say(w, c, "Instant metamagic: your next spell takes it without a higher slot.");
        return true;
    }

    /// <summary>The creature local holding the metamagic Instant Metamagic waits to put on a spell.</summary>
    public const string InstantLocal = "OW_INSTANT_META";

    /// <summary>
    /// The waiting instant metamagic a cast from a slot would get: the spell can take it, doesn't have it already, and
    /// with it the spell would still fit a slot level the caster has. Otherwise 0, and it keeps waiting.
    /// </summary>
    public static int PendingInstant(World w, Creature c, int spell, int cls, int level, int slotMeta)
    {
        if (!c.Locals.Ints.TryGetValue(InstantLocal, out int meta) || meta == 0 || !Pnp(w)) return 0;
        int bit = ForkMetaMagic.Base(meta);
        if ((ForkMetaMagic.Base(slotMeta) & bit) != 0 || (SpellTable.MetaMagicMask(w, spell) & bit) != bit) return 0;
        if (cls != NwRules.ClassInvalid && level + ForkMetaMagic.TotalCost(w, c, slotMeta) + ForkMetaMagic.TotalCost(w, c, meta) > HighestSlotLevel(w, c, cls)) return 0;
        return meta;
    }

    /// <summary><see cref="PendingInstant"/>, using it up when it applies.</summary>
    public static int TakeInstant(World w, Creature c, int spell, int cls, int level, int slotMeta)
    {
        int meta = PendingInstant(w, c, spell, cls, level, slotMeta);
        if (meta != 0) c.Locals.Ints.Remove(InstantLocal);
        return meta;
    }

    /// <summary>The highest spell level the creature has slots for in a class.</summary>
    public static int HighestSlotLevel(World w, Creature c, int cls)
    {
        for (int level = 9; level >= 0; level--)
            if (CreatureRules.SpellSlots(w, c, cls, level) > 0) return level;
        return -1;
    }

    // ------------------------------------------------------------------ cooperative metamagic and metamagic effect

    /// <summary>The Spellcraft DC of using metamagic on another's spell: 18 + 3 for each level of the modified spell.</summary>
    public static int Dc(int modifiedLevel) => 18 + 3 * modifiedLevel;

    static bool ArmCooperative(World w, Creature c, Creature? ally, int meta)
    {
        if (ally == null || ally == c || ally.Area != c.Area || w.Factions.IsEnemyOf(c, ally) || Vector3.Distance(c.Position, ally.Position) > Adjacent)
        {
            Say(w, c, "Choose an ally next to you who is about to cast.");
            return false;
        }
        ally.Locals.Ints[CoopMetaLocal] = meta;
        ally.Locals.Objects[CoopByLocal] = c.Id;
        ally.Locals.Floats[CoopUntilLocal] = (float)w.Time + CooperativeSeconds;
        w.System<CombatSystem>().ProvokeAttacksOfOpportunity(c, "cooperative metamagic");
        Say(w, c, "Ready: the ally's next spell this round takes your metamagic if your Spellcraft check succeeds.");
        return true;
    }

    /// <summary>
    /// The metamagic an incantatrix standing by adds to this cast, or 0. <paramref name="level"/> is the spell's own
    /// level for the caster's class. The offer is used up by the cast whether or not the check succeeds.
    /// </summary>
    public static int TakeCooperative(World w, Creature caster, int spell, int level, int slotMeta)
    {
        if (!caster.Locals.Ints.Remove(CoopMetaLocal, out int meta) || !Pnp(w)) return 0;
        var helper = w.Get(caster.Locals.Objects.GetValueOrDefault(CoopByLocal)) as Creature;
        if (helper == null || helper.IsDead || helper.Area != caster.Area || w.Time > caster.Locals.Floats.GetValueOrDefault(CoopUntilLocal)
            || Vector3.Distance(helper.Position, caster.Position) > Adjacent) return 0;
        int bit = ForkMetaMagic.Base(meta);
        if ((ForkMetaMagic.Base(slotMeta) & bit) != 0 || (SpellTable.MetaMagicMask(w, spell) & bit) != bit) return 0;
        int modified = level + ForkMetaMagic.TotalCost(w, null, slotMeta) + ForkMetaMagic.TotalCost(w, helper, meta);
        return w.System<SkillSystem>().Check(helper, SkillIds.Spellcraft, Dc(modified)).Success ? meta : 0;
    }

    /// <summary>
    /// Extend or Persistent Spell put on a spell already in effect on a creature, or on the lasting area standing where
    /// the incantatrix points. She must be next to it. The check is Spellcraft against 18 + 3 × the modified level.
    /// </summary>
    static bool ApplyToEffect(World w, Creature c, GameObject? target, Location location, int meta)
    {
        var effects = w.System<EffectSystem>();
        int spell = -1;
        uint creator = GameObject.InvalidId;
        Vector3 at;
        if (target is Creature t)
        {
            at = t.Position;
            var k = EffectConstants.Of(w);
            if (t.Effects.LastOrDefault(e => !e.Hidden && e.SpellId >= 0 && e.DurationType == k.Temporary) is { } last)
                (spell, creator) = (last.SpellId, last.Creator);
        }
        else
        {
            at = location.Position;
            if (w.AllObjects.OfType<AreaOfEffect>().Where(a => a.Area == c.Area && a.SpellId >= 0 && a.ExpiresAt > 0 && Vector3.Distance(a.Position, at) <= AreaReach)
                    .OrderBy(a => Vector3.Distance(a.Position, at)).FirstOrDefault() is { } area)
                (spell, creator, at) = (area.SpellId, area.Creator, area.Position);
        }
        if (spell < 0 || Vector3.Distance(c.Position, at) > (target is Creature ? Adjacent : AreaReach))
        {
            Say(w, c, "There is no lasting spell next to you there.");
            return false;
        }
        int bit = ForkMetaMagic.Base(meta);
        if (meta == ForkMetaMagic.Persistent && (SpellTable.MetaMagicMask(w, spell) & bit) != bit)
        {
            Say(w, c, "That spell can't be made persistent.");
            return false;
        }
        w.System<CombatSystem>().ProvokeAttacksOfOpportunity(c, "metamagic effect");
        int modified = Math.Max(0, SpellTable.Innate(w, spell)) + ForkMetaMagic.TotalCost(w, c, meta);
        if (!w.System<SkillSystem>().Check(c, SkillIds.Spellcraft, Dc(modified)).Success)
        {
            Say(w, c, "The spell doesn't take your metamagic.");
            return true; // the attempt spends the use
        }
        if (meta == Extend) effects.Stretch(0, creator, spell, 2f, new HashSet<uint>());
        else effects.Persist(0, creator, spell, ForkMetaMagic.PersistentSeconds, new HashSet<uint>());
        Say(w, c, "The spell takes your metamagic.");
        return true;
    }

    // ------------------------------------------------------------------ metamagic spell trigger

    static bool ArmTrigger(World w, Creature c, int meta)
    {
        c.Locals.Ints[TriggerLocal] = meta;
        Say(w, c, "Your next wand or staff takes the metamagic, spending extra charges.");
        return true;
    }

    /// <summary>
    /// The metamagic armed for this wand or staff use and the extra charges it costs (the levels it would add to a
    /// slot), or (0, 0). The item needs the charges and the creature the feat that makes such an item; the choice is
    /// kept until an item takes it.
    /// </summary>
    public static (int Meta, int Charges) TakeTrigger(World w, Creature user, Item item, int spell, int chargesPerUse)
    {
        var taken = PendingTrigger(w, user, item, spell, chargesPerUse);
        if (taken.Meta != 0) user.Locals.Ints.Remove(TriggerLocal);
        return taken;
    }

    /// <summary><see cref="TakeTrigger"/> without taking it.</summary>
    public static (int Meta, int Charges) PendingTrigger(World w, Creature user, Item item, int spell, int chargesPerUse)
    {
        if (!user.Locals.Ints.TryGetValue(TriggerLocal, out int meta) || meta == 0 || !Pnp(w) || chargesPerUse <= 0) return (0, 0);
        int craft = item.BaseItem is MagicWand or EnchantedWand ? CraftWand : item.BaseItem == MagicStaff ? CraftStaff : -1;
        if (craft < 0 || !Has(w, user, craft)) return (0, 0);
        int bit = ForkMetaMagic.Base(meta), extra = ForkMetaMagic.TotalCost(w, user, meta);
        if ((SpellTable.MetaMagicMask(w, spell) & bit) != bit || item.Charges < chargesPerUse + extra) return (0, 0);
        return (meta, extra);
    }

    // ------------------------------------------------------------------ snatch spell

    /// <summary>
    /// Takes over another's summoned creature within 30 feet: an opposed caster level check, +2 for a divine caster's.
    /// It stays hers for as long as the original summoning lasts.
    /// </summary>
    static void Snatch(World w, Creature c, Creature? summon)
    {
        if (summon == null || summon.AssociateType != EffectConstants.Of(w)["ASSOCIATE_TYPE_SUMMONED"] || w.Get(summon.Master) is not Creature master || master == c
            || summon.Area != c.Area || Vector3.Distance(c.Position, summon.Position) > SnatchRange)
        {
            Say(w, c, "Choose another caster's summoned creature within 30 feet.");
            return;
        }
        var dice = w.System<CombatSystem>().Dice;
        int mine = dice.Roll(20) + BestCasterLevel(w, c, out _);
        int theirs = dice.Roll(20) + BestCasterLevel(w, master, out bool divine);
        if (divine) theirs += 2;
        if (mine <= theirs)
        {
            Say(w, c, $"Snatch Spell fails ({mine} against {theirs}).");
            return;
        }
        summon.Actions.Clear();
        summon.Master = c.Id;
        summon.Faction = c.Faction;
        summon.InCombat = false;
        w.MarkChanged(summon);
        Say(w, c, $"The summoned creature is yours ({mine} against {theirs}).");
    }

    /// <summary>The creature's highest caster level, and whether that class casts divine spells (a creature without a class casts at its level).</summary>
    internal static int BestCasterLevel(World w, Creature c, out bool divine)
    {
        int best = 0;
        divine = false;
        var classes = w.Resources.TwoDA("classes");
        foreach (var cc in c.Classes.Where(x => CreatureRules.IsSpellCaster(w, x.Class)))
            if (CreatureRules.CasterLevel(w, c, cc.Class) is var level && level > best)
                (best, divine) = (level, classes.GetInt(cc.Class, "Arcane") == 0);
        return best > 0 ? best : c.TotalLevel;
    }

    // ------------------------------------------------------------------ class feat choices

    /// <summary>
    /// fork_pickone.2da (Class, Level, Feat, School): at that level of the class exactly one of the listed feats must be
    /// chosen (the incantatrix's prohibited school), and they can't be chosen at any other time. A row with a School
    /// isn't offered to a character that already gave that school up or specialises in it. A row with a Min needs the class
    /// level plus the Intelligence modifier (without items and effects) to reach it (the loremaster's secrets).
    /// </summary>
    public static List<int> PickOne(World w, int cls, int level)
    {
        var t = w.Resources.TwoDA("fork_pickone");
        var list = new List<int>();
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "Class", -1) == cls && t.GetInt(i, "Level", -1) == level && t.GetInt(i, "Feat", -1) is >= 0 and var feat) list.Add(feat);
        return list;
    }

    /// <summary>Whether the group of that class level gives up a school (its rows name one).</summary>
    public static bool PickIsSchool(World w, int cls, int level)
    {
        var t = w.Resources.TwoDA("fork_pickone");
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "Class", -1) == cls && t.GetInt(i, "Level", -1) == level && t.GetInt(i, "School", -1) >= 0) return true;
        return false;
    }

    /// <summary>Whether a pick-one feat may be offered now: only at its level, and not for a school already given up or specialised in.</summary>
    public static bool PickAllowed(World w, Creature c, int cls, int level, int feat)
    {
        var t = w.Resources.TwoDA("fork_pickone");
        bool listed = false;
        for (int i = 0; i < t.RowCount; i++)
        {
            if (t.GetInt(i, "Feat", -1) != feat) continue;
            listed = true;
            if (t.GetInt(i, "Class", -1) != cls || t.GetInt(i, "Level", -1) != level) continue;
            if (t.GetInt(i, "Min", 0) is > 0 and var min
                && level + CreatureRules.Modifier(CreatureRules.AbilityScore(w, c, NwRules.AbilityInt, baseOnly: true)) < min) return false;
            int school = t.GetInt(i, "School", -1);
            return school < 0 || !c.Classes.Any(x => x.Barred.Contains(school) || (x.Class == WizardClass && x.School == school));
        }
        return !listed;
    }

    /// <summary>Whether the creature gave up a school: as a specialist, by the fixed opposite of a school chosen without that choice, or by a class feat.</summary>
    public static bool GaveUp(World w, Creature c, int school)
    {
        var schools = w.Resources.TwoDA("spellschools");
        foreach (var cc in c.Classes)
        {
            if (cc.Barred.Contains(school)) return true;
            if (cc.Barred.Count == 0 && cc.School > 0 && schools.GetInt(cc.School, "Opposition", -1) == school) return true;
        }
        var bans = w.Resources.TwoDA("fork_banschool");
        for (int i = 0; i < bans.RowCount; i++)
            if (bans.GetInt(i, "School", -1) == school && bans.GetInt(i, "Feat", -1) is >= 0 and var feat && Has(w, c, feat)) return true;
        return false;
    }

    // ------------------------------------------------------------------ uses per day

    /// <summary>fork_abiluses.2da (Feat, Base, Ability): uses per day of Base + the ability's modifier, at least one.</summary>
    public static int AbilityUses(World w, Creature c, int feat, int uses)
    {
        var t = w.Resources.TwoDA("fork_abiluses");
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "Feat", -1) == feat)
                return Math.Max(1, t.GetInt(i, "Base", 0) + CreatureRules.AbilityModifier(w, c, t.GetInt(i, "Ability", NwRules.AbilityInt)));
        return uses;
    }

    // ------------------------------------------------------------------ improved metamagic

    /// <summary>Improved Metamagic: each metamagic adds one level less, never less than one.</summary>
    public static int Improve(World w, Creature c, int cost) => cost > 1 && Pnp(w) && Has(w, c, FeatImprovedMetamagic) ? cost - 1 : cost;
}
