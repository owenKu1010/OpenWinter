using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.WorldObjects;

/// <summary>
/// An object's visual transforms in the area file. Modules made for NWN:EE carry them in the object's struct as
/// VisTransformList (one entry per Scope; each channel a struct whose ValueTo is where it ends up) or, from older
/// builds, as a VisualTransform struct of plain floats; both are read.
/// OpenWinter's own flat floats (request 394) win over those, and are what a placeable is written back with:
/// OwScale (uniform; OBJECT_VISUAL_TRANSFORM_SCALE 10), OwScaleX / OwScaleY / OwScaleZ (per axis, channels 11 to 13),
/// OwRotateX / OwRotateY / OwRotateZ (degrees, 21 to 23), OwTranslateX / OwTranslateY / OwTranslateZ (metres, 31 to 33).
/// Only the base scope (0) is kept. A field left out is the channel's default; fields this code does not know stay in
/// the struct as they came (the placeable's template is the struct that is written back).
/// </summary>
public static class ForkVisualGit
{
    /// <summary>The per-axis scale channels, multiplied with the uniform scale (10): OW_SCALE_X, OW_SCALE_Y, OW_SCALE_Z.</summary>
    public const int ScaleX = 11, ScaleY = 12, ScaleZ = 13;
    public const int Scope = 0;

    public static readonly (int Transform, string Field)[] Channels =
    [
        (10, "OwScale"), (ScaleX, "OwScaleX"), (ScaleY, "OwScaleY"), (ScaleZ, "OwScaleZ"),
        (21, "OwRotateX"), (22, "OwRotateY"), (23, "OwRotateZ"),
        (31, "OwTranslateX"), (32, "OwTranslateY"), (33, "OwTranslateZ"),
    ];

    /// <summary>The channels NWN:EE names, besides the three scales.</summary>
    static readonly (int Transform, string Field)[] Original =
    [
        (21, "RotateX"), (22, "RotateY"), (23, "RotateZ"),
        (31, "TranslateX"), (32, "TranslateY"), (33, "TranslateZ"), (40, "AnimationSpeed"),
    ];

    /// <summary>The transforms a GIT or UTP struct carries in NWN:EE's own fields: only channels away from their defaults.</summary>
    static IEnumerable<(int Scope, int Transform, float Value)> FromOriginal(GffStruct s)
    {
        var entries = s.GetList("VisTransformList").Select(e => ((int)e.GetInt("Scope"), e)).ToList();
        if (entries.Count == 0 && s.GetStruct("VisualTransform") is { } older) entries.Add((Scope, older));
        foreach (var (scope, e) in entries)
        {
            float Read(string field, float def)
            {
                float v = e.GetStruct(field) is { } lerp ? lerp.GetFloat("ValueTo", def) : e.GetFloat(field, def);
                return float.IsFinite(v) ? v : def;
            }
            float x = Read("ScaleX", 1), y = Read("ScaleY", 1), z = Read("ScaleZ", 1);
            // X alone, or the same factor on all three axes, is the object's scale, as GetObjectVisualTransform reports it.
            if (y == z && (y == 1 || y == x)) { if (x != 1) yield return (scope, 10, x); }
            else
            {
                if (x != 1) yield return (scope, ScaleX, x);
                if (y != 1) yield return (scope, ScaleY, y);
                if (z != 1) yield return (scope, ScaleZ, z);
            }
            foreach (var (transform, field) in Original)
            {
                float def = transform == 40 ? 1 : 0, v = Read(field, def);
                if (v != def) yield return (scope, transform, v);
            }
        }
    }

    /// <summary>Reads the fields of a GIT or UTP struct into the object's transforms (none when none is set).</summary>
    public static void Load(GameObject o, GffStruct s)
    {
        foreach (var (scope, transform, value) in FromOriginal(s)) Keep(o, scope, transform, value);
        foreach (var (transform, field) in Channels)
        {
            if (!s.Has(field)) continue;
            float value = s.GetFloat(field, VisualTransform.Default(transform));
            if (!float.IsFinite(value)) continue;
            if (value != VisualTransform.Default(transform)) Keep(o, Scope, transform, value);
            else o.VisualTransforms?.Remove((Scope, transform));
        }
    }

    static void Keep(GameObject o, int scope, int transform, float value)
    {
        o.VisualTransforms ??= new();
        o.VisualTransforms[(scope, transform)] = new VisualTransform { From = value, To = value };
    }

    /// <summary>Writes the placeable's base-scope transforms (where they now are, at the end of any lerp) into its struct.</summary>
    public static void Write(Placeable p, GffStruct s)
    {
        var original = FromOriginal(s).Where(t => t.Scope == Scope).Select(t => t.Transform).ToHashSet();
        foreach (var (transform, field) in Channels)
        {
            float def = VisualTransform.Default(transform);
            float value = p.VisualTransforms != null && p.VisualTransforms.TryGetValue((Scope, transform), out var vt) ? vt.To : def;
            var f = s.Field(field);
            // A channel the module's own fields set and a script has since put back is written too, or it would return.
            if (f == null) { if (value != def || original.Contains(transform)) s.SetFloat(field, value); continue; }
            if (f.Type == GffType.Double) f.Value = (double)value;
            else { f.Type = GffType.Float; f.Value = value; }
        }
    }

    /// <summary>The base-scope value of a channel as the placeable has it now.</summary>
    public static float Get(GameObject o, int transform) =>
        o.VisualTransforms != null && o.VisualTransforms.TryGetValue((Scope, transform), out var vt) ? vt.To : VisualTransform.Default(transform);

    /// <summary>Sets a base-scope channel at once and tells the clients (the visual-transform notice SetObjectVisualTransform sends).</summary>
    public static void Set(World world, GameObject o, int transform, float value)
    {
        o.VisualTransforms ??= new();
        float old = o.VisualTransforms.TryGetValue((Scope, transform), out var prev) ? prev.ValueAt(world.Time) : VisualTransform.Default(transform);
        o.VisualTransforms[(Scope, transform)] = new VisualTransform { From = value, To = value, StartTime = world.Time, PauseWithGame = true };
        world.Output?.Notify("visual-transform", o, new
        {
            transform, scope = Scope, from = old, value, lerp = 0, duration = 0f, pauseWithGame = true, behavior = 0, repeats = 0,
        });
    }
}
