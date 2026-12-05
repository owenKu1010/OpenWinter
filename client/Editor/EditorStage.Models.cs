using System.Diagnostics;
using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Client.Views;
using OpenWinter.Editor.Browse;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using OpenWinter.Game.Objects;
using OpenWinter.Net;
using Godot;

namespace OpenWinter.Client.Editor;

// Creatures and items placed in the area show as the game draws them: a creature with its
// body, colours and what it wears and holds, an item as it lies on the ground. They are
// built from the editor's own data, a few each frame so that a crowded area opens at once.
public partial class EditorStage
{
    /// <summary>What an item blueprint looks like, by name; null for one that cannot be read.</summary>
    readonly Dictionary<string, ItemVisual?> _itemLooks = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Creatures or items still wait for their models.</summary>
    bool _modelsPending;
    /// <summary>How long one frame may spend building creature and item models, in milliseconds.</summary>
    const double ModelBudget = 12;

    static bool Modelled(AreaObjectKind kind) => kind is AreaObjectKind.Creature or AreaObjectKind.Item;

    /// <summary>EE keeps part numbers above 255 in a parallel "x"-prefixed field.</summary>
    static int Wide(GffStruct s, string field) => s.Find("x" + field)?.Value is uint wide ? (int)wide : Number(s, field);

    static ItemVisual ItemLook(GffStruct t, int slot) => new()
    {
        Slot = slot,
        BaseItem = Number(t, "BaseItem"),
        ModelParts = [(ushort)Wide(t, "ModelPart1"), (ushort)Wide(t, "ModelPart2"), (ushort)Wide(t, "ModelPart3")],
        Colors = ItemFactory.ColorFields.Select(f => (byte)Number(t, f)).ToArray(),
        ArmorParts = ItemFactory.ArmorPartFields.Select(f => f.Length == 0 ? (ushort)0 : (ushort)Wide(t, f)).ToArray(),
    };

    /// <summary>An equipment list entry is either a whole item or the name of a blueprint.</summary>
    ItemVisual? EquippedLook(GffStruct entry)
    {
        int slot = (int)entry.Id;
        foreach (string field in new[] { "EquippedRes", "InventoryRes" })
        {
            if (entry.GetRaw(field) is not { Length: > 0 } raw) continue;
            string name = Encoding.ASCII.GetString(raw);
            if (!_itemLooks.TryGetValue(name, out var look))
            {
                try { look = Read(rm => rm.Read(name, ResType.Uti)) is { } bytes ? ItemLook(GffDocument.Load(bytes).Root, 0) : null; }
                catch (Exception e) when (e is GffFormatException or IOException or InvalidDataException or EndOfStreamException) { look = null; }
                _itemLooks[name] = look;
            }
            return look == null ? null : new ItemVisual { Slot = slot, BaseItem = look.BaseItem, ModelParts = look.ModelParts, Colors = look.Colors, ArmorParts = look.ArmorParts };
        }
        return entry.Find("BaseItem") != null ? ItemLook(entry, slot) : null;
    }

    /// <summary>A placed creature's or item's fields as the look the game's views are built from.</summary>
    Appearance LookOf(AreaObject o)
    {
        var s = o.Node;
        if (o.Kind == AreaObjectKind.Item) return new Appearance { Type = Number(s, "BaseItem"), Equipment = { ItemLook(s, 0) } };
        return CreatureLook(s);
    }

    Appearance CreatureLook(GffStruct s)
    {
        var look = new Appearance
        {
            Type = Number(s, "Appearance_Type"), Gender = (byte)Number(s, "Gender"), Phenotype = (byte)Number(s, "Phenotype"),
            BodyParts = CreatureFactory.BodyPartFields.Select(f => (ushort)Wide(s, f)).ToArray(),
            Colors = [(byte)Number(s, "Color_Skin"), (byte)Number(s, "Color_Hair"), (byte)Number(s, "Color_Tattoo1"), (byte)Number(s, "Color_Tattoo2")],
            Tail = s.Find("Tail_New") != null ? Number(s, "Tail_New") : Number(s, "Tail"),
            Wings = s.Find("Wings_New") != null ? Number(s, "Wings_New") : Number(s, "Wings"),
        };
        foreach (var entry in s.GetList("Equip_ItemList"))
            if (EquippedLook(entry) is { } worn) look.Equipment.Add(worn);
        return look;
    }

    public ClientContent? Content => _content;
    /// <summary>Where an item is worn, by preference: the chest, the head, the back, then the hands.</summary>
    static readonly int[] WornSlots = [0x2, 0x1, 0x40, 0x10, 0x20];

    /// <summary>
    /// The look a sheet shows: a creature as it stands, or an item worn by a plain human, so
    /// that armour parts, colours and helmets show on a body. Null when there is nothing to
    /// draw: the game's files are not read, or the item is not worn where it shows.
    /// </summary>
    public Appearance? SheetLook(GffStruct s, bool item)
    {
        if (_content == null) return null;
        if (!item) return CreatureLook(s);
        string slots = _content.Resources.TwoDA("baseitems").Get(Number(s, "BaseItem"), "EquipableSlots");
        int mask = slots.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && int.TryParse(slots.AsSpan(2), System.Globalization.NumberStyles.HexNumber, null, out int m) ? m : 0;
        int slot = WornSlots.FirstOrDefault(b => (mask & b) != 0);
        if (slot == 0) return null;
        return new Appearance
        {
            Type = 6, // human
            BodyParts = Enumerable.Repeat((ushort)1, CreatureFactory.BodyPartFields.Length).ToArray(),
            Colors = [2, 2, 0, 0],
            Equipment = { ItemLook(s, slot) },
        };
    }

    /// <summary>One number for everything a look is made of: when it changes, the model is built again.</summary>
    internal static int Fingerprint(Appearance a)
    {
        var hash = new HashCode();
        hash.Add(a.Type); hash.Add(a.Gender); hash.Add(a.Phenotype); hash.Add(a.Tail); hash.Add(a.Wings);
        foreach (ushort p in a.BodyParts) hash.Add(p);
        foreach (byte c in a.Colors) hash.Add(c);
        foreach (var e in a.Equipment)
        {
            hash.Add(e.Slot); hash.Add(e.BaseItem);
            foreach (ushort p in e.ModelParts) hash.Add(p);
            foreach (byte c in e.Colors) hash.Add(c);
            foreach (ushort p in e.ArmorParts) hash.Add(p);
        }
        return hash.ToHashCode();
    }

    const string BaseMeta = "ow_look_base";

    /// <summary>
    /// Turns, scales and shifts a placeable's model as its data says (request 394), the way the game does with the
    /// visual transform: about the model's own origin, in the object's space. The model's parts keep their own
    /// transform as it was built, so the look can change or go again without building the model anew.
    /// </summary>
    static void ApplyLook(Node view, GffStruct node)
    {
        var look = PlaceableLook.Read(node);
        var pose = new OpenWinter.Client.Views.WorldFx.Logic.VisualPose(look.Scale, look.RotateX, look.RotateY, look.RotateZ,
            look.TranslateX, look.TranslateY, look.TranslateZ, 1, look.ScaleX, look.ScaleY, look.ScaleZ);
        var xf = OpenWinter.Client.Rendering.Convert.T(pose.Matrix());
        foreach (var child in view.GetChildren())
        {
            if (child is not Node3D n) continue;
            if (!n.HasMeta(BaseMeta))
            {
                if (pose.IsIdentity) continue;
                n.SetMeta(BaseMeta, n.Transform);
            }
            var basis = n.GetMeta(BaseMeta).AsTransform3D();
            n.Transform = pose.IsIdentity ? basis : xf * basis;
        }
    }

    /// <summary>
    /// Brings one creature's or item's model in line with its data. The model stands in a
    /// holder the editor moves and turns, so that dragging never builds it again. False when
    /// the frame's time for building is used up: it is built on a later frame.
    /// </summary>
    bool RefreshModelled(AreaObject o, Stopwatch clock)
    {
        var appearance = LookOf(o);
        var look = new Look(appearance.Type, 0, 0, Fingerprint(appearance));
        var at = Where(o);
        float facing = ObjectEdit.Facing(o.Node) ?? 0;
        bool has = _views.TryGetValue(o.Node, out var had);
        if (!has || had.Look != look)
        {
            if (clock.Elapsed.TotalMilliseconds > ModelBudget) return false;
            had.View?.QueueFree();
            Node3D? holder = null;
            try
            {
                var spawn = new SpawnMessage
                {
                    ObjectId = (uint)(_views.Count + 1), Kind = o.Kind == AreaObjectKind.Creature ? ObjectKind.Creature : ObjectKind.Item,
                    Appearance = appearance,
                };
                ObjectView? view = o.Kind == AreaObjectKind.Creature ? CreatureView.Create(spawn, _content!) : StaticObjectView.Create(spawn, _content!);
                if (view != null)
                {
                    holder = new Node3D { Name = $"{o.Kind}_{o.Index}" };
                    holder.AddChild(view);
                    _models!.AddChild(holder);
                }
            }
            catch (Exception e) when (e is IOException or InvalidDataException or EndOfStreamException or ArgumentException or IndexOutOfRangeException or KeyNotFoundException or NullReferenceException)
            {
                GD.PrintErr($"[editor] model of {o.Kind} [{o.Index}]: {e.Message}"); // the marker still shows where it is
            }
            _views[o.Node] = had = (holder, look);
        }
        if (had.View is { } shown)
        {
            shown.Position = at;
            shown.Rotation = new Vector3(0, 0, facing);
            shown.Visible = !_hidden.Contains(o.Kind);
        }
        return true;
    }

    /// <summary>How many objects of a kind in the shown area have a model, and how many there are (development runs).</summary>
    public (int Built, int All) ModelCounts(AreaObjectKind kind) =>
        (_objects.Count(o => o.Kind == kind && _views.TryGetValue(o.Node, out var v) && v.View != null), _objects.Count(o => o.Kind == kind));

    public bool ModelsPending => _modelsPending;
}
