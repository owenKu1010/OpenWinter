using System.Text.Json;
using Godot;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Game.Objects;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// 外观工坊接服务端（需求 459 第一批，J6，FORK_API 72）：开窗与换目标时送 look-open {target}，收通知 look——
/// targets（自己与自己的佣兵、同伴）放进目标选单，items 记下每个装备栏的物品 id 与模型类型（look-item 要 item id）。
/// 确定时 look-body 的部件写成 {BodyPart_*: 值}（CreatureFactory.BodyPartFields 的名字，与 Appearance.BodyParts 同顺序）、
/// 颜色写成 {skin, hair, tattoo1, tattoo2}；look-item 盔甲送 19 个盔甲部件，其余送模型部件。look-result 没成功就显示原因。
/// </summary>
public partial class LookWindow
{
    readonly Dictionary<int, (uint Id, int ModelType)> _items = new();
    bool _canEdit = true;
    Label? _result;

    static readonly string[] ColorNames = ["skin", "hair", "tattoo1", "tattoo2"];

    /// <summary>The server's "look" and "look-result" (true when it was one of them).</summary>
    bool OnLook(NotifyMessage m)
    {
        if (m.Kind is not ("look" or "look-result")) return false;
        using var d = JsonDocument.Parse(m.Json);
        var r = d.RootElement;
        if (m.Kind == "look-result")
        {
            bool ok = r.TryGetProperty("ok", out var o) && o.ValueKind == JsonValueKind.True;
            string reason = r.TryGetProperty("reason", out var re) && re.ValueKind == JsonValueKind.String ? re.GetString() ?? "" : "";
            string skipped = r.TryGetProperty("skipped", out var sk) && sk.ValueKind == JsonValueKind.Array ? string.Join("、", sk.EnumerateArray().Select(x => x.ToString())) : "";
            if (!ok) Say(UiLanguage.T(reason switch
            {
                "disabled" => "This game does not allow changing appearances.",
                "not-held" => "That item is no longer worn.",
                "no-target" => "That creature is no longer here.",
                _ => "The change was refused.",
            }), Palette.Hostile);
            else if (skipped.Length > 0) Say(UiLanguage.F("Changed; these did not fit and were left: {0}", skipped), Palette.Warning);
            return true;
        }
        uint target = r.TryGetProperty("target", out var t) && t.TryGetUInt32(out var tv) ? tv : 0;
        _canEdit = !(r.TryGetProperty("canEdit", out var ce) && ce.ValueKind == JsonValueKind.False);
        if (r.TryGetProperty("targets", out var ts) && ts.ValueKind == JsonValueKind.Array && ts.GetArrayLength() > _target.ItemCount)
        {
            _target.Clear();
            foreach (var e in ts.EnumerateArray())
            {
                uint id = e.GetProperty("id").GetUInt32();
                string name = e.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                _target.AddItem(id == Session.ControlledId ? UiLanguage.T("Yourself") + (name.Length > 0 ? $"（{name}）" : "") : name, (int)id);
            }
            int at = _target.GetItemIndex((int)target);
            if (at >= 0) _target.Select(at);
        }
        if (target != _subject) return true;
        _items.Clear();
        if (r.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array)
            foreach (var e in items.EnumerateArray())
                _items[e.GetProperty("slot").GetInt32()] = (e.GetProperty("id").GetUInt32(), e.TryGetProperty("modelType", out var mt) ? mt.GetInt32() : 0);
        if (!_canEdit) Say(UiLanguage.T("This game does not allow changing appearances."), Palette.Hostile);
        return true;
    }

    void Say(string text, Color color)
    {
        if (_result == null || !IsInstanceValid(_result)) return;
        _result.Text = text;
        _result.Modulate = color;
    }

    /// <summary>Sends what differs from the original: the body by field names, each worn item by its id.</summary>
    void SendChanges()
    {
        var a = _look;
        if (!Same(a, _original, gear: false))
        {
            var parts = new Dictionary<string, int>();
            for (int i = 1; i < a.BodyParts.Length && i < CreatureFactory.BodyPartFields.Length; i++)
                if (i >= _original.BodyParts.Length || a.BodyParts[i] != _original.BodyParts[i]) parts[CreatureFactory.BodyPartFields[i]] = a.BodyParts[i];
            var colors = new Dictionary<string, int>();
            for (int i = 0; i < a.Colors.Length && i < ColorNames.Length; i++)
                if (i >= _original.Colors.Length || a.Colors[i] != _original.Colors[i]) colors[ColorNames[i]] = a.Colors[i];
            Session.Request("look-body", new
            {
                target = _subject,
                head = a.BodyParts.Length > 0 && (_original.BodyParts.Length == 0 || a.BodyParts[0] != _original.BodyParts[0]) ? (int?)a.BodyParts[0] : null,
                pheno = a.Phenotype != _original.Phenotype ? (int?)a.Phenotype : null,
                wings = a.Wings != _original.Wings ? (int?)a.Wings : null,
                tail = a.Tail != _original.Tail ? (int?)a.Tail : null,
                scale = Math.Abs(a.Scale - _original.Scale) > 0.001f ? (float?)a.Scale : null,
                parts = parts.Count > 0 ? parts : null,
                colors = colors.Count > 0 ? colors : null,
            });
        }
        for (int i = 0; i < a.Equipment.Count && i < _original.Equipment.Count; i++)
        {
            var (now, was) = (a.Equipment[i], _original.Equipment[i]);
            if (now.ModelParts.SequenceEqual(was.ModelParts) && now.Colors.SequenceEqual(was.Colors) && now.ArmorParts.SequenceEqual(was.ArmorParts)) continue;
            if (!_items.TryGetValue(now.Slot, out var item)) { Say(UiLanguage.T("The server has not said which item that is: open the workshop again."), Palette.Hostile); continue; }
            if (item.ModelType == 3)
            {
                // The client's armour parts and colours are in ItemFactory's order; the server's in ITEM_APPR_* order: by name.
                var parts = OpenWinter.Game.Inventory.InventorySystem.ArmorModelFields
                    .Select(f => Array.IndexOf(ItemFactory.ArmorPartFields, f) is var at and >= 0 && at < now.ArmorParts.Length ? now.ArmorParts[at] : -1).ToArray();
                var colors = OpenWinter.Game.Inventory.InventorySystem.ArmorColorFields
                    .Select(f => Array.IndexOf(ItemFactory.ColorFields, f) is var at and >= 0 && at < now.Colors.Length ? now.Colors[at] : -1).ToArray();
                Session.Request("look-item", new { target = _subject, item = item.Id, parts, colors });
            }
            else Session.Request("look-item", new { target = _subject, item = item.Id, parts = now.ModelParts.Select(p => (int)p).ToArray() });
        }
    }
}
