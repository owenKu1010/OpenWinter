using System.Globalization;
using System.Text;
using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Commands;

/// <summary>
/// How a placeable is turned, scaled and shifted beyond what its position and facing say (request 394): the engine's
/// visual transform, kept in the area's object file as flat float fields of the placeable. A field that is not there
/// is the channel's default (scale 1, the rest 0), so areas that never set one stay as they were. Rotations are in
/// degrees, shifts in metres; turning over (upside down or on its side) is a rotation of 180 about X or Y.
/// </summary>
public readonly record struct PlaceableLook(
    float Scale, float ScaleX, float ScaleY, float ScaleZ,
    float RotateX, float RotateY, float RotateZ,
    float TranslateX, float TranslateY, float TranslateZ)
{
    public static readonly PlaceableLook None = new(1, 1, 1, 1, 0, 0, 0, 0, 0, 0);

    /// <summary>The GIT field of each channel, in the order of the record's members, with its default.</summary>
    public static readonly (string Field, float Default)[] Fields =
    [
        ("OwScale", 1), ("OwScaleX", 1), ("OwScaleY", 1), ("OwScaleZ", 1),
        ("OwRotateX", 0), ("OwRotateY", 0), ("OwRotateZ", 0),
        ("OwTranslateX", 0), ("OwTranslateY", 0), ("OwTranslateZ", 0),
    ];

    public float[] Values() => [Scale, ScaleX, ScaleY, ScaleZ, RotateX, RotateY, RotateZ, TranslateX, TranslateY, TranslateZ];

    public static PlaceableLook FromValues(IReadOnlyList<float> v) => new(v[0], v[1], v[2], v[3], v[4], v[5], v[6], v[7], v[8], v[9]);

    /// <summary>Whether the placeable is shown just as its data says without any of this.</summary>
    public bool IsNone => Values().Zip(Fields, (v, f) => v == f.Default).All(same => same);

    /// <summary>Reads a placeable's fields; those missing are the defaults.</summary>
    public static PlaceableLook Read(GffStruct node)
    {
        var v = new float[Fields.Length];
        for (int i = 0; i < v.Length; i++)
            v[i] = node.Find(Fields[i].Field) is { Type: GffType.Float, Value: uint bits } ? BitConverter.UInt32BitsToSingle(bits) : Fields[i].Default;
        return FromValues(v);
    }

    /// <summary>
    /// Writes the look. A field already there is set (a default included); one that is missing is added only when it
    /// differs from the default. Null when nothing would change.
    /// </summary>
    public IEditCommand? Write(GffStruct node, string label = "Change look")
    {
        var parts = new List<IEditCommand>();
        var values = Values();
        for (int i = 0; i < values.Length; i++)
        {
            if (!float.IsFinite(values[i])) throw new FieldEditException("Not a number.");
            var had = node.Find(Fields[i].Field);
            float now = had is { Type: GffType.Float, Value: uint bits } ? BitConverter.UInt32BitsToSingle(bits) : Fields[i].Default;
            if (now == values[i] || (had == null && values[i] == Fields[i].Default)) continue;
            parts.Add(new SetFieldCommand(node, Fields[i].Field, GffType.Float, BitConverter.SingleToUInt32Bits(values[i]), label));
        }
        return parts.Count == 0 ? null : new CompositeCommand(label, parts);
    }
}

/// <summary>
/// A placeable one can sit on (request 394): the local variables the engine reads. Using the placeable then walks the
/// character there and sits it down, with no script. Unused variables are not written; unchecking removes them all.
/// </summary>
public readonly record struct PlaceableSeat(bool Sittable, float X, float Y, float Z, float Face, string Anim)
{
    public const string DefaultAnim = "chair";
    public const float DefaultFace = 180;
    public static readonly string[] Anims = ["chair", "ground", "lie"];
    public static readonly PlaceableSeat None = new(false, 0, 0, 0, DefaultFace, DefaultAnim);

    const string Sit = "OW_SIT", SitX = "OW_SIT_X", SitY = "OW_SIT_Y", SitZ = "OW_SIT_Z", SitFace = "OW_SIT_FACE", SitAnim = "OW_SIT_ANIM";

    static readonly string[] Names = [Sit, SitX, SitY, SitZ, SitFace, SitAnim];

    public static PlaceableSeat Read(GffStruct node, Func<byte[], string> decode)
    {
        var all = VarEdit.Of(node).Select(e => VarEdit.Read(e, decode)).ToList();
        string? Get(string name) => all.FirstOrDefault(v => v.Name == name).Value;
        float F(string name, float fallback) => float.TryParse(Get(name), NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : fallback;
        bool on = int.TryParse(Get(Sit), NumberStyles.Integer, CultureInfo.InvariantCulture, out int i) && i != 0;
        string anim = Get(SitAnim) is { Length: > 0 } a && Anims.Contains(a) ? a : DefaultAnim;
        return new(on, F(SitX, 0), F(SitY, 0), F(SitZ, 0), F(SitFace, DefaultFace), anim);
    }

    public IEditCommand? Write(GffStruct node, Func<string, byte[]> encode, Func<byte[], string> decode, string label = "Change seat")
    {
        // Using a seat needs a placeable that can be used: a stool or a bed in the game's own files is not.
        bool needsUse = Sittable && !(node.Find("Useable") is { Value: uint u } && u != 0);
        if (this == Read(node, decode) && !needsUse) return null;
        var parts = new List<IEditCommand>();
        if (needsUse)
        {
            var use = new SetFieldCommand(node, "Useable", GffType.Byte, 1u, label);
            use.Do(); // applied like the rest, to be undone below
            parts.Add(use);
        }
        void Remove(string name)
        {
            // The same name can stand twice in a hand-made list: take every one.
            for (int at; (at = VarEdit.IndexOf(node, name, decode)) >= 0;)
            {
                var c = VarEdit.Remove(node, at, label)!;
                c.Do();
                parts.Add(c);
            }
        }
        void SetOrRemove(string name, bool use, int type, string value)
        {
            if (!use) { Remove(name); return; }
            var c = VarEdit.Set(node, name, type, value, encode, decode, label);
            c.Do();
            parts.Add(c);
        }
        static string Num(float f) => f.ToString("R", CultureInfo.InvariantCulture);
        if (!Sittable) foreach (var n in Names) Remove(n);
        else
        {
            SetOrRemove(Sit, true, VarEdit.Int, "1");
            SetOrRemove(SitX, X != 0, VarEdit.Float, Num(X));
            SetOrRemove(SitY, Y != 0, VarEdit.Float, Num(Y));
            SetOrRemove(SitZ, Z != 0, VarEdit.Float, Num(Z));
            SetOrRemove(SitFace, Face != DefaultFace, VarEdit.Float, Num(Face));
            SetOrRemove(SitAnim, Anim != DefaultAnim, VarEdit.String, Anim);
        }
        // The edits were applied to build them (a later one reads the list an earlier one left); the stack applies them again.
        for (int i = parts.Count - 1; i >= 0; i--) parts[i].Undo();
        return parts.Count == 0 ? null : new CompositeCommand(label, parts);
    }
}
