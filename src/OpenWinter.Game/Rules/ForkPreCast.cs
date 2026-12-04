using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Society;
using OpenWinter.Game.Spells;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The engine's own checks before a spell takes effect (PnP rules only), so that spell scripts that don't include PRC's
/// x2_inc_spellhook (X2PreSpellCastCode) get them too. Asked as conjuring ends, after the counterspell and the other
/// losses, before the slot is spent; not for items (a scroll or wand carries its components) nor fake casts.
/// <list type="number">
/// <item>Grappling (this engine's grapple either side, or PRC8's IsGrappled; PHB 3.5 p.156): a spell with a somatic
/// component can't be cast unless stilled; any other needs Concentration DC 20 + the spell's level. Failing loses it. A
/// spell that takes longer than a standard action (fork_casttime over 6 seconds) can't be cast at all (request 141).</item>
/// <item>Costly components (fork_spellcomp, <see cref="SpellTable.ComponentGold"/>, PHB 3.5 p.174), for a caster that
/// pays (<see cref="Pays"/>: players and their henchmen; other creatures carry what their spells need): the caster needs
/// the gold and the XP, and may not spend so much XP that it would lose a level; without them the spell isn't cast and
/// the slot is kept. Cast, both are paid. A cost may grow with the target's Hit Dice or with units a script names
/// (<see cref="Cost"/>). A class with classes.2da ForkCompToXP n (the beholder mage, Lords of Madness p.43) carries no
/// materials: it pays no gold, and XP of the gold cost divided by n (at least 1) instead.</item>
/// <item>A focus (fork_spellcomp Focus, an item's tag or blueprint): a caster that pays must hold it; it isn't spent.
/// Without it the spell isn't cast and the slot is kept ("focus").</item>
/// <item>The spell component pouch (<see cref="PnpRule.ComponentPouch"/>, off unless chosen): a caster that pays needs a
/// pouch (<see cref="PouchTag"/>) for a spell with unpriced materials or focus (fork_spellcomp M), and a divine caster a
/// holy symbol (<see cref="HolySymbolTag"/>) for one with a divine focus (DF); else "pouch", the slot kept.</item>
/// <item>The Book of Exalted Deeds' components (<see cref="ForkSpellRites"/>): "celestial" or "abstinence", the slot kept;
/// the sacrifice is paid after the spell's impact.</item>
/// <item>The NWNX event <see cref="Event"/> on the caster: SPELL_ID, CLASS, LEVEL, TARGET. Skipping it loses the spell.</item>
/// </list>
/// The module local <see cref="OffLocal"/> = 1 turns them off (a module that keeps PRC's checks). While the impact script
/// of a spell that passed them runs, <see cref="DoneLocal"/> on the caster is the spell's number, so PRC's checks can
/// skip what was already asked (OW_PreCastDone).
/// </summary>
public static class ForkPreCast
{
    public const string OffLocal = "OW_PRECAST_OFF", DoneLocal = "OW_PRECAST_DONE";
    public const string Event = "OW_ON_PRECAST";
    /// <summary>Module local int: 1, every caster pays components (else only <see cref="Pays"/>'s).</summary>
    public const string PayersLocal = "OW_PRECAST_PAYERS";
    /// <summary>Creature local int: 1, this creature pays its components; -1, it doesn't (over the rest).</summary>
    public const string PaysLocal = "OW_PRECAST_PAYS";
    /// <summary>Creature local int: the units a cost "per unit" counts (fork_spellcomp Per 2), set by a script before the
    /// cast (the spell bound to a hallow, the undead's Hit Dice, the extra travellers); cleared once paid.</summary>
    public const string UnitsLocal = "OW_COMP_UNITS";
    /// <summary>Tags of the spell component pouch and of a holy symbol (any item with that tag, carried or worn).</summary>
    public const string PouchTag = "OW_COMPONENT_POUCH", HolySymbolTag = "OW_HOLY_SYMBOL";
    const int SkillConcentration = 1, GrappleDC = 20;
    const float StandardAction = 6f;

    public static bool On(World w) => Combat.ForkClassRules.Pnp(w) && w.Module.Locals.Ints.GetValueOrDefault(OffLocal) == 0;

    /// <summary>Whether the creature is in a grapple: holding or held in this engine's, or marked by PRC8's.</summary>
    public static bool Grappling(World w, Creature c)
    {
        var g = w.System<GrappleSystem>();
        return g.HolderOf(c) != null || g.IsHolding(c) || c.Locals.Ints.GetValueOrDefault(GrappleSystem.PrcLocal) != 0;
    }

    /// <summary>
    /// Asks the checks for one cast. Null when it goes on; else why it doesn't: "grappled" (lost), "components" (not cast,
    /// the slot kept) or "precast" (lost, an event script said no).
    /// </summary>
    public static string? Check(World w, Creature c, int spell, int spellClass, int spellLevel, int meta, uint target)
    {
        if (!On(w)) return null;
        if (Grappling(w, c))
        {
            // Request 141: while grappling only a spell of one standard action or less can be cast (PHB 3.5 p.156): a longer one is lost.
            if (ForkCastTimes.Of(w, spell, -1, c).Seconds > StandardAction) return "grappled";
            if (SpellTable.Somatic(w, spell) && (meta & NwRules.MetaStill) == 0) return "grappled";
            if (!CreatureRules.SkillCheck(w, c, SkillConcentration, GrappleDC + Math.Max(0, spellLevel))) return "grappled";
        }
        if (ForkFormCasting.Lacking(w, c, spell, meta) is { } lacking) return lacking;
        if (Pays(w, c))
        {
            var (gold, xp) = Cost(w, spell, spellClass, c, target);
            if (gold > c.Gold || xp > 0 && c.Experience - xp < CreatureRules.XPForLevel(w, c.TotalLevel)) return "components";
            if (!HasFocus(w, c, spell)) return "focus";
            if (!HasPouch(w, c, spell, spellClass)) return "pouch";
        }
        if (ForkSpellRites.Check(w, c, spell) is { } rite) return rite;
        var ev = NwnxEvent.Begin(w, Event, c);
        if (ev != null && ev.Add("SPELL_ID", spell).Add("CLASS", spellClass).Add("LEVEL", spellLevel).Add("TARGET", target).Fire()) return "precast";
        return null;
    }

    /// <summary>
    /// Whether this caster pays for its components (PHB 3.5 p.174 assumes a monster or NPC has what its spells need):
    /// a player, a creature a player controls, or a player's henchman. The module's <see cref="PayersLocal"/> = 1 makes
    /// every caster pay; the creature's own <see cref="PaysLocal"/> (1 or -1) decides over both.
    /// </summary>
    public static bool Pays(World w, Creature c)
    {
        int own = c.Locals.Ints.GetValueOrDefault(PaysLocal);
        if (own != 0) return own > 0;
        if (w.Module.Locals.Ints.GetValueOrDefault(PayersLocal) == 1) return true;
        return c.IsPC || c.HasPlayer || c.AssociateType == AssociateService.Henchman && TrapSystem.PlayerOf(w, c) != null;
    }

    /// <summary>
    /// What the spell's components cost a caster of this class: gold and XP as fork_spellcomp has them, or for a class
    /// with classes.2da ForkCompToXP n no gold and the gold's n-th part (at least 1) more XP. A row with Per adds PerGold
    /// and PerXP for each unit: 1, each Hit Die of the target creature; 2, each of the caster's <see cref="UnitsLocal"/>.
    /// MinXP is the least XP it costs once anything is owed (a simulacrum, 1000).
    /// </summary>
    public static (int Gold, int Xp) Cost(World w, int spell, int spellClass, Creature? caster = null, uint target = GameObject.InvalidId)
    {
        int gold = SpellTable.ComponentGold(w, spell), xp = SpellTable.ComponentXp(w, spell);
        var (per, perGold, perXp, minXp) = SpellTable.ComponentScale(w, spell);
        int units = per switch
        {
            1 => w.Get<Creature>(target) is { } t ? t.TotalLevel : 0,
            2 => caster?.Locals.Ints.GetValueOrDefault(UnitsLocal) ?? 0,
            _ => 0,
        };
        if (units > 0) { gold += perGold * units; xp += perXp * units; }
        if (minXp > 0 && xp > 0 && xp < minXp) xp = minXp;
        int part = spellClass >= 0 ? w.Resources.TwoDA("classes").GetInt(spellClass, "ForkCompToXP", 0) : 0;
        return part > 0 && gold > 0 ? (0, xp + Math.Max(1, gold / part)) : (gold, xp);
    }

    /// <summary>Whether the caster holds the spell's focus (fork_spellcomp Focus: an item's tag or blueprint), or it needs none.</summary>
    public static bool HasFocus(World w, Creature c, int spell)
    {
        string focus = SpellTable.ComponentFocus(w, spell);
        return focus.Length == 0 || w.Inventory.AllItems(c).Any(i =>
            i.Tag.Equals(focus, StringComparison.OrdinalIgnoreCase) || i.ResRef.Equals(focus, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Under <see cref="PnpRule.ComponentPouch"/>: whether the caster has what the spell's unpriced components need.
    /// fork_spellcomp M 1: materials or a focus without a price, from a spell component pouch. DF 1: and a divine focus,
    /// a holy symbol for a divine caster; DF 2: "M/DF", a divine caster uses the holy symbol instead of the pouch.
    /// </summary>
    public static bool HasPouch(World w, Creature c, int spell, int spellClass)
    {
        if (!w.Pnp(PnpRule.ComponentPouch)) return true;
        var (m, df) = SpellTable.ComponentPouch(w, spell);
        bool divine = spellClass >= 0 && w.Resources.TwoDA("classes").GetInt(spellClass, "Arcane", 1) == 0;
        bool needPouch = m != 0 && !(divine && df == 2), needSymbol = divine && df != 0;
        return (!needPouch || w.Inventory.FindByTag(c, PouchTag) != null) && (!needSymbol || w.Inventory.FindByTag(c, HolySymbolTag) != null);
    }

    /// <summary>The cast went on: pays its components.</summary>
    public static void Pay(World w, Creature c, int spell, int spellClass = -1, uint target = GameObject.InvalidId)
    {
        if (!On(w) || !Pays(w, c)) return;
        var (gold, xp) = Cost(w, spell, spellClass, c, target);
        if (gold > 0) w.Inventory.ChangeGold(c, -Math.Min(gold, c.Gold));
        if (xp > 0) CreatureRules.SetXP(w, c, Math.Max(0, c.Experience - xp));
        c.Locals.Ints.Remove(UnitsLocal);
    }
}
