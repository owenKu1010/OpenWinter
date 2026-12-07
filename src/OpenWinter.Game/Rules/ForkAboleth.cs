using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 155: the aboleth's own rules, each usable by any creature a script gives them to.
/// <list type="bullet">
/// <item>Ability Focus on a named special ability (MM 3.5 p.303: +2 to its save DC), and any feat that adds to one
/// (Quickslime, Lords of Madness p.23): the table <see cref="FocusTable"/> (Feat Ability Bonus) plus the creature's
/// local <see cref="FocusLocal"/>ABILITY. <see cref="DcBonus"/> asks it.</item>
/// <item>Slime (MM 3.5 p.8–9): a failed Fortitude save starts a transformation lasting 1d4+1 minutes (1d4+1 rounds
/// with Quickslime). Once it completes the skin is a clear membrane: natural armor -1 (never below 0), and out of
/// water (not swimming, and neither the creature nor its area has the local <see cref="MoistLocal"/> = 1) it takes
/// 1d12 damage every 10 minutes. Remove disease cures it before the transformation completes; heal and mass heal
/// cure it any time. State lives in the creature's locals, so it saves with the creature.</item>
/// <item>Item-creation cost by feat (Glyph Mastery, Savant Aboleth 1st level: 75%): the table <see cref="CostTable"/>
/// (Feat Kind Percent) plus the local <see cref="CostLocal"/>KIND (a percent); <see cref="CostPercent"/> multiplies
/// them. <see cref="GlyphPrice"/> is an aboleth glyph's base price (Lords of Madness p.22: caster level × spell level
/// × 1,000 gp; to craft, half in gold and 1/25 in XP).</item>
/// </list>
/// Classic rules: no aboleths, so the slime does nothing; the tables and the price still answer whoever asks.
/// </summary>
public static class ForkAboleth
{
    public const string FocusTable = "fork_abilityfocus", CostTable = "fork_craftcost";
    public const string FocusLocal = "OW_ABILITY_DC_", CostLocal = "OW_CRAFT_COST_";
    public const string SlimeLocal = "OW_ABOLETH_SLIME", SlimeLeftLocal = "OW_ABOLETH_SLIME_LEFT", MoistLocal = "OW_SLIME_MOIST";
    /// <summary>NWNX event on the slimed creature: STAGE (AFFLICTED, TRANSFORMED, DRY, CURED), BY.</summary>
    public const string SlimeEvent = "OW_ON_ABOLETH_SLIME";
    public const string Slime = "SLIME", GlyphKind = "ABOLETH_GLYPH";
    public const int Transforming = 1, Transformed = 2;
    public const float Round = 6, Minute = 60, DryEvery = 600;

    /// <summary>For tests: a die roll (sides → result). Null: random.</summary>
    public static Func<int, int>? Roll;
    static int Die(int sides) => Roll?.Invoke(sides) ?? Random.Shared.Next(1, sides + 1);

    static string Key(string s) => s.Trim().ToUpperInvariant();

    // ------------------------------------------------------------------ ability focus

    /// <summary>What a creature's feats and local add to the save DC of its special ability <paramref name="ability"/> (ENSLAVE, SLIME, ...).</summary>
    public static int DcBonus(World w, Creature c, string ability)
    {
        ability = Key(ability);
        int bonus = c.Locals.Ints.GetValueOrDefault(FocusLocal + ability);
        var t = w.Resources.TwoDA(FocusTable);
        for (int r = 0; r < t.RowCount; r++)
        {
            int feat = t.GetInt(r, "Feat", -1);
            if (feat < 0 || !string.Equals(t.Get(r, "Ability").Trim(), ability, StringComparison.OrdinalIgnoreCase)) continue;
            if (CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) bonus += t.GetInt(r, "Bonus", 2);
        }
        return bonus;
    }

    // ------------------------------------------------------------------ item-creation cost

    /// <summary>The percent of the usual gold and XP a creature pays to craft <paramref name="kind"/> (100: the usual).</summary>
    public static int CostPercent(World w, Creature c, string kind)
    {
        kind = Key(kind);
        double f = 1;
        if (c.Locals.Ints.TryGetValue(CostLocal + kind, out int own) && own > 0) f *= own / 100.0;
        var t = w.Resources.TwoDA(CostTable);
        for (int r = 0; r < t.RowCount; r++)
        {
            int feat = t.GetInt(r, "Feat", -1), pct = t.GetInt(r, "Percent", 100);
            if (feat < 0 || pct <= 0 || !string.Equals(t.Get(r, "Kind").Trim(), kind, StringComparison.OrdinalIgnoreCase)) continue;
            if (CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) f *= pct / 100.0;
        }
        return (int)Math.Round(f * 100);
    }

    /// <summary>An aboleth glyph's base price: caster level × spell level × 1,000 gp (a 0-level spell counts as ½).</summary>
    public static int GlyphPrice(int casterLevel, int spellLevel) =>
        casterLevel <= 0 || spellLevel < 0 ? 0 : spellLevel == 0 ? casterLevel * 500 : casterLevel * spellLevel * 1000;

    /// <summary>What crafting an aboleth glyph costs <paramref name="c"/>: gold (half the price) or XP (1/25), by its cost percent.</summary>
    public static int GlyphCost(World w, Creature c, int casterLevel, int spellLevel, bool xp)
    {
        int price = GlyphPrice(casterLevel, spellLevel);
        int pct = CostPercent(w, c, GlyphKind);
        return (int)Math.Ceiling((xp ? price / 25.0 : price / 2.0) * pct / 100.0);
    }

    // ------------------------------------------------------------------ slime

    public static int SlimeStage(Creature c) => c.Locals.Ints.GetValueOrDefault(SlimeLocal);

    /// <summary>Natural armor after the slime: one less once transformed, never below 0 (CreatureRules).</summary>
    public static int NaturalArmor(Creature c, int natural) => SlimeStage(c) == Transformed && natural > 0 ? natural - 1 : natural;

    /// <summary>
    /// A slime blow: the target saves (Fortitude, <paramref name="dc"/> plus the source's <see cref="DcBonus"/> for SLIME)
    /// or starts to transform. Returns 1 afflicted, 0 saved, -1 no effect (classic rules, not a living creature, already slimed).
    /// </summary>
    public static int Afflict(World w, Creature target, GameObject? source, int dc, bool quick)
    {
        if (!Combat.ForkClassRules.Pnp(w) || target.IsDead || SlimeStage(target) != 0) return -1;
        if (source is Creature s) dc += DcBonus(w, s, Slime);
        dc += ForkAbolethGlyph.SlimePenalty(w, target);   // 653: a slime-curse glyph, -4 to the save
        if (CreatureRules.RollSpellSave(w, target, NwRules.SaveFort, dc, NwRules.SaveTypeAll, source, -1) != 0) return 0;
        target.Locals.Ints[SlimeLocal] = Transforming;
        target.Locals.Floats[SlimeLeftLocal] = (Die(4) + 1) * (quick ? Round : Minute);
        Nwnx.NwnxEvent.Begin(w, SlimeEvent, target)?.Add("STAGE", "AFFLICTED").Add("BY", source).Fire();
        return 1;
    }

    /// <summary>Cures the slime: <paramref name="complete"/> (heal, mass heal) at any stage, otherwise only before the transformation completes. True when cured.</summary>
    public static bool Cure(World w, Creature c, bool complete, GameObject? by = null)
    {
        int stage = SlimeStage(c);
        if (stage == 0 || stage == Transformed && !complete) return false;
        c.Locals.Ints.Remove(SlimeLocal);
        c.Locals.Floats.Remove(SlimeLeftLocal);
        Nwnx.NwnxEvent.Begin(w, SlimeEvent, c)?.Add("STAGE", "CURED").Add("BY", by).Fire();
        return true;
    }

    /// <summary>A spell reached the creature (SpellSystem.Landed): remove disease, heal, mass heal.</summary>
    public static void SpellLanded(World w, GameObject target, uint caster, int spell)
    {
        if (spell < 0 || target is not Creature c || SlimeStage(c) == 0) return;
        var k = EffectConstants.Of(w);
        if (spell == k["SPELL_HEAL"] || spell == k["SPELL_MASS_HEAL"]) Cure(w, c, true, w.Get(caster));
        else if (spell == k["SPELL_REMOVE_DISEASE"]) Cure(w, c, false, w.Get(caster));
    }

    /// <summary>Whether a transformed creature counts as moistened now.</summary>
    public static bool Moist(World w, Creature c) =>
        c.Locals.Ints.GetValueOrDefault(MoistLocal) == 1 || c.Area?.Locals.Ints.GetValueOrDefault(MoistLocal) == 1 || CreatureRules.IsSwimming(w, c);

    /// <summary>Once a second (SpellSystem): transformations run on, and the transformed dry out.</summary>
    public static void Poll(World w, float dt)
    {
        foreach (var area in w.Areas)
            foreach (var c in area.Objects.OfType<Creature>().Where(x => x.Locals.Ints.ContainsKey(SlimeLocal)).ToList())
                Step(w, c, dt);
    }

    static void Step(World w, Creature c, float dt)
    {
        if (c.IsDead) return;
        float left = c.Locals.Floats.GetValueOrDefault(SlimeLeftLocal);
        if (SlimeStage(c) == Transforming)
        {
            left -= dt;
            if (left > 0) { c.Locals.Floats[SlimeLeftLocal] = left; return; }
            c.Locals.Ints[SlimeLocal] = Transformed;
            c.Locals.Floats[SlimeLeftLocal] = DryEvery;
            Nwnx.NwnxEvent.Begin(w, SlimeEvent, c)?.Add("STAGE", "TRANSFORMED").Add("BY", (GameObject?)null).Fire();
            return;
        }
        if (Moist(w, c)) { c.Locals.Floats[SlimeLeftLocal] = DryEvery; return; }
        left -= dt;
        if (left > 0) { c.Locals.Floats[SlimeLeftLocal] = left; return; }
        c.Locals.Floats[SlimeLeftLocal] = left + DryEvery;
        if (Nwnx.NwnxEvent.Begin(w, SlimeEvent, c)?.Add("STAGE", "DRY").Add("BY", (GameObject?)null).Fire() == true) return;
        HitPoints.Damage(w, c, GameObject.InvalidId, Die(12), Combat.CombatK.DamageMagical);
    }
}
