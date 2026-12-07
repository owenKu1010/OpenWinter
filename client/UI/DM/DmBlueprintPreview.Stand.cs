using Godot;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Client.Rendering;
using OpenWinter.Client.Views;
using OpenWinter.Game.Objects;
using OpenWinter.Net;

namespace OpenWinter.Client.UI.DM;

/// <summary>
/// Every item in 3D (the user, 12-07: "全部的東西都要3d 預覽"; 規矩-種族職業新系統.md): what the shop, crafting and choice
/// windows put on their display stand, never an empty frame. In order: armour worn by a plain body (an armour's
/// ground model is a heap); O5's stand-in model for a blueprint whose own is the generic bag (localization/item_models.tsv,
/// from 專案資料/遷移/暫存/O5/bazaar_3d對應.tsv: the workshop packs' model when loaded, else the column 4 model); the
/// item's own model; its base item's default model (scrolls, potions, bolts); the bag. The frame scales to the model.
/// </summary>
public partial class DmBlueprintPreview
{
    const int ArmorBase = 16, ChestSlot = 2, HumanAppearance = 6;
    const string Bag = "it_bag";

    sealed record StandIn(string Model, string Fallback);
    static Dictionary<string, StandIn>? _standIns;

    /// <summary>O5's table: resref → stand-in model and the original model to use when that one isn't installed.</summary>
    static Dictionary<string, StandIn> StandIns => _standIns ??= LoadStandIns();

    static Dictionary<int, string>? _kindModels;

    /// <summary>O5's second table (item_models_base.tsv): baseitems row → the model for an item of that kind with no model
    /// of its own (rings, boots, amulets... whose ground model is the generic bag).</summary>
    static Dictionary<int, string> KindModels => _kindModels ??= LoadKindModels();

    static string? Table(string name)
    {
        var roots = new[] { System.IO.Path.GetDirectoryName(OS.GetExecutablePath()), ProjectSettings.GlobalizePath("res://") + "/.." };
        return roots.Where(r => !string.IsNullOrEmpty(r)).Select(r => System.IO.Path.Combine(r!, "localization", name)).FirstOrDefault(System.IO.File.Exists);
    }

    static Dictionary<int, string> LoadKindModels()
    {
        var map = new Dictionary<int, string>();
        if (Table("item_models_base.tsv") is not { } file) return map;
        foreach (var line in System.IO.File.ReadLines(file).Skip(1))
        {
            var f = line.Split('	');
            if (f.Length >= 2 && int.TryParse(f[0].Trim(), out int row) && f[1].Trim().Length > 0) map[row] = f[1].Trim();
        }
        return map;
    }

    /// <summary>Whether a blueprint has a model of its own (a simple item's numbered part, a composite's base part), not the bag the ground model falls back to.</summary>
    bool OwnModel(GffStruct uti, int baseItem)
    {
        var items = _content.Resources.TwoDA("baseitems");
        string cls = items.Get(baseItem, "ItemClass").ToLowerInvariant();
        if (cls.Length == 0) return false;
        int type = items.GetInt(baseItem, "ModelType");
        if (type == 3) return true;   // armour: worn or its own panel
        var visual = VisualOf(uti);
        int part = visual.ModelParts.Length > 0 && visual.ModelParts[0] > 0 ? visual.ModelParts[0] : 1;
        return type == 2 ? _content.Models.Get($"{cls}_b_{part:000}") != null : _content.Models.Get($"{cls}_{part:000}") != null;
    }

    static Dictionary<string, StandIn> LoadStandIns()
    {
        var map = new Dictionary<string, StandIn>(StringComparer.OrdinalIgnoreCase);
        var file = Table("item_models.tsv");
        if (file == null) return map;
        foreach (var line in System.IO.File.ReadLines(file).Skip(1))
        {
            var f = line.Split('\t');
            if (f.Length >= 4 && f[0].Length > 0 && f[1].Length > 0) map[f[0].Trim()] = new StandIn(f[1].Trim(), f[3].Trim());
        }
        return map;
    }

    /// <summary>A node made elsewhere (a live effect from EffectPlayer.BuildModel) on the stand; the frame fits what it
    /// has of meshes, and a cloud of particles only keeps the default view.</summary>
    public void ShowNode(Node3D node, string key, float distance = 0)
    {
        Clear();
        _shown = key;
        _frame.Visible = true;
        _creatureBox.Visible = false;
        _pivot.AddChild(node);
        if (distance <= 0) { Frame(node); return; }
        // An effect is mostly particles, which no box measures: a fixed view a little above, about a body's height in frame.
        _pivot.Position = Vector3.Zero;
        float up = Mathf.DegToRad(18);
        _camera.Position = new Vector3(0, -distance * Mathf.Cos(up), distance * Mathf.Sin(up) + 1f);
        _camera.LookAt(new Vector3(0, 0, 1f));   // the same up as Frame's standing view
        _measure.Text = "";
    }

    /// <summary>A live effect on a plain human at the node the game puts it (headconjure, impact, rhand; "" = at the feet),
    /// so it is seen at its size and place; the frame takes in the body and a little above the head.</summary>
    public void ShowOnBody(Node3D fx, string node, string key)
    {
        Clear();
        _shown = key;
        _frame.Visible = true;
        _creatureBox.Visible = false;
        var look = new Appearance
        {
            Type = HumanAppearance, Gender = 0, Phenotype = 0,
            BodyParts = Enumerable.Repeat((ushort)1, CreatureFactory.BodyPartFields.Length).ToArray(),
            Colors = new byte[] { 2, 2, 0, 0 },
        };
        if (PartBasedBuilder.Build(look, _content) is not { } data) { ShowNode(fx, key, 4f); return; }
        var body = ModelBuilder.BuildStatic(data, _content.Materials, shareMeshes: false).Root;
        _pivot.AddChild(body);
        Frame(body, standing: true);
        Aabb? box = null;
        Collect(body, body.Transform.AffineInverse(), ref box);   // in the body's own space: fx goes under it
        var b = box ?? new Aabb(new Vector3(-0.3f, -0.3f, 0), new Vector3(0.6f, 0.6f, 1.8f));
        if (node.Length > 0 && body.FindChild(node, true, false) is Node3D anchor) anchor.AddChild(fx);
        else
        {
            // No such node in the part-built body: placed by the body's own box.
            float bottom = b.Position.Z, top = b.End.Z, mid = b.GetCenter().Z;
            fx.Position = new Vector3(b.GetCenter().X, b.GetCenter().Y, node switch
            {
                "headconjure" => top + 0.1f,
                "impact" => mid + (top - mid) * 0.4f,
                "rhand" or "lhand" => mid,
                _ => bottom,
            });
            body.AddChild(fx);
        }
        // Frame the body and the effect together: where the effect sits (its node may be well over the head), half a metre below and over a metre above.
        var at = body.Transform.AffineInverse() * fx.GlobalTransform.Origin;
        if (fx.IsInsideTree()) at = (body.GlobalTransform.AffineInverse() * fx.GlobalTransform).Origin;
        float lo = Math.Min(b.Position.Z, at.Z - 0.5f), hi = Math.Max(b.End.Z, at.Z + (node == "headconjure" ? 1.2f : 0.5f));   // head effects (vim_shwng*) rise well over their node
        var centre = body.Transform * new Vector3(b.GetCenter().X, b.GetCenter().Y, (lo + hi) * 0.5f);
        float tanV = Mathf.Tan(Mathf.DegToRad(_camera.Fov * 0.5f));
        float reach = (hi - lo) * 0.5f / tanV * 1.2f;
        float up = Mathf.DegToRad(15);
        _camera.Position = centre + new Vector3(0, -reach * Mathf.Cos(up), reach * Mathf.Sin(up));
        _camera.LookAt(centre);
        _measure.Text = "";
    }

    /// <summary>A model by its name (no blueprint); false when the content has no such model.</summary>
    public bool ShowModelName(string model, string key)
    {
        if (key == _shown) return HasModel;
        if (string.IsNullOrEmpty(model) || _content.Models.Get(model) is not { } data) return false;
        Clear();
        _shown = key;
        _frame.Visible = true;
        _creatureBox.Visible = false;
        var root = ModelBuilder.BuildStatic(data, _content.Materials, shareMeshes: false).Root;
        _pivot.AddChild(root);
        Frame(root);
        return true;
    }

    /// <summary>An item on the stand, by the order above; true when something is shown (always, unless the content lacks
    /// even the bag). Without <paramref name="orBag"/> the bag is left to the caller, which has a better stand-in of its kind.</summary>
    public bool ShowItem(string resref, bool orBag = true)
    {
        _frame.Visible = true;
        _creatureBox.Visible = false;
        var uti = string.IsNullOrEmpty(resref) ? null : _content.Resources.ReadGff(resref, ResType.Uti);
        int baseItem = uti != null ? (int)uti.GetInt("BaseItem") : -1;
        if (uti != null && baseItem == ArmorBase && Mannequin(uti) is { } look)
        {
            ShowLook(look, "worn|" + resref, standing: true); // a body seen from above is a head and shoulders
            if (HasModel) return true;
        }
        if (!string.IsNullOrEmpty(resref) && StandIns.TryGetValue(resref, out var si)
            && (ShowModelName(si.Model, "standin|" + resref + "|" + si.Model) || ShowModelName(si.Fallback, "standin|" + resref + "|" + si.Fallback)))
            return true;
        if (uti != null && !OwnModel(uti, baseItem) && KindModels.TryGetValue(baseItem, out var kindModel)
            && ShowModelName(kindModel, "kindmodel|" + baseItem))
            return true;
        if (uti != null)
        {
            Show("item", resref);
            if (HasModel) return true;
        }
        if (baseItem >= 0)
        {
            string model = _content.Resources.TwoDA("baseitems").Get(baseItem, "DefaultModel");
            if (model is { Length: > 0 } and not "****" && ShowModelName(model, "base|" + baseItem)) return true;
        }
        return orBag && ShowModelName(Bag, "bag");
    }

    /// <summary>A kind of item with no blueprint at hand (a weapon by its baseitems row): its first model parts, else its default model, else the bag.</summary>
    public bool ShowBaseItem(int baseItem)
    {
        _frame.Visible = true;
        _creatureBox.Visible = false;
        string key = "kind|" + baseItem;
        if (key == _shown) return HasModel;
        // A composite weapon's parts are named style × 10 + colour (wswls_b_011); the others by number (_001).
        ushort first = baseItem >= 0 && _content.Resources.TwoDA("baseitems").GetInt(baseItem, "ModelType") == 2 ? (ushort)11 : (ushort)1;
        var visual = new ItemVisual { BaseItem = baseItem, ModelParts = new ushort[] { first, first, first }, Colors = new byte[6] };
        if (baseItem >= 0 && PartBasedBuilder.GroundItem(visual, _content) is { } data)
        {
            Clear();
            _shown = key;
            var root = ModelBuilder.BuildStatic(data, _content.Materials, shareMeshes: false).Root;
            _pivot.AddChild(root);
            Frame(root);
            if (HasModel) return true;
        }
        string model = baseItem >= 0 ? _content.Resources.TwoDA("baseitems").Get(baseItem, "DefaultModel") : "";
        if (model is { Length: > 0 } and not "****" && ShowModelName(model, "base|" + baseItem)) return true;
        return ShowModelName(Bag, "bag");
    }

    /// <summary>A plain human wearing the armour: its parts over a bare body (the parts the armour leaves are the body's own).</summary>
    Appearance? Mannequin(GffStruct uti)
    {
        var visual = VisualOf(uti);
        visual.Slot = ChestSlot;
        var look = new Appearance
        {
            Type = HumanAppearance,
            Gender = 0,
            Phenotype = 0,
            BodyParts = Enumerable.Repeat((ushort)1, CreatureFactory.BodyPartFields.Length).ToArray(),
            Colors = new byte[] { 2, 2, 0, 0 },
        };
        look.Equipment.Add(visual);
        return look;
    }
}
