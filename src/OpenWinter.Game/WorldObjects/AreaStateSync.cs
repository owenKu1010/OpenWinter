using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Net;

namespace OpenWinter.Game.WorldObjects;

/// <summary>
/// When a player arrives in an area, re-sends the script-made changes the area
/// description doesn't carry (music, weather, fog, sky, wind, light, grass, explored
/// tiles, object visual overrides) using the same notify kinds as the live changes.
/// Runs one step after arrival so the client has loaded the area and its objects.
/// </summary>
public sealed class AreaStateSync : IWorldSystem
{
    readonly World _world;
    public int Order => 40;

    public AreaStateSync(World world)
    {
        _world = world;
        world.ObjectAdded += o =>
        {
            if (o is Placeable lit && ForkFurniture.IsLight(lit)) world.After(0, () => ForkFurniture.Restore(world, lit));
            if (o is Creature { IsPC: true } pc && pc.Area is { } area) world.After(0, () => Send(pc, area));
            // An object that comes into a running area with transforms from its file (furniture set down at home).
            else if (o.VisualTransforms is { Count: > 0 }) world.After(0, () => SendTransforms(o));
        };
    }

    public void Step(float dt) { }

    /// <summary>Sends everything <c>Send</c> sends on arrival again to every player in the area (the DM's reload-area, request 388).</summary>
    public void Resend(Area area)
    {
        foreach (var pc in area.Objects.OfType<Creature>().Where(c => c.IsPC).ToList()) Send(pc, area);
    }

    void SendTransforms(GameObject p)
    {
        if (p.IsDestroyed || p.Area == null || _world.Output is not { } output || p.VisualTransforms == null) return;
        foreach (var ((scope, transform), vt) in p.VisualTransforms)
            output.Notify("visual-transform", p, new
            {
                transform, scope, from = vt.From, value = vt.To, lerp = vt.LerpType, duration = vt.LerpDuration,
                pauseWithGame = vt.PauseWithGame, behavior = vt.Behavior, repeats = vt.Repeats, elapsed = _world.Time - vt.StartTime,
            });
    }

    /// <summary>
    /// Sends the area's script-made state to one player (music, weather, fog, sky, wind, light, grass, explored
    /// tiles, object visual overrides). Sent when a player is placed in the area (<c>World.ObjectAdded</c>) and
    /// by <see cref="GameServer.EnterArea"/> for a player who was already placed in it (a loaded game).
    /// </summary>
    public void Send(Creature pc, Area area)
    {
        if (pc.IsDestroyed || pc.Area != area || _world.Output is not { } output) return;
        if (area.Environment is { } env)
        {
            output.Notify("area-audio", area, SoundService.AudioData(env), pc);
            output.Notify("weather", area, WeatherSystem.Data(area, env), pc);
            output.Notify("area-fog", area, new { sun = env.SunFog, moon = env.MoonFog }, pc);
            output.Notify("area-skybox", area, new { skybox = env.SkyBox }, pc);
            output.Notify("area-wind", area, new { direction = SoundService.Vec(env.WindDirection), magnitude = env.WindMagnitude, yaw = env.WindYaw, pitch = env.WindPitch, scripted = env.WindScripted }, pc);
            if (env.SunDirectionSet) output.Notify("area-light-direction", area, new { type = 1, direction = SoundService.Vec(env.SunDirection), fade = 0f }, pc);
            if (env.MoonDirectionSet) output.Notify("area-light-direction", area, new { type = 0, direction = SoundService.Vec(env.MoonDirection), fade = 0f }, pc);
            if (env.DefaultGrassDisabled) output.Notify("area-grass", area, new { defaultDisabled = true }, pc);
            foreach (var grass in env.GrassOverrides.Values) output.Notify("area-grass", area, grass, pc);
            if (env.Explored.TryGetValue(pc.Id, out var tiles))
                for (int i = 0; i < tiles.Length; i++)
                    if (tiles[i]) output.Notify("tile-explored", area, new TileExploredNotice(area.Id, i % area.Width, i / area.Width, true), pc);
        }
        ForkFurniture.SendTo(_world, pc, area);
        Rules.ForkHeight.SendTo(_world, pc, area);   // raised and lowered ground (request 399)
        Rules.ForkWater.SendTo(_world, pc, area);    // raised and lowered water (request 421)
        AreaZones.SendTo(_world, pc, area);          // zones inside the area (request 430)
        AreaBounds.SendTo(_world, pc, area);         // the area's round edge (request 430 option)
        _world.System<Rules.EffectSystem>().SendAreaEffects(area, pc);   // lasting areas of effect the client's load cleared
        if (pc.ForcedDaylight >= 0 && pc.ForcedDaylightArea == area.Id)  // DayToNight / NightToDay, which her client resets on arrival
            output.Notify("day-night", pc, new { night = pc.ForcedDaylight == 0, transition = 0f }, pc);
        foreach (var o in area.Objects)
        {
            if (o.VisualTransforms != null)
                foreach (var ((scope, transform), vt) in o.VisualTransforms)
                    output.Notify("visual-transform", o, new
                    {
                        transform, scope, from = vt.From, value = vt.To, lerp = vt.LerpType, duration = vt.LerpDuration,
                        pauseWithGame = vt.PauseWithGame, behavior = vt.Behavior, repeats = vt.Repeats,
                        // How far the lerp has run, so the arriving client joins it mid-way.
                        elapsed = _world.Time - vt.StartTime,
                    }, pc);
            if (o.TextureReplacements != null)
                foreach (var (old, replacement) in o.TextureReplacements) output.Notify("object-texture", o, new { old, @new = replacement }, pc);
            if (o.AnimationReplacements != null)
                foreach (var (old, replacement) in o.AnimationReplacements) output.Notify("object-animation", o, new { old, @new = replacement }, pc);
            if (o.MaterialUniforms != null)
                foreach (var ((material, param), u) in o.MaterialUniforms) output.Notify("material-uniform", o, u.Data(material, param), pc);
            // Traps this player sees: detected, flagged, or its own party's.
            if (o is ITrappable && TrapSystem.Shows(_world, o, pc))
                output.Notify("trap-detected", o, TrapSystem.DetectedData(_world, o, pc, true), pc);
            if (o is Waypoint { HasMapNote: true, MapNoteEnabled: false } w)
                output.Notify("map-pin", w, new { enabled = false, note = w.MapNote.Resolve(_world.Resources.Talk), position = SoundService.Vec(w.Position) }, pc);
        }
    }
}
