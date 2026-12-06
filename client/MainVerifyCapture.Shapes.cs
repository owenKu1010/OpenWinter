using Godot;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --verify-shapes: the handbook's seventh and eighth batches. The real first page (its appearance card now opens the
    /// appearance workshop), then the other options (21), the wild shape slots (23) and a shapes list (24) drawn from sample
    /// choices as PRC8 sends them (prc_polymorph rows a 12-hit-dice character reaches), the list searched.
    /// </summary>
    async Task VerifyShapePages(string dir)
    {
        if (Spellbook != null) Spellbook.Visible = false;
        static Node? Find(Node n, Func<Node, bool> what) => what(n) ? n : n.GetChildren().Select(c => Find(c, what)).FirstOrDefault(x => x != null);
        if (Find(GetTree().Root, n => n is UI.Hud) is not { } hud) return;
        hud.GetNodeOrNull("PrcOptionsNotice")?.QueueFree();
        SendRulesInfo(classic: false);
        _session.Request("prc-options");
        await Wait(2.5);
        if (Find(GetTree().Root, n => n is UI.DialogPanel) is not UI.DialogPanel panel) return;
        await Shot(dir, "112_handbook_first");
        const int Back = -268435457;
        panel.PreviewStep(21, "可在此设置 PRC 法术与能力的各项选项：", ("野性变身", 1), ("元素变身", 2), ("龙形变身", 3), ("返回", Back));
        await Wait(1.2);
        await Shot(dir, "113_misc_options");
        panel.PreviewStep(23, "你与自然共鸣，忆起动物形态。", ("棕熊", 401), ("狼", 402), ("黑豹", 403), ("野猪", 404), ("獾", 405), ("返回", Back));
        await Wait(1.2);
        await Shot(dir, "114_wild_slots");
        var shapes = new List<(string, int)>();
        if (_session.Content is { } content)
        {
            var t = content.Resources.TwoDA("prc_polymorph");
            for (int row = 0; row < Math.Min(t.RowCount, 100); row++)
            {
                if (t.GetInt(row, "HD", 99) > 12) continue;
                int strref = t.GetInt(row, "Name", 0);
                string name = strref != 0 ? content.Resources.TlkString((uint)strref) : t.Get(row, "Label");
                if (name.Length > 0 && (Convert.ToInt32(t.Get(row, "Type") is { Length: > 0 } h ? h.Replace("0x", "") : "0", 16) & 1) != 0) shapes.Add((name, row));
            }
        }
        panel.PreviewStep(24, "为此形态指定变身？", [.. shapes, ("返回", Back)]);
        await Wait(1.2);
        GD.Print($"[verify] shapes: {shapes.Count} wild shapes listed");
        await Shot(dir, "115_shape_list");
        if (Find(panel, n => n.Name == "ShapeSearch") is LineEdit search && shapes.Count > 0)
        {
            string word = shapes[0].Item1.Length > 1 ? shapes[0].Item1[..1] : shapes[0].Item1;
            search.Text = word;
            search.EmitSignal(LineEdit.SignalName.TextChanged, word);
            await Wait(0.5);
            GD.Print($"[verify] shapes: searched '{word}'");
            await Shot(dir, "116_shape_search");
        }
    }
}
