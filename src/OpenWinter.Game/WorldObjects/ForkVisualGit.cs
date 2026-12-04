using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.WorldObjects;

/// <summary>
/// A placeable's visual transforms in the area file (request 394). The GIT placeable struct carries them as flat
/// floats of OpenWinter's own (the repository has no record of how NWN:EE names them, so these are ours):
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

    /// <summary>Reads the fields of a GIT or UTP struct into the placeable's base-scope transforms (none when none is set).</summary>
    public static void Load(Placeable p, GffStruct s)
    {
        foreach (var (transform, field) in Channels)
        {
            if (!s.Has(field)) continue;
            float value = s.GetFloat(field, VisualTransform.Default(transform));
            if (!float.IsFinite(value) || value == VisualTransform.Default(transform)) continue;
            p.VisualTransforms ??= new();
            p.VisualTransforms[(Scope, transform)] = new VisualTransform { From = value, To = value };
        }
    }

    /// <summary>Writes the placeable's base-scope transforms (where they now are, at the end of any lerp) into its struct.</summary>
    public static void Write(Placeable p, GffStruct s)
    {
        foreach (var (transform, field) in Channels)
        {
            float def = VisualTransform.Default(transform);
            float value = p.VisualTransforms != null && p.VisualTransforms.TryGetValue((Scope, transform), out var vt) ? vt.To : def;
            var f = s.Field(field);
            if (f == null) { if (value != def) s.SetFloat(field, value); continue; }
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
