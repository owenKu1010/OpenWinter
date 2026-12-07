using System.Text.Json;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Society;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 459 (C): the appearance workshop, server side. What a player may re-dress (themselves and their henchmen and
/// companions), what an equipped or carried item looks like as plain numbers, and the changes that put a new look on the
/// same item (identity, properties, stack and slot untouched) or on the creature. Everything is written into the item or
/// creature itself, as CCOH did; the first change keeps the look the thing had, so the client can offer "back to original".
/// </summary>
public static class ForkLook
{
    /// <summary>Module int: 1 turns the workshop off (a multiplayer server that wants nobody re-dressed). Dungeon masters ignore it.</summary>
    public const string OffLocal = "OW_LOOK_OFF";
    /// <summary>String local on an item or creature: the look it had before the first change, as JSON.</summary>
    public const string OrigLocal = "OW_LOOK_ORIG";
    /// <summary>String local: the description before the first change.</summary>
    public const string DescOrigLocal = "OW_LOOK_DESC_ORIG";

    /// <summary>Visual transform channel for uniform scale.</summary>
    public const int ScaleTransform = 10;

    public static bool Allowed(World w, Creature player) =>
        w.Module.Locals.Ints.GetValueOrDefault(OffLocal) == 0 || player.Player?.IsDM == true || player.IsDMAvatar;

    /// <summary>The player and the henchmen and companions the player may re-dress.</summary>
    public static List<Creature> Targets(World w, Creature player)
    {
        var list = new List<Creature> { player };
        foreach (var a in AssociateService.AllAssociates(w, player))
            if (a.AssociateType is AssociateService.Henchman or AssociateService.AnimalCompanion && !a.IsDestroyed) list.Add(a);
        return list;
    }

    public static Creature? Target(World w, Creature player, uint id) => id == player.Id ? player : Targets(w, player).FirstOrDefault(c => c.Id == id);

    // ---------------------------------------------------------------- items

    /// <summary>An item's look: model parts, colours and (armour only) per-part colours; 255 in a per-part colour means "not set".</summary>
    public sealed class ItemLook
    {
        public int[] Parts { get; set; } = [];
        public int[] Colors { get; set; } = [];
        public int[] PartColors { get; set; } = [];
    }

    public static ItemLook Snapshot(World w, Item item)
    {
        var inv = w.Inventory; inv.EnsureLoaded();
        int mt = w.Resources.TwoDA("baseitems").GetInt(item.BaseItem, "ModelType", 0);
        var look = new ItemLook();
        switch (mt)
        {
            case 1: look.Parts = [inv.GetAppearance(item, InventorySystem.ApprArmorModel, 0)]; break;
            case 2:
                look.Parts = Enumerable.Range(0, 3).Select(i => inv.GetAppearance(item, InventorySystem.ApprWeaponModel, i)).ToArray();
                look.Colors = Enumerable.Range(0, 3).Select(i => inv.GetAppearance(item, InventorySystem.ApprWeaponColor, i)).ToArray();
                break;
            case 3:
                look.Parts = Enumerable.Range(0, InventorySystem.ArmorModelFields.Length).Select(i => inv.GetAppearance(item, InventorySystem.ApprArmorModel, i)).ToArray();
                look.Colors = Enumerable.Range(0, 6).Select(i => inv.GetAppearance(item, InventorySystem.ApprArmorColor, i)).ToArray();
                look.PartColors = Enumerable.Range(0, InventorySystem.ArmorModelFields.Length * 6).Select(i => inv.GetAppearance(item, InventorySystem.ApprArmorColor, 6 + i)).ToArray();
                break;
            default: look.Parts = [inv.GetAppearance(item, InventorySystem.ApprSimpleModel, 0)]; break;
        }
        return look;
    }

    static List<(int Type, int Index, int Value)> Ops(int modelType, ItemLook look)
    {
        var ops = new List<(int, int, int)>();
        for (int i = 0; i < look.Parts.Length; i++)
            ops.Add(modelType switch
            {
                1 or 3 => (InventorySystem.ApprArmorModel, i, look.Parts[i]),
                2 => (InventorySystem.ApprWeaponModel, i, look.Parts[i]),
                _ => (InventorySystem.ApprSimpleModel, 0, look.Parts[i]),
            });
        for (int i = 0; i < look.Colors.Length; i++)
            ops.Add(modelType == 2 ? (InventorySystem.ApprWeaponColor, i, look.Colors[i]) : (InventorySystem.ApprArmorColor, i, look.Colors[i]));
        for (int i = 0; i < look.PartColors.Length; i++) ops.Add((InventorySystem.ApprArmorColor, 6 + i, look.PartColors[i]));
        return ops;
    }

    public static string Describe(World w, Item item) => JsonSerializer.Serialize(Snapshot(w, item));

    /// <summary>The look the item had before the first change (its present look when never changed).</summary>
    public static ItemLook Original(World w, Item item) =>
        item.Locals.Strings.TryGetValue(OrigLocal, out var s) && s.Length > 0 ? JsonSerializer.Deserialize<ItemLook>(s) ?? Snapshot(w, item) : Snapshot(w, item);

    /// <summary>
    /// Puts a new look on an item the target holds. Only the entries the request carries change (a null array keeps all of
    /// it; a -1 entry keeps that one). Returns "" on success or the reason word; nothing changes on failure.
    /// </summary>
    public static string ApplyItem(World w, Creature player, Creature target, Item item, int[]? parts, int[]? colors, int[]? partColors)
    {
        if (!Allowed(w, player)) return "disabled";
        if (w.Inventory.Owner(item) != target) return "not-held";
        var inv = w.Inventory; inv.EnsureLoaded();
        int mt = w.Resources.TwoDA("baseitems").GetInt(item.BaseItem, "ModelType", 0);
        var before = Snapshot(w, item);
        var want = new ItemLook
        {
            Parts = Merge(before.Parts, parts), Colors = Merge(before.Colors, colors), PartColors = Merge(before.PartColors, partColors),
        };
        var applied = new List<(int Type, int Index, int Value)>();
        var old = Ops(mt, before);
        var wantOps = Ops(mt, want);
        for (int i = 0; i < wantOps.Count; i++)
        {
            if (wantOps[i] == old[i]) continue;
            if (!inv.SetAppearance(item, wantOps[i].Type, wantOps[i].Index, wantOps[i].Value))
            {
                foreach (var (t, ix, _) in applied) inv.SetAppearance(item, t, ix, old.First(o => o.Type == t && o.Index == ix).Value, anyColour: true);
                return "refused";
            }
            applied.Add(wantOps[i]);
        }
        if (applied.Count == 0) return "";
        if (!item.Locals.Strings.ContainsKey(OrigLocal)) item.Locals.Strings[OrigLocal] = JsonSerializer.Serialize(before);
        w.MarkChanged(item);
        if (item.Possessor == target.Id) w.MarkChanged(target);
        return "";
    }

    static int[] Merge(int[] old, int[]? incoming)
    {
        if (incoming == null) return old;
        var r = (int[])old.Clone();
        for (int i = 0; i < r.Length && i < incoming.Length; i++) if (incoming[i] >= 0) r[i] = incoming[i];
        return r;
    }

    // ---------------------------------------------------------------- creatures

    public static readonly string[] ColorNames = ["skin", "hair", "tattoo1", "tattoo2"];

    public static string ModelType(World w, Creature c) => w.Resources.TwoDA("appearance").Get(c.AppearanceType, "MODELTYPE").ToUpperInvariant();

    public static int Footstep(World w, Creature c) =>
        c.FootstepOverride >= 0 ? c.FootstepOverride : w.Resources.TwoDA("appearance").GetInt(c.AppearanceType, "FOOTSTEPTYPE", -1);

    public static float Scale(Creature c) =>
        c.VisualTransforms?.TryGetValue((0, ScaleTransform), out var vt) == true ? vt.To : 1f;

    public static Dictionary<string, object> BodyOf(World w, Creature c)
    {
        CreatureRules.EnsureInit(w, c);
        var parts = new Dictionary<string, int>();
        for (int i = 1; i < CreatureFactory.BodyPartFields.Length; i++) parts[CreatureFactory.BodyPartFields[i]] = c.BodyParts[i];
        var colors = new Dictionary<string, int>();
        for (int i = 0; i < ColorNames.Length; i++) colors[ColorNames[i]] = c.Colors[i];
        return new Dictionary<string, object>
        {
            ["appearance"] = c.AppearanceType, ["modelType"] = ModelType(w, c), ["gender"] = (int)c.Gender, ["head"] = (int)c.BodyParts[0],
            ["tail"] = c.Tail, ["wings"] = c.Wings, ["pheno"] = (int)c.Phenotype, ["portrait"] = c.Portrait, ["portraitId"] = c.PortraitId,
            ["parts"] = parts, ["colors"] = colors, ["scale"] = Scale(c), ["footstep"] = Footstep(w, c), ["soundset"] = c.SoundSet,
        };
    }

    /// <summary>The look the creature had before the first change, as the same JSON the body answers (its present one when never changed).</summary>
    public static JsonElement OriginalBody(World w, Creature c) =>
        JsonSerializer.SerializeToElement(c.Locals.Strings.TryGetValue(OrigLocal, out var s) && s.Length > 0
            ? JsonSerializer.Deserialize<JsonElement>(s) : JsonSerializer.SerializeToElement(BodyOf(w, c)));

    /// <summary>
    /// Changes the creature's look from the fields the request carries. Fields that do not fit (a tail on a model with
    /// none, parts on a creature that is not part-based) are skipped and named in the answer; returns the skipped names
    /// joined by commas ("" when everything applied).
    /// </summary>
    public static string ApplyBody(World w, Creature player, Creature target, JsonElement data)
    {
        if (!Allowed(w, player)) return "disabled";
        CreatureRules.EnsureInit(w, target);
        if (!target.Locals.Strings.ContainsKey(OrigLocal)) target.Locals.Strings[OrigLocal] = JsonSerializer.Serialize(BodyOf(w, target));
        var skipped = new List<string>();
        bool Has(string n, out JsonElement e) => data.TryGetProperty(n, out e) && e.ValueKind != JsonValueKind.Null;
        if (Has("appearance", out var ap) && ap.TryGetInt32(out int a))
        {
            if (a < 0 || w.Resources.TwoDA("appearance").GetInt(a, "RACE", -1) == -1 && w.Resources.TwoDA("appearance").Get(a, "LABEL").Length == 0) skipped.Add("appearance");
            else { target.AppearanceType = a; target.Size = CreatureRules.AppearanceSize(w, a) + target.SizeShift; }
        }
        string mt = ModelType(w, target);
        if (Has("gender", out var g) && g.TryGetInt32(out int gv)) { if (gv is >= 0 and <= 4) target.Gender = (byte)gv; else skipped.Add("gender"); }
        if (Has("pheno", out var ph) && ph.TryGetInt32(out int pv)) { if (mt == "P" && pv is >= 0 and < 256) target.Phenotype = (byte)pv; else skipped.Add("pheno"); }
        if (Has("head", out var hd) && hd.TryGetInt32(out int hv)) { if (mt == "P" && hv is >= 0 and <= ushort.MaxValue) target.BodyParts[0] = (ushort)hv; else skipped.Add("head"); }
        if (Has("tail", out var tl) && tl.TryGetInt32(out int tv)) { if (mt is "P" or "T" && tv >= 0) target.Tail = tv; else skipped.Add("tail"); }
        if (Has("wings", out var wg) && wg.TryGetInt32(out int wv)) { if (mt is "P" or "W" && wv >= 0) target.Wings = wv; else skipped.Add("wings"); }
        if (Has("parts", out var pt) && pt.ValueKind == JsonValueKind.Object)
            foreach (var p in pt.EnumerateObject())
            {
                int ix = Array.IndexOf(CreatureFactory.BodyPartFields, p.Name);
                if (ix > 0 && mt == "P" && p.Value.TryGetInt32(out int v) && v is >= 0 and <= ushort.MaxValue) target.BodyParts[ix] = (ushort)v;
                else skipped.Add("parts." + p.Name);
            }
        if (Has("colors", out var co) && co.ValueKind == JsonValueKind.Object)
            foreach (var p in co.EnumerateObject())
            {
                int ix = Array.IndexOf(ColorNames, p.Name);
                if (ix >= 0 && p.Value.TryGetInt32(out int v) && v is >= 0 and <= 255) target.Colors[ix] = (byte)v;
                else skipped.Add("colors." + p.Name);
            }
        if (Has("portraitId", out var pi) && pi.TryGetInt32(out int pid))
        {
            var baseRef = w.Resources.TwoDA("portraits").Get(pid, "BaseResRef");
            if (baseRef.Length == 0) skipped.Add("portraitId"); else { target.PortraitId = pid; target.Portrait = "po_" + baseRef; }
        }
        if (Has("portrait", out var pr) && pr.ValueKind == JsonValueKind.String) { target.Portrait = pr.GetString() ?? ""; target.PortraitId = 65535; }
        if (Has("footstep", out var fs) && fs.TryGetInt32(out int fv)) target.FootstepOverride = fv == 65535 || fv < 0 ? -1 : fv;
        if (Has("soundset", out var ss) && ss.TryGetInt32(out int sv)) { if (sv >= 0) target.SoundSet = sv; else skipped.Add("soundset"); }
        if (Has("scale", out var sc) && sc.TryGetSingle(out float sf)) { if (sf is > 0.05f and <= 20f) SetTransform(w, target, ScaleTransform, sf); else skipped.Add("scale"); }
        w.MarkChanged(target);
        return string.Join(",", skipped);
    }

    /// <summary>A visual transform value on an object, as SetObjectVisualTransform with no lerp; returns the old value.</summary>
    public static float SetTransform(World w, GameObject o, int transform, float value, int scope = 0)
    {
        o.VisualTransforms ??= new();
        var key = (scope, transform);
        float old = o.VisualTransforms.TryGetValue(key, out var prev) ? prev.ValueAt(w.Time) : VisualTransform.Default(transform);
        var vt = new VisualTransform { From = old, To = value, LerpType = 0, LerpDuration = 0, PauseWithGame = true, StartTime = w.Time };
        o.VisualTransforms[key] = vt;
        w.Output?.Notify("visual-transform", o, new
        {
            transform, scope, from = old, value = vt.To, lerp = 0, duration = 0f, pauseWithGame = true, behavior = 0, repeats = 0,
        });
        return old;
    }

    // ---------------------------------------------------------------- names

    /// <summary>Renames (and re-describes) an item the target holds, or the target itself. restore puts back what it had.</summary>
    public static string Rename(World w, Creature player, Creature target, Item? item, string? name, string? desc, bool restore)
    {
        if (!Allowed(w, player)) return "disabled";
        GameObject o = item ?? (GameObject)target;
        if (item != null && w.Inventory.Owner(item) != target) return "not-held";
        if (restore)
        {
            if (o.OriginalName != null) o.Name = o.OriginalName;
            if (o.Locals.Strings.TryGetValue(DescOrigLocal, out var d)) { o.Description = d; o.Locals.Strings.Remove(DescOrigLocal); }
        }
        else
        {
            if (name != null && name.Length > 0) { o.OriginalName ??= o.Name; o.Name = new LocString(name); }
            if (desc != null)
            {
                if (!o.Locals.Strings.ContainsKey(DescOrigLocal)) o.Locals.Strings[DescOrigLocal] = o.Description;
                o.Description = desc;
            }
        }
        w.MarkChanged(o);
        return "";
    }
}
