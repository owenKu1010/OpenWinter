using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The engine's own checks before a spell takes effect (PnP rules only), so that spell scripts that don't include PRC's
/// x2_inc_spellhook (X2PreSpellCastCode) get them too. Asked as conjuring ends, after the counterspell and the other
/// losses, before the slot is spent; not for items (a scroll or wand carries its components) nor fake casts.
/// <list type="number">
/// <item>Grappling (this engine's grapple either side, or PRC8's IsGrappled; PHB 3.5 p.156): a spell with a somatic
/// component can't be cast unless stilled; any other needs Concentration DC 20 + the spell's level. Failing loses it.</item>
/// <item>Costly components (fork_spellcomp, <see cref="SpellTable.ComponentGold"/>, PHB 3.5 p.174): the caster needs the
/// gold and the XP, and may not spend so much XP that it would lose a level; without them the spell isn't cast and the
/// slot is kept. Cast, both are paid. A class with classes.2da ForkCompToXP n (the beholder mage, Lords of Madness
/// p.43) carries no materials: it pays no gold, and XP of the gold cost divided by n (at least 1) instead.</item>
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
    const int SkillConcentration = 1, GrappleDC = 20;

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
            if (SpellTable.Somatic(w, spell) && (meta & NwRules.MetaStill) == 0) return "grappled";
            if (!CreatureRules.SkillCheck(w, c, SkillConcentration, GrappleDC + Math.Max(0, spellLevel))) return "grappled";
        }
        var (gold, xp) = Cost(w, spell, spellClass);
        if (gold > c.Gold || xp > 0 && c.Experience - xp < CreatureRules.XPForLevel(w, c.TotalLevel)) return "components";
        if (ForkSpellRites.Check(w, c, spell) is { } rite) return rite;
        var ev = NwnxEvent.Begin(w, Event, c);
        if (ev != null && ev.Add("SPELL_ID", spell).Add("CLASS", spellClass).Add("LEVEL", spellLevel).Add("TARGET", target).Fire()) return "precast";
        return null;
    }

    /// <summary>
    /// What the spell's components cost a caster of this class: gold and XP as fork_spellcomp has them, or for a class
    /// with classes.2da ForkCompToXP n no gold and the gold's n-th part (at least 1) more XP.
    /// </summary>
    public static (int Gold, int Xp) Cost(World w, int spell, int spellClass)
    {
        int gold = SpellTable.ComponentGold(w, spell), xp = SpellTable.ComponentXp(w, spell);
        int part = spellClass >= 0 ? w.Resources.TwoDA("classes").GetInt(spellClass, "ForkCompToXP", 0) : 0;
        return part > 0 && gold > 0 ? (0, xp + Math.Max(1, gold / part)) : (gold, xp);
    }

    /// <summary>The cast went on: pays its components.</summary>
    public static void Pay(World w, Creature c, int spell, int spellClass = -1)
    {
        if (!On(w)) return;
        var (gold, xp) = Cost(w, spell, spellClass);
        if (gold > 0) w.Inventory.ChangeGold(c, -Math.Min(gold, c.Gold));
        if (xp > 0) CreatureRules.SetXP(w, c, Math.Max(0, c.Experience - xp));
    }
}
