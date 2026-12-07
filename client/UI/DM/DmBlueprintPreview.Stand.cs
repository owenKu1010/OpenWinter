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

    static Dictionary<string, StandIn> LoadStandIns()
    {
        var map = new Dictionary<string, StandIn>(StringComparer.OrdinalIgnoreCase);
        var roots = new[] { System.IO.Path.GetDirectoryName(OS.GetExecutablePath()), ProjectSettings.GlobalizePath("res://") + "/.." };
        var file = roots.Where(r => !string.IsNullOrEmpty(r)).Select(r => System.IO.Path.Combine(r!, "localization", "item_models.tsv")).FirstOrDefault(System.IO.File.Exists);
        if (file == null) return map;
        foreach (var line in System.IO.File.ReadLines(file).Skip(1))
        {
            var f = line.Split('\t');
            if (f.Length >= 4 && f[0].Length > 0 && f[1].Length > 0) map[f[0].Trim()] = new StandIn(f[1].Trim(), f[3].Trim());
        }
        return map;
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

    /// <summary>An item on the stand, by the order above; true when something is shown (always, unless the content lacks even the bag).</summary>
    public bool ShowItem(string resref)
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
        return ShowModelName(Bag, "bag");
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
