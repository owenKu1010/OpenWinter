using Godot;

namespace OpenWinter.Client.Rendering;

/// <summary>
/// The enhanced style's shadows of torches, braziers and lamps: of an area's point lights, the few that light the
/// player's surroundings most cast shadows of creatures and loose objects (Options, "Torch and lamp shadows"), fading in
/// and out as the player moves. Flames and lamps among them burn brighter meanwhile (an area has so many weak lights that
/// the shadows hardly showed), and flames flicker slightly. The original has none of it, so the original style leaves every
/// light alone. Tiles cast none: a wall torch's light sits inside its own sconce, which is part of the tile's mesh and
/// would shade everything.
/// </summary>
public partial class LightShadows : Node
{
    /// <summary>Render layer of placeables and doors that cast shadows in these lights (creatures: CreatureLight.CasterLayer).</summary>
    public const uint ObjectLayer = 1u << 16;
    const string Group = "ow_area_light", Flame = "ow_flame", BaseEnergy = "ow_base_energy";
    const float Opacity = 0.9f, Strong = 1.4f, FadeSeconds = 0.5f, Interval = 0.25f;

    /// <summary>Makes an area light a candidate for shadows; a source is a flame or lamp one can see, not a tile's fill light.</summary>
    public static void Register(OmniLight3D light, bool source = false, bool flame = false)
    {
        light.AddToGroup(Group);
        light.ShadowCasterMask = Views.CreatureLight.CasterLayer | ObjectLayer;
        // In the air (volumetric fog) only flames and lamps show; a tile's fill light has no place it comes from.
        light.LightVolumetricFogEnergy = source ? 1.2f : 0f;
        if (source) light.SetMeta(BaseEnergy, light.LightEnergy);
        if (flame) light.AddToGroup(Flame);
    }

    /// <summary>Lets an object's meshes cast shadows in these lights.</summary>
    public static void MarkCaster(Node root)
    {
        foreach (var mi in root.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
            if (mi.CastShadow != GeometryInstance3D.ShadowCastingSetting.Off) mi.Layers |= ObjectLayer;
    }

    /// <summary>How much a light gives at a distance: what the lights are ranked by.</summary>
    static float Weight(float energy, float brightness, float range, float distance) =>
        range <= 0 || distance >= range ? 0f : energy * brightness * (1f - distance / range);

    readonly HashSet<OmniLight3D> _wanted = new(), _active = new();
    double _next;
    bool _flickering;

    public override void _Process(double delta)
    {
        int count = Preferences.GraphicsApply.Current.ShadowedLights;
        _next -= delta;
        if (_next <= 0)
        {
            _next = Interval;
            Choose(count);
        }
        _active.RemoveWhere(l => !IsInstanceValid(l) || !l.IsInsideTree());
        float step = (float)delta / FadeSeconds * Opacity;
        foreach (var light in _active.ToList())
        {
            float target = _wanted.Contains(light) ? Opacity : 0f;
            light.ShadowOpacity = Mathf.MoveToward(light.ShadowOpacity, target, step);
            Brighten(light);
            if (target > 0 || light.ShadowOpacity > 0) continue;
            light.ShadowEnabled = false;
            _active.Remove(light);
        }
        Flicker();
    }

    void Choose(int count)
    {
        _wanted.Clear();
        if (count <= 0 || GetViewport()?.GetCamera3D() is not { } camera) return;
        var at = camera is Gameplay.OrbitCamera { Target: { } t } && IsInstanceValid(t) ? t.GlobalPosition : camera.GlobalPosition;
        var ranked = new List<(float Weight, OmniLight3D Light)>();
        foreach (var node in GetTree().GetNodesInGroup(Group))
        {
            if (node is not OmniLight3D light || !light.IsVisibleInTree()) continue;
            var c = light.LightColor;
            float weight = Weight(light.HasMeta(BaseEnergy) ? light.GetMeta(BaseEnergy).AsSingle() : light.LightEnergy, 0.2126f * c.R + 0.7152f * c.G + 0.0722f * c.B, light.OmniRange, light.GlobalPosition.DistanceTo(at));
            if (light.HasMeta(BaseEnergy)) weight *= 2f;
            // A light that already casts keeps its place against one about as strong (no switching between equals).
            if (weight > 0) ranked.Add((_active.Contains(light) ? weight * 1.2f : weight, light));
        }
        foreach (var (_, light) in ranked.OrderByDescending(r => r.Weight).Take(count))
        {
            _wanted.Add(light);
            if (!_active.Add(light)) continue;
            light.OmniShadowMode = count >= 8 ? OmniLight3D.ShadowMode.Cube : OmniLight3D.ShadowMode.DualParaboloid;
            light.ShadowOpacity = 0f;
            light.ShadowEnabled = true;
        }
    }

    /// <summary>A source's strength: more while it casts, and wavering if it is a flame.</summary>
    void Brighten(OmniLight3D light, float wave = 0f)
    {
        if (!light.HasMeta(BaseEnergy)) return;
        float cast = _active.Contains(light) ? light.ShadowOpacity / Opacity : 0f;
        float energy = light.GetMeta(BaseEnergy).AsSingle();
        light.LightEnergy = Mathf.Lerp(energy, Math.Max(energy * 1.25f, Strong), cast) * (1f + wave);
    }

    void Flicker()
    {
        bool on = Preferences.GraphicsApply.Current.Style == Preferences.VisualStyle.Enhanced;
        if (!on && !_flickering) return;
        _flickering = on;
        float time = Time.GetTicksMsec() / 1000f;
        foreach (var node in GetTree().GetNodesInGroup(Flame))
        {
            if (node is not OmniLight3D light) continue;
            float phase = light.GetInstanceId() % 97;
            Brighten(light, !on ? 0f : 0.05f * Mathf.Sin(time * 7.3f + phase) + 0.03f * Mathf.Sin(time * 13.1f + phase * 1.7f));
        }
    }
}
