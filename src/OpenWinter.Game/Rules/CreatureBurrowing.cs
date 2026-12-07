using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Burrowing and spider climbing (fork additions; the original engine has neither). Both are creature locals a script
/// sets. <c>OW_CLIMB</c> above zero makes a spider climber: it crosses steep rock faces, ledges up to
/// <see cref="ClimbStep"/> and, under the open sky, the tops of walls; under a roof it can cling to the ceiling
/// (<see cref="CeilingLocal"/>). <c>OW_BURROW</c> is a burrow speed in feet; the script asks for it with <c>OW_BURROW_WANT</c>
/// and the engine decides: it digs in only in natural or underground areas on earth or stone, and comes up only where
/// one can stand. While under the ground it passes under walls, doors and placeables, foes neither notice nor see it,
/// and it can't cast, or attack anything but another creature under the ground (<see cref="ForkBurrow"/>). <c>OW_BURROWING</c> says whether it is under now.
/// </summary>
public static partial class CreatureRules
{
    public const string ClimbLocal = "OW_CLIMB", BurrowSpeedLocal = "OW_BURROW", BurrowWantLocal = "OW_BURROW_WANT", CrushLocal = "OW_BURROW_CRUSH",
        BurrowingLocal = "OW_BURROWING";
    /// <summary>Ledge height a spider climber crosses in one step (m).</summary>
    public const float ClimbStep = 8f;

    public static bool IsClimber(Creature c) => !c.IsDead && c.Locals.Ints.GetValueOrDefault(ClimbLocal) > 0;
    public static bool IsBurrowing(Creature c) => !c.IsDead && c.Locals.Ints.GetValueOrDefault(BurrowingLocal) != 0;

    /// <summary>The ledge one step of this creature's movement crosses.</summary>
    public static float LedgeStep(Creature c, float walker) =>
        IsBurrowing(c) ? walker : IsClimber(c) ? ClimbStep : IsFlying(c) ? FlyStep : walker;

    /// <summary>The same, counting a climb speed (<see cref="Climbs"/>) as well as spider climbing.</summary>
    public static float LedgeStep(World world, Creature c, float walker) =>
        ForkPlaneLayer.CrossesWalls(world, c) ? FlyStep :   // 接口 330: the ethereal float up and down
        !IsBurrowing(c) && Climbs(world, c) ? ClimbStep : LedgeStep(c, walker);

    /// <summary>Burrowing speed against a human's walk; half speed under classic rules, which keep no speeds of their own.</summary>
    public static float BurrowSpeedFactor(World world, Creature c) =>
        Tabletop(world) ? Math.Max(1, c.Locals.Ints.GetValueOrDefault(BurrowSpeedLocal)) / HumanSpeedFeet : 0.5f;

    /// <summary>Earth or rock to dig into: a natural or underground area, not on a floor of wood, metal or carpet.</summary>
    public static bool CanDigHere(World world, Creature c)
    {
        if (c.Area is not { } area || !(area.IsNatural || area.IsUnderground || Combat.SavantForm.Glides(c))) return false;
        if (area.Walkmesh.GroundHeight(c.Position.X, c.Position.Y, c.Position.Z) == null) return false;
        return area.Walkmesh.SurfaceAt(c.Position) is not (5 or 9 or 10 or 22);      // wood, carpet, metal, a stone bridge
    }

    /// <summary>How far down a burrowing creature is drawn (m): out of sight, whatever its size.</summary>
    const float BuriedDepth = 5f;
    const int RotateX = 21, TranslateZ = 33, ScaleAll = 10;
    /// <summary>Draws the creature that many times its present size.</summary>
    internal static void Scale(World world, Creature c, float times)
    {
        float now = c.VisualTransforms != null && c.VisualTransforms.TryGetValue((0, ScaleAll), out var was) ? was.ValueAt(world.Time) : WorldObjects.VisualTransform.Default(ScaleAll);
        Pose(world, c, ScaleAll, now * times);
    }       // OBJECT_VISUAL_TRANSFORM_*

    /// <summary>Sets one visual transform channel as SetObjectVisualTransform does, so the model shows where the creature is.</summary>
    static void Pose(World world, Creature c, int transform, float value)
    {
        c.VisualTransforms ??= new();
        float old = c.VisualTransforms.TryGetValue((0, transform), out var was) ? was.ValueAt(world.Time) : WorldObjects.VisualTransform.Default(transform);
        if (old == value) return;
        c.VisualTransforms[(0, transform)] = new() { From = old, To = value, PauseWithGame = true, StartTime = world.Time };
        world.Output?.Notify("visual-transform", c, new
        {
            transform, scope = 0, from = old, value, lerp = 0, duration = 0f, pauseWithGame = true, behavior = 0, repeats = 0,
        });
    }

    /// <summary>Digs in or comes up as the creature has asked, when the ground allows.</summary>
    public static void StepBurrow(World world, Creature c)
    {
        if (c.Locals.Ints.ContainsKey(BurrowSpeedLocal)) ForkBurrow.Step(world, c);
        bool under = c.Locals.Ints.GetValueOrDefault(BurrowingLocal) != 0;
        bool want = !c.IsDead && c.Locals.Ints.GetValueOrDefault(BurrowWantLocal) != 0 && c.Locals.Ints.GetValueOrDefault(BurrowSpeedLocal) > 0;
        if (!under && !want) return;
        if (!under)
        {
            if (!CanDigHere(world, c) || !ForkBurrow.MayDig(world, c)) { c.Locals.Ints.Remove(BurrowWantLocal); return; }
            c.Locals.Ints[BurrowingLocal] = 1;
            Pose(world, c, TranslateZ, -BuriedDepth);
            ForkBurrow.DugIn(world, c);
        }
        else
        {
            bool mayStay = c.Area is { } a && (a.IsNatural || a.IsUnderground || Combat.SavantForm.Glides(c));
            if (want && mayStay && !ForkBurrow.Forced(c)) return;
            var walk = c.Area?.Walkmesh;
            if (walk == null) return;
            if (walk.GroundHeight(c.Position.X, c.Position.Y, c.Position.Z) == null)
            {
                // Taken somewhere it can't stay under: come up at the nearest open ground; else wait until it is on some.
                if (mayStay && !c.IsDead && !ForkBurrow.Forced(c)) return;
                if (walk.NearestWalkable(c.Position) is not { } open) return;
                float pushed = System.Numerics.Vector3.Distance(c.Position, open);
                c.Position = open;
                if (c.Locals.Ints.GetValueOrDefault(CrushLocal) != 0 && pushed > 0.1f)   // request 456 item 24: 1d6 for every 5 feet it is thrown out
                    HitPoints.Damage(world, c, c.Id, new Dictionary<int, int> { [Combat.CombatK.DamageBludgeoning] = Combat.DiceExtensions.Roll(world.System<Combat.CombatSystem>().Dice, (int)Math.Ceiling(pushed / 1.524f), 6) });
                c.Area!.CreatureGrid.Update(c);
            }
            c.Locals.Ints.Remove(BurrowingLocal);
            Pose(world, c, TranslateZ, 0f);
        }
        c.Society.MustRecheck.Clear();
        c.Actions.Clear();
        world.MarkChanged(c);
        if (under) ForkBurrow.Surfaced(world, c);
    }
}
