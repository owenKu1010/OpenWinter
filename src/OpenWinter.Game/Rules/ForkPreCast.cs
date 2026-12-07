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

    /// <summary>
    /// Request 432 item 4 (cloud concentration): the int OW_CAST_DC, on an area of effect the caster stands in or on a trigger, zone or area
    /// that marks the place, is the base DC of a Concentration check to cast any spell there: DC + the spell's level, failing loses the
    /// spell (PHB p.70 violent weather: 5, vigorous motion 10; Storm of Vengeance's cloud 5). The highest counts. 0: none.
    /// </summary>
    public const string CastDcLocal = "OW_CAST_DC";

    public static int CloudDc(Creature c)
    {
        if (c.Area is not { } area) return 0;
        int dc = Math.Max(0, ForkTerrain.Marked(area, c.Position, CastDcLocal));
        foreach (var o in area.Objects)
            if (o is AreaOfEffect aoe && !aoe.IsDestroyed && aoe.Locals.Ints.Count > 0 && aoe.Locals.Ints.GetValueOrDefault(CastDcLocal) is > 0 and var here
                && here > dc && aoe.Contains(c.Position)) dc = here;
        return dc;
    }

    public static bool On(World w) => Combat.ForkClassRules.Pnp(w) && w.Module.Locals.Ints.GetValueOrDefault(OffLocal) == 0;

    /// <summary>Whether the creature is in a grapple: holding or held in this engine's, or marked by PRC8's.</summary>
    public static bool Grappling(World w, Creature c)
    {
        var g = w.System<GrappleSystem>();
        return g.HolderOf(c) != null || g.IsHolding(c) || c.Locals.Ints.GetValueOrDefault(GrappleSystem.PrcLocal) != 0;
    }

    /// <summary>Whether a grappled caster can't even begin this spell: it takes longer than a standard action (PHB 3.5 p.156; request 144). A creature that keeps its breath (a dragon) uses a spell-like ability anyway.</summary>
    public static bool TooSlowToBegin(World w, Creature c, int spell, bool sla) =>
        On(w) && Grappling(w, c) && !(sla && w.System<Combat.CombatSystem>().KeepsBreath(c)) && ForkCastTimes.Of(w, spell, -1, c).Seconds > StandardAction;

    /// <summary>
    /// Asks the checks for one cast. Null when it goes on; else why it doesn't: "grappled" (lost), "grappledslow" (not begun, kept), "components" (not cast,
    /// the slot kept) or "precast" (lost, an event script said no).
    /// </summary>
    public static string? Check(World w, Creature c, int spell, int spellClass, int spellLevel, int meta, uint target, bool sla = false)
    {
        if (!On(w)) return null;
        if (Grappling(w, c))
        {
            // Request 141: while grappling only a spell of one standard action or less can be cast (PHB 3.5 p.156): a longer one is refused ("grappledslow", the spell is kept: it was never begun).
            // A spell-like ability of a creature that keeps its breath (a dragon, request 403) is used with the Concentration check alone.
            bool keeps = sla && w.System<Combat.CombatSystem>().KeepsBreath(c);
            if (TooSlowToBegin(w, c, spell, sla)) return "grappledslow";   // not begun at all: the spell is kept (request 144)
            if (!keeps && SpellTable.Somatic(w, spell) && (meta & NwRules.MetaStill) == 0) return "grappled";
            if (!CreatureRules.SkillCheck(w, c, SkillConcentration, GrappleDC + Math.Max(0, spellLevel))) return "grappled";
        }
        if (CloudDc(c) is > 0 and var cloud && !CreatureRules.SkillCheck(w, c, SkillConcentration, cloud + Math.Max(0, spellLevel))) return "grappled";   // request 432: under a storm cloud
        if (w.System<ForkVortex>().Sand(c) > 0 && !CreatureRules.SkillCheck(w, c, SkillConcentration, 15 + Math.Max(0, spellLevel))) return "grappled";   // in the sand of a whirlpool
        if (w.System<Combat.ForkWhirlwind>().Dust(c) > 0 && !CreatureRules.SkillCheck(w, c, SkillConcentration, 15 + Math.Max(0, spellLevel))) return "grappled";   // in a whirlwind's dust (request 424)
        if (Combat.ForkWhirlwind.Caught(c) && !CreatureRules.SkillCheck(w, c, SkillConcentration, 10 + Math.Max(0, spellLevel))) return "grappled";   // caught up in it
        if (ForkVortex.Held(c) && !CreatureRules.SkillCheck(w, c, SkillConcentration, 10 + Math.Max(0, spellLevel))) return "grappled";   // a whirlpool (request 424)
        if (ForkFormCasting.Lacking(w, c, spell, meta) is { } lackingForm) return lackingForm;
        if (!sla && Progression.ForkVariantEffects.SpellAlignRefuses(w, c, spellClass, spell)) return "alignment";   // request 416 (7)
        if (Pays(w, c) && ForkSystems.On(w, ForkSystems.Components))
        {
            var (gold, xp) = sla ? (0, SpellTable.ComponentXp(w, spell)) : Cost(w, spell, spellClass, c, target);
            bool unpaid = ForkCheat.NoCost(c);   // cheat-nocost: nothing is asked that would be used up
            if (!unpaid && (gold > c.Gold || xp > 0 && c.Experience - xp < CreatureRules.XPForLevel(w, c.TotalLevel))) return "components";
            if (!sla && !HasFocus(w, c, spell, spellClass)) return "focus";            // a spell-like ability needs no focus or pouch
            if (!sla && !HasPouch(w, c, spell, spellClass)) return "pouch";
            if (!sla && !unpaid && ForkMaterials.Lacking(w, c, spell, target).Count > 0) return "matitems";            // request 443: the material items of the book rule
            if (!sla && !unpaid && ForkMaterials.UsesCreated(w, c, spell, target)) return "created";                   // request 706: the spell is lost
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

    /// <summary>The gold the spell's materials are worth (fork_spellcomp Gold plus PerGold for each unit), before the rule says who pays it; for the book rule's items.</summary>
    public static int MaterialGold(World w, int spell, Creature? caster, uint target = GameObject.InvalidId)
    {
        int gold = SpellTable.ComponentGold(w, spell);
        var (per, perGold, _, _) = SpellTable.ComponentScale(w, spell);
        int units = per switch
        {
            1 => w.Get<Creature>(target) is { } t ? t.TotalLevel : 0,
            2 => caster?.Locals.Ints.GetValueOrDefault(UnitsLocal) ?? 0,
            _ => 0,
        };
        return units > 0 ? gold + perGold * units : gold;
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
        if (gold > 0 && ForkMaterials.NoGold(w, spell)) gold = 0;   // request 443: the items (book) or PRC8 (prc) pay, not the wallet
        if (minXp > 0 && xp > 0 && xp < minXp) xp = minXp;
        int part = spellClass >= 0 ? w.Resources.TwoDA("classes").GetInt(spellClass, "ForkCompToXP", 0) : 0;
        return part > 0 && gold > 0 ? (0, xp + Math.Max(1, gold / part)) : (gold, xp);
    }

    /// <summary>
    /// Whether the caster holds the spell's focus (fork_spellcomp Focus: an item's tag or blueprint; "A|B" for alternatives,
    /// any one of those the class may use), or it needs none. spellClass -1 lets every alternative count.
    /// </summary>
    public static bool HasFocus(World w, Creature c, int spell, int spellClass = -1)
    {
        var tags = ForkFocus.Allowed(w, SpellTable.ComponentFocus(w, spell), spellClass, c).Select(f => ForkFocus.TagOf(w, f)).ToList();
        return tags.Count == 0 || w.Inventory.AllItems(c).Any(i =>
            tags.Any(tag => i.Tag.Equals(tag, StringComparison.OrdinalIgnoreCase) || i.ResRef.Equals(tag, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>
    /// Under <see cref="PnpRule.ComponentPouch"/>: whether the caster has what the spell's unpriced components need.
    /// fork_spellcomp M 1: materials or a focus without a price, from a spell component pouch. DF 1: and a divine focus,
    /// a holy symbol for a divine caster; DF 2: "M/DF", a divine caster uses the holy symbol instead of the pouch.
    /// </summary>
    public static bool HasPouch(World w, Creature c, int spell, int spellClass) => PouchLacks(w, c, spell, spellClass).Count == 0;

    /// <summary>
    /// The messages for a component the creature's form bars (G12, request 363: OW_NO_VERBAL, OW_NO_SOMATIC, OW_NO_MATERIAL;
    /// <see cref="ForkFormCasting.Lacking"/> does the asking, so there is one check). Empty when the form bars nothing.
    /// </summary>
    static List<string> FormBars(World w, Creature c, int spell, int meta) => ForkFormCasting.Lacking(w, c, spell, meta) switch
    {
        "verbal" => new() { "你现在的形态发不出声音，无法施展有言语成分的法术。" },
        "somatic" => new() { "你现在的形态做不出施法动作，无法施展有姿势成分的法术。" },
        "material" => new() { "你现在的形态拿不了施法材料，无法施展有材料成分的法术。" },
        "created" => new() { "造出来的物品不能当施法材料，法术失败了。" },
        _ => new(),
    };

    /// <summary>The names of the unpriced components the caster lacks (a pouch, a divine focus), none while the rule is off.</summary>
    public static List<string> PouchLacks(World w, Creature c, int spell, int spellClass)
    {
        var lacks = new List<string>();
        if (!w.Pnp(PnpRule.ComponentPouch)) return lacks;
        var (m, df) = SpellTable.ComponentPouch(w, spell);
        bool divine = spellClass >= 0 && !Progression.ForkVariantEffects.IsArcane(w, c, spellClass);
        bool needPouch = m != 0 && !(divine && df == 2), needSymbol = divine && df != 0;
        if (needPouch && Eschews(w, c, spell, spellClass)) needPouch = false;
        if (needPouch && w.Inventory.FindByTag(c, PouchTag) == null) lacks.Add("施法材料包");
        if (needSymbol && !ForkFocus.HasDivine(w, c, spellClass)) lacks.Add(ForkFocus.DivineName(ForkFocus.DivineKind(w, c, spellClass)));
        return lacks;
    }

    /// <summary>
    /// What a player who is about to cast lacks, as messages (English templates, the client's cn.tsv has them), before the
    /// spell starts: gold, XP, the focus, the pouch or divine focus. Empty when nothing is lacking or the checks don't apply.
    /// </summary>
    public static List<string> Missing(World w, Creature c, int spell, int spellClass, uint target, int meta = 0)
    {
        var list = new List<string>();
        if (!On(w)) return list;
        list.AddRange(FormBars(w, c, spell, meta));          // a form that can't speak or gesture bars the spell whoever casts it
        if (list.Count > 0 || !Pays(w, c) || !ForkSystems.On(w, ForkSystems.Components)) return list;
        var (gold, xp) = Cost(w, spell, spellClass, c, target);
        bool unpaid = ForkCheat.NoCost(c);
        if (!unpaid && gold > c.Gold) list.Add($"You lack the gold this spell needs: {gold} gp (you have {c.Gold}).");
        if (!unpaid && xp > 0 && c.Experience - xp < CreatureRules.XPForLevel(w, c.TotalLevel)) list.Add($"You lack the experience this spell needs: {xp} XP.");
        if (!HasFocus(w, c, spell, spellClass)) list.Add($"You need {ForkFocus.NameOf(w, SpellTable.ComponentFocus(w, spell), spellClass)} to cast this spell.");
        foreach (var name in PouchLacks(w, c, spell, spellClass)) list.Add($"You need {name} to cast this spell.");
        if (!unpaid && ForkMaterials.Short(w, c, spell, target) is > 0 and var shortBy) list.Add($"You lack material items worth {shortBy} gp for this spell ({string.Join(", ", ForkMaterials.Tags(w, spell))}).");
        return list;
    }

    /// <summary>
    /// The line a spell's description ends with under PnP and the new components system: its components as the book lists
    /// them (verbal, somatic, material, focus, divine focus, XP) with the costs fork_spellcomp has. Empty when the spell
    /// has no costly or unpriced component or the system isn't played.
    /// </summary>
    public static string ComponentLine(World w, int spell)
    {
        if (!On(w) || !ForkSystems.On(w, ForkSystems.Components)) return "";
        int gold = SpellTable.ComponentGold(w, spell), xp = SpellTable.ComponentXp(w, spell);
        var (m, df) = SpellTable.ComponentPouch(w, spell);
        var (per, perGold, perXp, _) = SpellTable.ComponentScale(w, spell);
        string focus = SpellTable.ComponentFocus(w, spell);
        if (gold <= 0 && xp <= 0 && m == 0 && df == 0 && focus.Length == 0 && per == 0) return "";
        var parts = new List<string>();
        if (SpellTable.Verbal(w, spell)) parts.Add("言语");
        if (SpellTable.Somatic(w, spell)) parts.Add("姿势");
        string cost = gold > 0 ? $"价值 {gold} 金币" : "";
        if (per > 0 && perGold > 0) cost += (cost.Length > 0 ? "，另外" : "") + $"每{(per == 1 ? "个生命骰" : "单位")}加 {perGold} 金币";
        if (m != 0 || gold > 0 || per > 0 && perGold > 0)
            parts.Add((df == 2 ? "材料／神术法器" : "材料") + (cost.Length > 0 ? $"（{cost}）" : ""));
        else if (df == 2) parts.Add("材料／神术法器");
        if (focus.Length > 0) parts.Add($"器材（{ForkFocus.NameOf(w, focus)}）");
        if (df == 1) parts.Add("神术法器");
        if (xp > 0 || per > 0 && perXp > 0) parts.Add($"经验（{(xp > 0 ? $"{xp} 点" : "")}{(per > 0 && perXp > 0 ? $"{(xp > 0 ? "，另外" : "")}每{(per == 1 ? "个生命骰" : "单位")}加 {perXp} 点" : "")}）");
        return "成分：" + string.Join("、", parts);
    }

    /// <summary>The feat Eschew Materials (PHB 3.5 p.84; G10, feat.2da row 28460).</summary>
    public const int FeatEschewMaterials = 28460;

    /// <summary>
    /// Eschew Materials: a caster who has it needs no materials for a spell whose materials cost less than 1 gp, so the
    /// pouch isn't asked for. A spell whose materials cost 1 gp or more is cast as usual; a focus, a divine focus and an
    /// XP component aren't affected.
    /// </summary>
    public static bool Eschews(World w, Creature c, int spell, int spellClass) =>
        CreatureRules.HasFeat(w, c, FeatEschewMaterials, ignoreUses: true) && Cost(w, spell, spellClass, c).Gold < 1;

    /// <summary>The cast went on: pays its components.</summary>
    public static void Pay(World w, Creature c, int spell, int spellClass = -1, uint target = GameObject.InvalidId, bool sla = false)
    {
        if (!On(w) || !Pays(w, c) || !ForkSystems.On(w, ForkSystems.Components)) return;
        if (ForkCheat.NoCost(c)) { c.Locals.Ints.Remove(UnitsLocal); return; }
        var (gold, xp) = sla ? (0, SpellTable.ComponentXp(w, spell)) : Cost(w, spell, spellClass, c, target);
        if (!sla) ForkMaterials.Spend(w, c, spell, target);
        if (gold > 0) w.Inventory.ChangeGold(c, -Math.Min(gold, c.Gold));
        if (xp > 0) CreatureRules.SetXP(w, c, Math.Max(0, c.Experience - xp));
        c.Locals.Ints.Remove(UnitsLocal);
    }
}
