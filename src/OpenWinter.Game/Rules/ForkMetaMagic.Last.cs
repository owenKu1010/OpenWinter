using System.Numerics;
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

    /// <summary>
    /// The area the client draws while a spell with this metamagic is aimed. <paramref name="mode"/> and the two sizes are
    /// the client's: 0 a circle (radius), 1 a cone (length), 2 a line from the caster (length, width), 4 a rectangle round
    /// the aimed point. A sculpted shape takes the place of the spell's own; Widen Spell doubles what is left.
    /// A value of 255 is "any slot": nothing is known of its metamagic.
    /// </summary>
    public static (int Mode, float Length, float Width, bool AtSelf) AimArea(int meta, int mode, float length, float width, bool atSelf)
    {
        if (meta <= 0 || meta == Spells.SpellSlots.MetaAny) return (mode, length, width, atSelf);
        (mode, length, width, atSelf) = SculptShape(meta) switch
        {
            1 => (0, 10 * Foot, 10 * Foot, atSelf),
            2 => (1, 40 * Foot, 0f, false),
            3 => (4, 20 * Foot, 20 * Foot, false),
            4 => (0, 20 * Foot, 20 * Foot, atSelf),
            5 => (2, 120 * Foot, LineWidth, false),
            _ => (mode, length, width, atSelf),
        };
        return (meta & Widen) != 0 ? (mode, length * 2, width * 2, atSelf) : (mode, length, width, atSelf);
    }

    /// <summary>What of a cast's metamagic changes where it reaches: Widen Spell and the sculpted shape.</summary>
    public static int ReachBits(int meta) => (meta & Widen) | (SculptShape(meta) != 0 ? meta & (Sculpt | (7 << SculptShift)) : 0);

    /// <summary>The mark that keeps <see cref="Objects.AreaOfEffect.ReachMeta"/> with a placed area's effect (saved games).</summary>
    internal const string ReachMark = "OW_META:";

    /// <summary>Gives a new area what its effect remembers; one placed again from a save is widened again.</summary>
    internal static void ApplyReach(Effect e, AreaOfEffect aoe)
    {
        if (!int.TryParse(ForkAreaShapes.Token(e, ReachMark), out int meta)) return;
        aoe.ReachMeta = meta;
        if ((meta & Widen) != 0 && (meta & WidenSaved) != 0) { aoe.Radius *= 2; aoe.Width *= 2; aoe.Length *= 2; }
    }

    /// <summary>In the mark only: the widening happened after the area was made, so placing it again must repeat it.</summary>
    const int WidenSaved = 1;

    /// <summary>Widen Spell on an area the cast made: twice as big, now and when the game is loaded again.</summary>
    public static void WidenArea(AreaOfEffect aoe)
    {
        aoe.Radius *= 2; aoe.Width *= 2; aoe.Length *= 2;
        aoe.ReachMeta |= Widen;
        if (aoe.PlacedBy is { } e) ForkAreaShapes.SetToken(e, ReachMark, (aoe.ReachMeta | WidenSaved).ToString());
    }

    /// <summary>The mark that keeps what a placed area knows of the cast that made it.</summary>
    const string CastMark = "OW_CAST:";

    /// <summary>
    /// A saved game keeps an area's effect but not the cast behind it: without this the area comes back without its
    /// Maximize, Empower, Consecrate or Purify and Energy Substitution. A new area writes them on its effect (only when it
    /// has any); one made again from such an effect, with no cast to take them from, reads them back.
    /// </summary>
    internal static void KeepCast(Effect e, AreaOfEffect aoe)
    {
        if (aoe.LastSpell is { } info)
        {
            var cast = aoe.Cast;
            if (info.MetaMagic == 0 && info.MetaMagicCast == 0 && aoe.SwapEnergy == 0 && cast is not { Empower: true } and not { Exalted: > 0 } and not { Energy: > 0 }) return;
            ForkAreaShapes.SetToken(e, CastMark, string.Join(',', info.MetaMagic, info.MetaMagicCast, info.CasterLevel, info.SaveDC, info.ClassType, info.SpellLevel,
                info.AreaDc, aoe.SwapEnergy, cast?.Empower == true ? 1 : 0, cast?.Exalted ?? 0, cast?.Energy ?? 0));
            return;
        }
        if (ForkAreaShapes.Token(e, CastMark)?.Split(',') is not { Length: 11 } parts) return;
        var n = new int[parts.Length];
        for (int i = 0; i < n.Length; i++)
            if (!int.TryParse(parts[i], out n[i])) return;
        aoe.LastSpell = new SpellCastInfo
        {
            SpellId = aoe.SpellId, MetaMagic = n[0], MetaMagicCast = n[1], CasterLevel = n[2], SaveDC = n[3], ClassType = n[4], SpellLevel = n[5], AreaDc = n[6],
        };
        aoe.SwapEnergy = n[7];
        if (n[8] != 0 || n[9] > 0 || n[10] > 0)
            aoe.Cast = new Spells.SpellSystem.ImpactCtx { Creator = aoe.Creator, Spell = aoe.SpellId, Empower = n[8] != 0, Exalted = n[9], Energy = n[10] };
    }

    const float LineWidth = 3f, ConeCell = 1f;   // the line is 1.5 m to each side of its axis, as ShapeTest has it

    /// <summary>
    /// Sculpt Spell on an area that stays (a cloud, a web): the circle the spell lays becomes the chosen shape, written on
    /// the effect (接口 140) so that a saved game keeps it. Cones and lines start at the caster and point where the spell was
    /// aimed, so their centre and facing move. Walls and other shapes that are not circles keep theirs.
    /// </summary>
    internal static void SculptArea(World w, Effect e, ref Vector3 centre, ref float facing)
    {
        var spells = w.System<Spells.SpellSystem>();
        int shape = SculptShape(spells.ImpactMeta);
        if (shape == 0 || Sculpted(spells.ImpactMeta) is not { } cut || !Combat.ForkClassRules.Pnp(w)) return;
        string drawn = w.Resources.TwoDA("vfx_persistent").Get(e.Ints[0], "SHAPE");
        if (drawn.Length > 0 && char.ToUpperInvariant(drawn[0]) != 'C') return;
        float size = cut.Size;
        ForkAreaShapes.SetToken(e, ReachMark, (spells.ImpactMeta & (Sculpt | (7 << SculptShift))).ToString());
        switch (shape)
        {
            case 1 or 4:
                ForkAreaShapes.Shape(e, ForkAreaShapes.Circle, size, 0, "");
                return;
            case 3:
                ForkAreaShapes.Shape(e, ForkAreaShapes.Rectangle, size * 2, size * 2, "");
                facing = 0;
                return;
        }
        if ((w.Get(spells.ImpactEmitter) ?? w.Get(e.Creator)) is not { } from) return;
        var axis = new Vector2(centre.X - from.Position.X, centre.Y - from.Position.Y);
        axis = axis == Vector2.Zero ? Vector2.UnitX : Vector2.Normalize(axis);
        float reach = (spells.ImpactMeta & Widen) != 0 ? size * 2 : size;
        facing = MathF.Atan2(axis.Y, axis.X);
        // Widen Spell doubles the object after the cast, about its centre: put the centre where that leaves the near end at the caster.
        centre = from.Position + new Vector3(axis * (reach / 2), 0);
        if (shape == 5)
            ForkAreaShapes.Shape(e, ForkAreaShapes.Rectangle, size, LineWidth, "");
        else
            ForkAreaShapes.Shape(e, ForkAreaShapes.Cells, ConeCell, 0, ConeCells(size));
    }

    /// <summary>The squares of a 60 degree cone <paramref name="length"/> long, counted from the middle of its axis.</summary>
    static string ConeCells(float length)
    {
        var cells = new List<string>();
        float cos30 = MathF.Cos(MathF.PI / 6);
        int across = (int)MathF.Ceiling(length / 2 / ConeCell);
        for (float along = ConeCell / 2; along < length; along += ConeCell)
            for (int y = -across; y <= across; y++)
            {
                var p = new Vector2(along, y * ConeCell);
                if (p.Length() <= length && p.X >= p.Length() * cos30)
                    cells.Add(FormattableString.Invariant($"{(along - length / 2) / ConeCell:0.###},{y}"));
            }
        return string.Join(';', cells);
    }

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
