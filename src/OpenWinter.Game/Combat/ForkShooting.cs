using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Society;

namespace OpenWinter.Game.Combat;

/// <summary>
/// What distance and what stands in the way do to a shot (tabletop rules only; PHB p.140 "Shooting or Throwing into a
/// Melee", p.150-152 "Cover", p.158 range increments; Far Shot, Precise Shot, Improved Precise Shot; DMG "Distance").
/// The range increment itself is <see cref="ForkWeaponRange"/>'s; this is the one place that says what multiplies it and
/// which shots ignore the penalties. Who ignores what: fork_shooting.2da (Feat, Kind, Value, Thrown), Kind one of Range
/// (Value percent of the increment for what is shot, Thrown for what is thrown: Far Shot 150 and 200), NoMeleePenalty,
/// NoCover, NoConcealment, Phase (a Soulbow's phase arrow, CPsi p.37: through walls and doors); or a local of the same meaning on the shooter, its weapon or the ammunition. A class with a
/// rule of its own answers here.
/// </summary>
public static class ForkShooting
{
    public const string Table = "fork_shooting";
    /// <summary>Module local, 1: no penalty for shooting into a melee and no cover (the range increment stays).</summary>
    public const string OffLocal = "OW_SHOT_RULES_OFF";
    /// <summary>On the shooter, the weapon or the ammunition: percent of the range increment (200: a Distance weapon); 1: no -4 into a melee; 1: no cover; 1: no concealment short of total.</summary>
    public const string RangeLocal = "OW_SHOT_RANGE", NoMeleeLocal = "OW_SHOT_NO_MELEE", NoCoverLocal = "OW_SHOT_NO_COVER", NoConcealLocal = "OW_SHOT_NO_CONCEAL";
    /// <summary>On the shooter, the weapon or the ammunition, 1: the shot passes through walls and doors (request 93), so they give no cover; creatures in the way still do.</summary>
    public const string PhaseLocal = "OW_SHOT_PHASE";
    const float Foot = 0.3048f;

    static bool On(World w) => ForkClassRules.Pnp(w) && w.Module.Locals.Ints.GetValueOrDefault(OffLocal) != 1;

    /// <summary>Cover (PHB ch. 8) is played: the shooting rules are on and so is the Positioning part of the tabletop rules (<see cref="PnpRule.Positioning"/>).</summary>
    public static bool CoverOn(World w) => On(w) && w.Pnp(PnpRule.Positioning);

    static IEnumerable<GameObject> Sources(AttackContext a)
    {
        yield return a.Attacker;
        if (a.Weapon != null) yield return a.Weapon;
        if (a.Ammo != null) yield return a.Ammo;
    }

    static bool Flag(World w, AttackContext a, string local, string kind)
    {
        foreach (var o in Sources(a)) if (o.Locals.Ints.GetValueOrDefault(local) == 1) return true;
        var t = w.Resources.TwoDA(Table);
        for (int i = 0; i < t.RowCount; i++)
            if (t.Get(i, "Kind") == kind && t.GetInt(i, "Feat", -1) is >= 0 and var feat && CreatureRules.HasFeat(w, a.Attacker, feat, ignoreUses: true)) return true;
        return false;
    }

    /// <summary>
    /// What an attack's range increment is multiplied by: 1, and every source adds what it has over 1 (PHB p.304: two
    /// doublings triple), so Far Shot and a Distance bow together give 2.5.
    /// </summary>
    public static float RangeMultiplier(World w, AttackContext a) =>
        a.Ranged ? RangeMultiplier(w, a.Attacker, a.Weapon, a.Ammo, a.Thrown) : 1;

    /// <summary>
    /// The same before any attack: what a shooter's range increment with this weapon (and ammunition) is multiplied by,
    /// times <see cref="ForkGravity.RangeFactor"/> where it stands (request 168).
    /// </summary>
    public static float RangeMultiplier(World w, Creature shooter, Item? weapon, Item? ammo, bool thrown)
    {
        if (!ForkClassRules.Pnp(w)) return 1;
        float m = 1;
        foreach (var o in new GameObject?[] { shooter, weapon, ammo })
            if (o != null && o.Locals.Ints.GetValueOrDefault(RangeLocal) is > 100 and var pct) m += (pct - 100) / 100f;
        var t = w.Resources.TwoDA(Table);
        for (int i = 0; i < t.RowCount; i++)
            if (t.Get(i, "Kind") == "Range" && t.GetInt(i, "Feat", -1) is >= 0 and var feat && CreatureRules.HasFeat(w, shooter, feat, ignoreUses: true)
                && t.GetInt(i, thrown ? "Thrown" : "Value", 100) is > 100 and var percent) m += (percent - 100) / 100f;
        if (SoulbowRules.Distant(w, shooter, weapon, thrown)) m += 1;   // a Distance mind arrow doubles it (and the farthest reach)
        // The plane's gravity where the shooter stands (request 168; DMG p.149): heavy halves it, light doubles it.
        return m * ForkGravity.RangeFactor(w, shooter);
    }

    public static bool IgnoresMeleePenalty(World w, AttackContext a) => Flag(w, a, NoMeleeLocal, "NoMeleePenalty");
    public static bool IgnoresCover(World w, AttackContext a) => Flag(w, a, NoCoverLocal, "NoCover") || SoulbowRules.PhaseShot(a);
    /// <summary>A phase shot: walls and doors don't stand in its way.</summary>
    public static bool Phases(World w, AttackContext a) => a.Ranged && (Flag(w, a, PhaseLocal, "Phase") || SoulbowRules.PhaseShot(a));
    /// <summary>Concealment short of total (under 50%) doesn't make this shot miss.</summary>
    public static bool IgnoresConcealment(World w, AttackContext a) => a.Ranged && ForkClassRules.Pnp(w) && Flag(w, a, NoConcealLocal, "NoConcealment");

    /// <summary>The side of a creature's space in feet (PHB p.149).</summary>
    public static int SpaceFeet(int size) => size switch { <= 3 => 5, 4 => 10, 5 => 15, 6 => 20, _ => 30 };

    /// <summary>
    /// Shooting or throwing at a target engaged in melee with a friend of the shooter: -4. Engaged: the two are enemies,
    /// one threatens the other, and the friend is within 10 feet of the target. -2 when the target is two sizes larger
    /// than the friend, nothing when three.
    /// </summary>
    public static int IntoMeleePenalty(World w, AttackContext a)
    {
        if (!a.Ranged || a.Target is not Creature t || t.Area == null || !On(w)) return 0;
        var combat = w.System<CombatSystem>();
        int worst = 0, size = CreatureRules.CreatureSize(w, t);
        float near = (10 + (SpaceFeet(size) - 5) / 2f) * Foot;
        foreach (var o in t.Area.Objects)
        {
            if (o is not Creature f || f == a.Attacker || f == t || f.IsDead) continue;
            if (Vector2.Distance(new(f.Position.X, f.Position.Y), new(t.Position.X, t.Position.Y)) > near) continue;
            if (w.Factions.IsEnemyOf(a.Attacker, f) || !w.Factions.IsEnemyOf(f, t)) continue;
            if (!combat.Threatens(f, t) && !combat.Threatens(t, f)) continue;
            int larger = size - CreatureRules.CreatureSize(w, f);
            worst = Math.Min(worst, larger >= 3 ? 0 : larger == 2 ? -2 : -4);
            if (worst == -4) break;
        }
        return worst != 0 && IgnoresMeleePenalty(w, a) ? 0 : worst;
    }

    /// <summary>
    /// The cover a target has from a shooter: a creature in the line of fire gives soft cover; a wall that hides part of
    /// the target (some but not all of the lines between the two bodies are blocked) gives cover. Lines run between the
    /// middle and both shoulders of each, not the corners of 5-foot squares, since creatures stand anywhere.
    /// </summary>
    /// <param name="walls">False for a shot that passes through walls: only creatures in the way count.</param>
    public static ForkCover.Degree CoverOf(World w, Creature attacker, GameObject target, bool walls = true)
    {
        if (attacker.Area == null || attacker.Area != target.Area) return ForkCover.Degree.None;
        Vector2 from = new(attacker.Position.X, attacker.Position.Y), to = new(target.Position.X, target.Position.Y);
        var along = to - from;
        if (along.LengthSquared() < 1e-4f) return ForkCover.Degree.None;
        along = Vector2.Normalize(along);
        if (!walls) return SoftCover(w, attacker, target, from, to, along);
        var side = new Vector2(-along.Y, along.X);
        float mine = Shoulder(w, attacker), theirs = target is Creature tc ? Shoulder(w, tc) : 0.4f;
        var best = ForkCover.Degree.Total;
        bool any = false;
        foreach (float i in new[] { 0f, -1f, 1f })
        {
            var a = from + side * (i * mine);
            int blocked = 0;
            foreach (float j in new[] { 0f, -1f, 1f })
            {
                var b = to + side * (j * theirs);
                if (!LineOfSight.Clear(w, attacker.Area, new Vector3(a, attacker.Position.Z), new Vector3(b, target.Position.Z))) blocked++;
            }
            if (blocked < 3) any = true;
            var here = blocked == 0 ? ForkCover.Degree.None : blocked == 3 ? ForkCover.Degree.Total : ForkCover.Degree.Cover;
            if (here < best) best = here;
        }
        if (!any) return ForkCover.Degree.Total;
        if (best != ForkCover.Degree.None) return best;
        if (Rules.ForkHeight.Cover(w, attacker, target) == ForkCover.Degree.Cover) return ForkCover.Degree.Cover;   // a trench or a mound (request 146)
        return SoftCover(w, attacker, target, from, to, along);
    }

    static ForkCover.Degree SoftCover(World w, Creature attacker, GameObject target, Vector2 from, Vector2 to, Vector2 along)
    {
        // Soft cover: anybody whose body the line between the two middles goes through.
        var line = new ForkCover.Wall(from, to);
        foreach (var o in attacker.Area!.Objects)
            if (o is Creature c && c != attacker && c != target && !c.IsDead && ForkCover.DistanceTo(new(c.Position.X, c.Position.Y), line) < Shoulder(w, c)
                && Vector2.Dot(new Vector2(c.Position.X, c.Position.Y) - from, along) is > 0 and var d && d < Vector2.Distance(from, to))
                return ForkCover.Degree.Soft;
        return ForkCover.Degree.None;
    }

    /// <summary>Half the width of a creature's body in metres: a quarter of its space, 0.4 m for Medium and smaller.</summary>
    static float Shoulder(World w, Creature c) => SpaceFeet(CreatureRules.CreatureSize(w, c)) * Foot / 4 + 0.02f;

    /// <summary>
    /// What cover adds to the target's armour class against this attack: 4, or 0. A shot has cover from walls and from creatures in the way;
    /// a blow in melee only from walls, as when one of the two stands round a corner or behind a low wall (PHB p.150-151, soft cover is for
    /// shots only). Not at all unless the Positioning part is played.
    /// </summary>
    public static int CoverArmor(World w, AttackContext a)
    {
        if (!CoverOn(w) || a.Target is not Creature target || a.LivingArrow) return 0;   // a living arrow goes round (request 243)
        var cover = CoverOf(w, a.Attacker, a.Target, walls: !a.Ranged || !Phases(w, a));
        // A blow at one who isn't adjacent (a reach weapon) counts cover as a shot does: a creature in between gives soft cover (PHB p.150).
        if (!a.Ranged && cover == ForkCover.Degree.Soft && !w.System<CombatSystem>().ReachBlow(a.Attacker, target)) return 0;
        int bonus = cover is ForkCover.Degree.None or ForkCover.Degree.Total || IgnoresCover(w, a) ? 0 : cover == ForkCover.Degree.Cover && Improved(target) ? 8 : 4;
        // A feat's cover from the walls round the target (fork_feat_terrain WallCover): against blows in melee, and it doesn't add to cover.
        return a.Ranged || bonus >= 4 ? bonus : Math.Max(bonus, Rules.ForkFeatTerrain.WallCover(w, target));
    }

    /// <summary>
    /// Creature local int: 1 = it stands behind improved cover (PHB p.151: an arrow slit, a murder hole; what a trigger or a
    /// script says, since no line drawn tells it): cover doubles, +8 armour class and +4 on Reflex saves, and against what
    /// halves on a Reflex save it fares as with Improved Evasion.
    /// </summary>
    public const string ImprovedCoverLocal = "OW_COVER_IMPROVED";

    static bool Improved(Creature c) => c.Locals.Ints.GetValueOrDefault(ImprovedCoverLocal) == 1;

    /// <summary>
    /// The cover a creature has from a point an effect bursts out of or comes from: some of the lines from the point to its
    /// middle and shoulders blocked, or a trench or low mound between (ForkHeight), is cover; all of them, total cover (the
    /// effect got round by spreading). None within a metre of the point, where it bursts on the creature itself.
    /// </summary>
    public static ForkCover.Degree CoverFrom(World w, Vector3 origin, Creature target)
    {
        if (target.Area == null) return ForkCover.Degree.None;
        Vector2 from = new(origin.X, origin.Y), to = new(target.Position.X, target.Position.Y);
        var along = to - from;
        if (along.LengthSquared() < 1f) return ForkCover.Degree.None;
        along = Vector2.Normalize(along);
        var side = new Vector2(-along.Y, along.X);
        float theirs = Shoulder(w, target);
        int blocked = 0;
        foreach (float j in new[] { 0f, -1f, 1f })
            if (!LineOfSight.Clear(w, target.Area, origin, new Vector3(to + side * (j * theirs), target.Position.Z), 0, 0)) blocked++;
        if (blocked == 0) return Rules.ForkHeight.Cover(w, target.Area, origin, target);   // a trench or a low mound
        return blocked == 3 ? ForkCover.Degree.Total : ForkCover.Degree.Cover;
    }

    /// <summary>
    /// Cover's bonus on a Reflex save against a spell or other effect (PHB p.151 "Cover and Reflex Saves"): +2, +4 behind
    /// improved cover, when walls stand between the creature and where it comes from: the point the spell was aimed at
    /// (a fireball's burst), else whoever sent it (a line from the caster), else the thing itself (a cloud, a trap).
    /// Creatures in the way give none. 0 unless cover is played.
    /// </summary>
    public static int CoverSave(World w, Creature target, GameObject? versus, SpellCastInfo? cast)
    {
        if (!CoverOn(w) || target.Area == null || versus == null) return 0;
        var sender = versus as Creature ?? (versus is AreaOfEffect cloud ? w.Get(cloud.Creator) as Creature : null);
        cast ??= sender?.LastSpell;
        Vector3 origin;
        if (versus is not AreaOfEffect && cast != null && cast.TargetLocation.Area == target.Area.Id && cast.TargetLocation.Area != GameObject.InvalidId
            && Vector2.Distance(new(cast.TargetLocation.Position.X, cast.TargetLocation.Position.Y), new(target.Position.X, target.Position.Y)) >= 1f)
            origin = cast.TargetLocation.Position;
        else if (versus.Area == target.Area) origin = versus.Position;
        else return 0;
        return CoverFrom(w, origin, target) == ForkCover.Degree.None ? 0 : Improved(target) ? 4 : 2;
    }
}
