using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Client.Views;

namespace OpenWinter.Client.UI.DM;

/// <summary>
/// 藍圖的數值摘要（生命、護甲、屬性、職業、物品價值與屬性…）：直接讀藍圖檔（UTC／UTI／UTP）與 2DA，
/// 不經服務端，城主在調色盤裡選到就能看到，放下去之前就知道這是什麼東西。
/// </summary>
static class DmBlueprintStats
{
    static readonly Dictionary<string, string> Cache = new();

    public static string Describe(ClientContent content, string kind, string resref)
    {
        string key = kind + "|" + resref;
        if (Cache.TryGetValue(key, out var hit)) return hit;
        string text;
        try
        {
            text = kind switch
            {
                "creature" => Creature(content, resref),
                "item" => Item(content, resref),
                "placeable" => Placeable(content, resref),
                _ => "",
            };
        }
        catch (Exception e)
        {
            Godot.GD.PushWarning($"[dm] blueprint stats {key}: {e.Message}");
            text = "";
        }
        if (Cache.Count >= 96) Cache.Clear();
        Cache[key] = text;
        return text;
    }

    static string Line(string label, object value) => UiLanguage.T(label) + "：" + value;

    /// <summary>2DA 的名稱欄（TLK 字串編號），沒有就退回 Label 欄。</summary>
    static string NameOf(ClientContent c, string table, int row, string column = "Name")
    {
        var t = c.Resources.TwoDA(table);
        if (row < 0 || row >= t.RowCount) return "#" + row;
        if (int.TryParse(t.Get(row, column), out int strref) && strref > 0
            && c.Resources.TlkString((uint)strref) is { Length: > 0 } s) return s;
        string label = t.Get(row, "Label");
        return label.Length > 0 ? label : "#" + row;
    }

    static string Mod(int score) => $"{score}（{(int)Math.Floor((score - 10) / 2.0):+#;-#;0}）";

    static string Creature(ClientContent c, string resref)
    {
        if (c.Resources.ReadGff(resref, ResType.Utc) is not { } u) return "";
        var sb = new StringBuilder();
        int race = (int)u.GetInt("Race");
        string classes = string.Join(" / ", u.GetList("ClassList")
            .Select(e => $"{NameOf(c, "classes", (int)e.GetInt("Class"))} {e.GetInt("ClassLevel")}"));
        sb.AppendLine(Line("種族", NameOf(c, "racialtypes", race)));
        if (classes.Length > 0) sb.AppendLine(Line("職業", classes));
        int hp = (int)u.GetInt("MaxHitPoints", u.GetInt("HitPoints"));
        sb.AppendLine(Line("生命", hp) + "    " + Line("自然護甲", u.GetInt("NaturalAC")));
        sb.AppendLine(Line("挑戰等級", u.GetFloat("ChallengeRating").ToString("0.##")));
        sb.AppendLine($"{UiLanguage.T("力")} {Mod((int)u.GetInt("Str"))}  {UiLanguage.T("敏")} {Mod((int)u.GetInt("Dex"))}  {UiLanguage.T("體")} {Mod((int)u.GetInt("Con"))}");
        sb.AppendLine($"{UiLanguage.T("智")} {Mod((int)u.GetInt("Int"))}  {UiLanguage.T("感")} {Mod((int)u.GetInt("Wis"))}  {UiLanguage.T("魅")} {Mod((int)u.GetInt("Cha"))}");
        sb.AppendLine(Line("豁免加值", $"{u.GetInt("fortbonus")}／{u.GetInt("refbonus")}／{u.GetInt("willbonus")}"));
        sb.Append(Line("專長數", u.GetList("FeatList").Count) + "    " + Line("法術能力", u.GetList("SpecAbilityList").Count));
        int gear = u.GetList("Equip_ItemList").Count + u.GetList("ItemList").Count;
        if (gear > 0) sb.Append("    " + Line("攜帶物品", gear));
        return sb.ToString().ReplaceLineEndings("\n");
    }

    const string NL = "\n";

    /// <summary>一條物品屬性：名稱＋子類型＋數值（itempropdef 的 SubTypeResRef 與 iprp_costtable 指到的表），像「增強加值 +2」「傷害加值 火 1d6」。</summary>
    static string Property(ClientContent c, GffStruct p)
    {
        int row = (int)p.GetInt("PropertyName");
        var def = c.Resources.TwoDA("itempropdef");
        string text = NameOf(c, "itempropdef", row);
        string subTable = def.Get(row, "SubTypeResRef");
        if (subTable.Length > 0 && subTable != "****")
        {
            int sub = (int)p.GetInt("Subtype");
            var t = c.Resources.TwoDA(subTable);
            if (sub >= 0 && sub < t.RowCount) text += " " + NameOf(c, subTable, sub);
        }
        string costIndex = def.Get(row, "CostTableResRef");
        if (int.TryParse(costIndex, out int ci) && ci > 0)
        {
            string costTable = c.Resources.TwoDA("iprp_costtable").Get(ci, "Name");
            int value = (int)p.GetInt("CostValue");
            if (costTable.Length > 0 && value > 0)
            {
                var t = c.Resources.TwoDA(costTable);
                if (value < t.RowCount) text += " " + NameOf(c, costTable, value);
            }
        }
        return text;
    }

    static string Item(ClientContent c, string resref)
    {
        if (c.Resources.ReadGff(resref, ResType.Uti) is not { } u) return "";
        var sb = new StringBuilder();
        sb.AppendLine(Line("基礎物品", NameOf(c, "baseitems", (int)u.GetInt("BaseItem"))));
        long cost = u.GetInt("Cost");
        sb.Append(Line("價值", cost > 0 ? cost : u.GetInt("AddCost")));
        if (u.GetInt("StackSize") > 1) sb.Append("    " + Line("堆疊", u.GetInt("StackSize")));
        if (u.GetInt("Charges") > 0) sb.Append("    " + Line("充能", u.GetInt("Charges")));
        sb.AppendLine();
        var flags = new List<string>();
        if (u.GetInt("Plot") != 0) flags.Add(UiLanguage.T("劇情物品"));
        if (u.GetInt("Cursed") != 0) flags.Add(UiLanguage.T("詛咒"));
        if (u.GetInt("Stolen") != 0) flags.Add(UiLanguage.T("贓物"));
        if (u.GetInt("Identified", 1) == 0) flags.Add(UiLanguage.T("未鑑定"));
        if (flags.Count > 0) sb.AppendLine(string.Join("、", flags));
        var props = u.GetList("PropertiesList").Select(p => Property(c, p)).Distinct().ToList();
        if (props.Count == 0) sb.Append(UiLanguage.T("沒有魔法屬性"));
        else
        {
            sb.Append(UiLanguage.T("屬性") + "：");
            foreach (var prop in props.Take(10)) sb.Append(NL + "  • " + prop);
            if (props.Count > 10) sb.Append(NL + "  " + UiLanguage.F("…另 {0} 項", props.Count - 10));
        }
        return sb.ToString().ReplaceLineEndings("\n");
    }

    static string Placeable(ClientContent c, string resref)
    {
        if (c.Resources.ReadGff(resref, ResType.Utp) is not { } u) return "";
        var sb = new StringBuilder();
        sb.AppendLine(Line("生命", u.GetInt("HP")) + "    " + Line("硬度", u.GetInt("Hardness")));
        sb.AppendLine(Line("豁免", $"{u.GetInt("Fort")}／{u.GetInt("Ref")}／{u.GetInt("Will")}"));
        var flags = new List<string>();
        if (u.GetInt("HasInventory") != 0) flags.Add(UiLanguage.T("有容器"));
        if (u.GetInt("Useable") != 0) flags.Add(UiLanguage.T("可使用"));
        if (u.GetInt("Locked") != 0) flags.Add(UiLanguage.F("上鎖（開鎖 DC {0}）", u.GetInt("OpenLockDC")));
        if (u.GetInt("TrapFlag") != 0) flags.Add(UiLanguage.T("有陷阱"));
        if (u.GetInt("Plot") != 0) flags.Add(UiLanguage.T("劇情物"));
        if (u.GetInt("Static") != 0) flags.Add(UiLanguage.T("靜態"));
        sb.Append(flags.Count > 0 ? string.Join("、", flags) : UiLanguage.T("一般可放置物"));
        return sb.ToString().ReplaceLineEndings("\n");
    }
}
