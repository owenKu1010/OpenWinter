using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The last four Complete Arcane metamagic feats. Sculpt Spell is metamagic like the rest (one level up; the shape is part of
/// the value). The other three cost no level, so they are not prepared: Cooperative Spell works by itself when two casters
/// who have it stand together and cast the same spell, Sanctum Spell works inside the caster's sanctum, and Nonlethal
/// Substitution is switched on and off by its ability.
/// </summary>
public static partial class ForkMetaMagic
{
    public const int FeatCooperative = 27449, FeatNonlethal = 27450, FeatSanctum = 27451;

    /// <summary>Sculpt Spell: 1 cylinder (10 ft radius), 2 cone (40 ft), 3 four 10 ft cubes, 4 ball (20 ft radius), 5 line (120 ft).</summary>
    public static int SculptMeta(int shape) => Sculpt | (shape << SculptShift);
    public static int SculptShape(int meta) => (meta & Sculpt) != 0 && (meta & Exalted) == 0 ? (meta >> SculptShift) & 7 : 0;

    /// <summary>
    /// Book of Exalted Deeds metamagic (request 566), one bit with the kind above it, in the bits Sculpt Spell keeps its shape in (so the two can't be
    /// on one spell: <see cref="SpellSlots.AllowsMeta"/>). Consecrate Spell (p.42): the spell gets the Good descriptor and half of its damage (rounded down)
    /// is divine, which no energy resistance or immunity touches. Purify Spell (p.44): the Good descriptor; neutral creatures take half, good ones none,
    /// an evil outsider's damage dice are one step bigger. Each costs one more spell level. Which feats let a caster prepare them, and the spells that
    /// accept them (spells.2da MetaMagic has bit 30), are data (fork_metamagic rows with Meta = <see cref="Consecrate"/> and <see cref="Purify"/>).
    /// </summary>
    public const int Exalted = 1 << 30, ExaltedShift = 27, Consecrate = Exalted | (1 << ExaltedShift), Purify = Exalted | (2 << ExaltedShift);
    /// <summary>1 Consecrate Spell, 2 Purify Spell, 0 neither (and under the classic rules).</summary>
    public static int ExaltedKind(int meta) => (meta & Exalted) != 0 ? (meta >> ExaltedShift) & 7 : 0;
    /// <summary>PRC8's DESCRIPTOR_GOOD.</summary>
    public const int DescriptorGood = 0x1000;
    /// <summary>The descriptors of the spell being cast: Consecrate or Purify adds Good.</summary>
    public static int WithExaltedDescriptor(World w, int descriptors) =>
        !Classic(w) && ExaltedKind(w.System<Spells.SpellSystem>().ImpactMeta) != 0 ? descriptors | DescriptorGood : descriptors;

    public static readonly string[] SculptNames = { "", " 圆柱", " 40尺锥", " 四方块", " 20尺球", " 直线" };

    const float Foot = 0.3048f;
    const int ShapeSpellCylinder = 0, ShapeCube = 2, ShapeSpellCone = 3, ShapeSphere = 4;

    /// <summary>The shape a sculpted spell looks for its victims in, in place of the one its script asks for.</summary>
    public static (int Shape, float Size)? Sculpted(int meta) => SculptShape(meta) switch
    {
        1 => (ShapeSphere, 10 * Foot),
        2 => (ShapeSpellCone, 40 * Foot),
        3 => (ShapeCube, 10 * Foot),          // four 10 ft cubes, taken as one square of two by two (half-width 10 ft)
        4 => (ShapeSphere, 20 * Foot),
        5 => (ShapeSpellCylinder, 120 * Foot),
        _ => null,
    };

    // ---------------------------------------------------------------- Cooperative Spell and Sanctum Spell: the save DC

    const float AdjacentMetres = 3f;
    const double SameRoundSeconds = 6;

    /// <summary>
    /// How much harder this caster's spell is to save against right now. Cooperative Spell: +2 with one partner (adjacent, has the
    /// feat, casting or just cast the same spell), +1 more for each further one. Sanctum Spell: +1 inside the sanctum.
    /// </summary>
    public static int SaveDcBonus(World w, Creature caster, int spell)
    {
        if (spell < 0) return 0;
        int bonus = 0;
        if (!Classic(w) && CreatureRules.HasFeat(w, caster, FeatCooperative, ignoreUses: true))
            if (CooperativePartners(w, caster, spell) is int n and > 0) bonus += n + 1;
        if (InSanctum(w, caster)) bonus += 1;
        return bonus;
    }

    public static int CooperativePartners(World w, Creature caster, int spell) => caster.Area?.Objects.OfType<Creature>().Count(o =>
        o != caster && !o.IsDead && System.Numerics.Vector3.Distance(o.Position, caster.Position) <= AdjacentMetres
        && CreatureRules.HasFeat(w, o, FeatCooperative, ignoreUses: true)
        && (o.Actions.FirstOrDefault() is Spells.CastSpellAction casting && casting.Spell == spell
            || o.LastSpell is { } last && last.SpellId == spell && w.ActionClock(o) - last.CastAt <= SameRoundSeconds)) ?? 0;

    public const string SanctumArea = "OW_SANCTUM_AREA", SanctumX = "OW_SANCTUM_X", SanctumY = "OW_SANCTUM_Y", SanctumDay = "OW_SANCTUM_DAY";
    const int SanctumDaysToSettle = 3;

    /// <summary>
    /// Whether the caster stands in their sanctum: the spot their ability marked, 20 ft across per level. Under tabletop rules it
    /// counts only once three game days have passed since it was marked (the book: three months spent there); classic rules at once.
    /// </summary>
    public static bool InSanctum(World w, Creature c)
    {
        if (!CreatureRules.HasFeat(w, c, FeatSanctum, ignoreUses: true) || c.Area is not { } area) return false;
        if (!c.Locals.Strings.TryGetValue(SanctumArea, out var where) || !where.Equals(area.ResRef, StringComparison.OrdinalIgnoreCase)) return false;
        if (!Classic(w) && w.Clock.DayNumber - c.Locals.Ints.GetValueOrDefault(SanctumDay) < SanctumDaysToSettle) return false;
        float dx = c.Position.X - c.Locals.Floats.GetValueOrDefault(SanctumX), dy = c.Position.Y - c.Locals.Floats.GetValueOrDefault(SanctumY);
        float radius = 10 * Foot * Math.Max(1, c.TotalLevel);
        return dx * dx + dy * dy <= radius * radius;
    }

    /// <summary>The creature local the Nonlethal Substitution ability switches.</summary>
    public const string NonlethalSwitch = "OW_NONLETHAL_SUB";

    /// <summary>Whether this caster's energy spells deal nonlethal damage right now.</summary>
    public static bool CastsNonlethal(World w, GameObject? caster) => caster is Creature c && !Classic(w)
        && c.Locals.Ints.GetValueOrDefault(NonlethalSwitch) != 0 && CreatureRules.HasFeat(w, c, FeatNonlethal, ignoreUses: true);
}
