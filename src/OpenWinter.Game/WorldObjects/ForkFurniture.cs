using System.Globalization;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.WorldObjects;

/// <summary>
/// What a placeable does when used, set by its own local variables (request 395; furniture is an ordinary placeable):
/// OW_REST (non-zero: using it walks the user there, lies down and rests as the rest button does: the same refusals,
/// restduration, recovery, the module's rest events; the user gets up when done or cancelled; using it again while
/// resting cancels), OW_CRAFT (a crafting station kind, int or string: using it sends the client the notice
/// <c>craft-open</c> {object, kind} for the crafting window to open) and OW_LIGHT (non-zero: using it switches the
/// light on or off; the state is kept in the AREA's string local OW_LIGHTS_OFF, so a saved area carries it;
/// OW_LIGHT_COLOR / OW_LIGHT_RADIUS are passed on to the clients as set).
/// </summary>
public static class ForkFurniture
{
    public const string RestLocal = "OW_REST", CraftLocal = "OW_CRAFT", LightLocal = "OW_LIGHT",
        LightColorLocal = "OW_LIGHT_COLOR", LightRadiusLocal = "OW_LIGHT_RADIUS", AreaOffLocal = "OW_LIGHTS_OFF";

    static float Number(Placeable p, string name) =>
        p.Locals.Floats.TryGetValue(name, out var f) ? f : p.Locals.Ints.TryGetValue(name, out var i) ? i : 0;

    public static bool IsBed(Placeable p) => Number(p, RestLocal) != 0;
    public static bool IsLight(Placeable p) => Number(p, LightLocal) != 0;

    /// <summary>The station kind of OW_CRAFT (an int, or a string such as "forge"), null when none is set.</summary>
    public static string? CraftKind(Placeable p)
    {
        if (p.Locals.Ints.TryGetValue(CraftLocal, out var i) && i != 0) return i.ToString(CultureInfo.InvariantCulture);
        if (p.Locals.Strings.TryGetValue(CraftLocal, out var s) && s.Trim().Length > 0) return s.Trim();
        return null;
    }

    /// <summary>Runs whatever the furniture locals ask for when <paramref name="by"/> uses the placeable.</summary>
    public static void Use(World world, Placeable p, Creature by)
    {
        if (p.IsDestroyed || by.IsDead) return;
        if (IsBed(p)) UseBed(world, p, by);
        if (CraftKind(p) is { } kind) world.Output?.Notify("craft-open", p, new { @object = p.Id, kind }, by);
        if (IsLight(p)) SetLight(world, p, !p.Illuminated);
    }

    static void UseBed(World world, Placeable p, Creature by)
    {
        // Using the bed again while resting on it: get up.
        if (by.SittingOn == p.Id)
        {
            foreach (var a in by.Actions.OfType<RestOnAction>().ToList()) { a.Cancel(world, by); by.Actions.Remove(a); }
            if (by.SittingOn == p.Id) DoorService.StandUp(world, by);
            return;
        }
        if (by.IsDying) return;
        if (world.Get<Creature>(p.Sitter) is { } other && other != by && other.SittingOn == p.Id) return;
        if (!RestAction.CanRest(world, by, false, out var why))
        {
            if (by.HasPlayer) world.Output?.SendMessage(by, why);
            return;
        }
        by.Actions.Insert(Math.Min(1, by.Actions.Count), new RestOnAction { Target = p.Id, Run = false });
    }

    // ---- light ----

    /// <summary>How the area's list names a light: tag and position (a placeable has no id that survives a save).</summary>
    public static string LightKey(Placeable p) => string.Create(CultureInfo.InvariantCulture,
        $"{p.Tag}@{p.Position.X:0.##},{p.Position.Y:0.##},{p.Position.Z:0.##}");

    static HashSet<string> OffSet(Area area) =>
        new((area.Locals.Strings.GetValueOrDefault(AreaOffLocal) ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);

    /// <summary>Whether the area's list has this light switched off.</summary>
    public static bool IsOff(Placeable p) => p.Area != null && OffSet(p.Area).Contains(LightKey(p));

    /// <summary>Switches the light: the placeable's illumination, the area's list and a notice to the clients.</summary>
    public static void SetLight(World world, Placeable p, bool on)
    {
        if (p.Area is not { } area) return;
        var off = OffSet(area);
        if (on) off.Remove(LightKey(p)); else off.Add(LightKey(p));
        if (off.Count == 0) area.Locals.Strings.Remove(AreaOffLocal);
        else area.Locals.Strings[AreaOffLocal] = string.Join('|', off.OrderBy(k => k, StringComparer.Ordinal));
        area.Locals.Touch(AreaOffLocal);
        p.Illuminated = on;
        Announce(world, p, null);
    }

    /// <summary>A placeable that comes into an area: takes the state the area's list holds.</summary>
    public static void Restore(World world, Placeable p)
    {
        if (p.IsDestroyed || p.Area == null || !IsLight(p)) return;
        bool on = !IsOff(p);
        if (p.Illuminated == on) return;
        p.Illuminated = on;
        Announce(world, p, null);
    }

    /// <summary>Tells one player (or everyone in the area) about a light: <c>furniture-light</c>, and for everyone the area's lighting.</summary>
    public static void Announce(World world, Placeable p, Creature? to)
    {
        if (world.Output is not { } output || p.Area == null) return;
        float radius = Number(p, LightRadiusLocal);
        output.Notify("furniture-light", p, new
        {
            @object = p.Id, on = p.Illuminated,
            color = p.Locals.Ints.TryGetValue(LightColorLocal, out var c) ? c : (int?)null,
            radius = radius > 0 ? radius : (float?)null,
        }, to);
        if (to == null)
        {
            AreaSettings.Of(world, p.Area).LightingDirty = false;
            output.Notify("area-recompute-lighting", p.Area, new { placeables = Lights(p.Area) });
        }
    }

    static List<object> Lights(Area area) =>
        area.Objects.OfType<Placeable>().Select(x => (object)new { id = x.Id, on = x.Illuminated }).ToList();

    /// <summary>On arrival: tells the player which furniture lights are off or carry a colour or radius.</summary>
    public static void SendTo(World world, Creature pc, Area area)
    {
        bool anyOff = false;
        foreach (var p in area.Objects.OfType<Placeable>().Where(IsLight).ToList())
        {
            if (!p.Illuminated || p.Locals.Ints.ContainsKey(LightColorLocal) || Number(p, LightRadiusLocal) > 0)
                Announce(world, p, pc);
            anyOff |= !p.Illuminated;
        }
        if (anyOff) world.Output?.Notify("area-recompute-lighting", area, new { placeables = Lights(area) }, pc);
    }
}

/// <summary>Walks to a bed (OW_REST), lies down and rests on it with <see cref="RestAction"/>, then gets up.</summary>
public sealed class RestOnAction : ApproachAction
{
    RestAction? _rest;
    bool _seated;
    public RestOnAction() { Range = 1.2f; }
    public override int ActionType => 17; // ACTION_REST

    protected override ActionStatus Arrive(World world, GameObject owner, GameObject target)
    {
        if (owner is not Creature c || target is not Placeable bed) return ActionStatus.Failed;
        if (!RestAction.CanRest(world, c, false, out var why))
        {
            if (c.HasPlayer) world.Output?.SendMessage(c, why);
            return ActionStatus.Failed;
        }
        if (!DoorService.Sit(world, c, bed)) return ActionStatus.Failed;
        _seated = true;
        _rest = new RestAction { Animation = ForkSeats.AnimationOf(ForkSeats.KindOf(bed)) };
        return Resting(world, c, bed, 0f);
    }

    public override ActionStatus Step(World world, GameObject owner, float dt)
    {
        // Once resting, the rest action keeps its own time.
        if (_rest != null && owner is Creature c && world.Get<Placeable>(Target) is { } bed) return Resting(world, c, bed, dt);
        return base.Step(world, owner, dt);
    }

    ActionStatus Resting(World world, Creature c, Placeable bed, float dt)
    {
        var status = _rest!.Step(world, c, dt);
        if (status != ActionStatus.InProgress) GetUp(world, c, bed);
        return status;
    }

    void GetUp(World world, Creature c, Placeable bed)
    {
        if (_seated && c.SittingOn == bed.Id) DoorService.StandUp(world, c);
        _seated = false;
    }

    public override void Cancel(World world, GameObject owner)
    {
        base.Cancel(world, owner);
        if (owner is not Creature c) return;
        _rest?.Cancel(world, c);
        if (_seated && world.Get<Placeable>(Target) is { } bed) GetUp(world, c, bed);
    }
}
