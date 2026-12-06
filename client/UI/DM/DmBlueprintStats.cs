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
        sb.AppendLine(Line("陣營傾向", Alignment((int)u.GetInt("LawfulChaotic", 50), (int)u.GetInt("GoodEvil", 50))));
        int hp = (int)u.GetInt("MaxHitPoints", u.GetInt("HitPoints"));
        int str = (int)u.GetInt("Str"), dex = (int)u.GetInt("Dex");
        int strMod = AbilityMod(str), dexMod = AbilityMod(dex);
        var equip = u.GetList("Equip_ItemList");
        int ac = 10 + dexMod + (int)u.GetInt("NaturalAC") + ArmorAc(c, equip);
        sb.AppendLine(Line("生命", hp) + "    " + Line("護甲等級（約）", ac) + "    " + Line("自然護甲", u.GetInt("NaturalAC")));
        sb.AppendLine(Line("挑戰等級", u.GetFloat("ChallengeRating").ToString("0.##")));
        int bab = u.GetList("ClassList").Sum(e => BaseAttack(c, (int)e.GetInt("Class"), (int)e.GetInt("ClassLevel")));
        sb.AppendLine(Line("基本攻擊", Signed(bab)) + "    " + Line("近戰攻擊", Signed(bab + strMod)) + "    " + Line("遠程攻擊", Signed(bab + dexMod)));
        sb.AppendLine(Line("武器", Weapons(c, equip, strMod)));
        sb.AppendLine($"{UiLanguage.T("力")} {Mod(str)}  {UiLanguage.T("敏")} {Mod(dex)}  {UiLanguage.T("體")} {Mod((int)u.GetInt("Con"))}");
        sb.AppendLine($"{UiLanguage.T("智")} {Mod((int)u.GetInt("Int"))}  {UiLanguage.T("感")} {Mod((int)u.GetInt("Wis"))}  {UiLanguage.T("魅")} {Mod((int)u.GetInt("Cha"))}");
        sb.AppendLine(Line("豁免加值", $"{u.GetInt("fortbonus")}／{u.GetInt("refbonus")}／{u.GetInt("willbonus")}"));
        sb.Append(Line("專長數", u.GetList("FeatList").Count));
        int gear = equip.Count + u.GetList("ItemList").Count;
        if (gear > 0) sb.Append("    " + Line("攜帶物品", gear));
        var spells = Spells(c, u);
        if (spells.Length > 0) sb.Append(NL + spells);
        return sb.ToString().ReplaceLineEndings(NL);
    }

    static int AbilityMod(int score) => (int)Math.Floor((score - 10) / 2.0);

    static string Signed(int n) => n >= 0 ? "+" + n : n.ToString();

    /// <summary>3.5 九宮格：數值 ≥70 為守序／善良，≤30 為混亂／邪惡，其餘中立。</summary>
    static string Alignment(int lawChaos, int goodEvil)
    {
        string law = lawChaos >= 70 ? "守序" : lawChaos <= 30 ? "混亂" : "中立";
        string good = goodEvil >= 70 ? "善良" : goodEvil <= 30 ? "邪惡" : "中立";
        return law == "中立" && good == "中立" ? UiLanguage.T("絕對中立") : UiLanguage.T(law + good);
    }

    /// <summary>classes.2da AttackBonusTable（cls_atk_*）在該等級的 BAB。</summary>
    static int BaseAttack(ClientContent c, int cls, int level)
    {
        if (level <= 0) return 0;
        string table = c.Resources.TwoDA("classes").Get(cls, "AttackBonusTable");
        if (table.Length == 0 || table == "****") return 0;
        var t = c.Resources.TwoDA(table);
        return t.GetInt(Math.Min(level, t.RowCount) - 1, "BAB");
    }

    const int SlotChest = 0x2, SlotRight = 0x10, SlotLeft = 0x20;
    static readonly int[] CreatureWeaponSlots = [0x4000, 0x8000, 0x10000];

    /// <summary>身上盔甲（parts_chest ACBONUS，以軀幹件為準）與盾牌（baseitems BaseAC）；附魔加值不算，所以標「約」。</summary>
    static int ArmorAc(ClientContent c, List<GffStruct> equip)
    {
        int ac = 0;
        foreach (var e in equip)
        {
            int slot = (int)e.StructType;
            if (slot != SlotChest && slot != SlotLeft) continue;
            if (c.Resources.ReadGff(e.GetString("TemplateResRef"), ResType.Uti) is not { } item) continue;
            if (slot == SlotChest)
                ac += (int)Math.Round(c.Resources.TwoDA("parts_chest").GetFloat((int)item.GetInt("ArmorPart_Torso"), "ACBONUS"));
            else
                ac += c.Resources.TwoDA("baseitems").GetInt((int)item.GetInt("BaseItem"), "BaseAC");
        }
        return ac;
    }

    /// <summary>右手、左手（非盾）與生物武器（爪、咬）：名稱＋擲骰＋力量調整。</summary>
    static string Weapons(ClientContent c, List<GffStruct> equip, int strMod)
    {
        var list = new List<string>();
        var bases = c.Resources.TwoDA("baseitems");
        foreach (var e in equip)
        {
            int slot = (int)e.StructType;
            if (slot != SlotRight && slot != SlotLeft && !CreatureWeaponSlots.Contains(slot)) continue;
            if (c.Resources.ReadGff(e.GetString("TemplateResRef"), ResType.Uti) is not { } item) continue;
            int b = (int)item.GetInt("BaseItem");
            if (slot == SlotLeft && bases.GetInt(b, "BaseAC") > 0) continue; // 盾牌算在護甲
            int dice = bases.GetInt(b, "NumDice"), die = bases.GetInt(b, "DieToRoll");
            string name = item.GetLocString("LocalizedName").Resolve(c.Resources.Talk);
            if (name.Length == 0) name = NameOf(c, "baseitems", b);
            list.Add(dice > 0 && die > 0 ? $"{name} {dice}d{die}{(strMod != 0 ? Signed(strMod) : "")}" : name);
        }
        return list.Count > 0 ? string.Join("、", list) : UiLanguage.T("徒手");
    }

    /// <summary>會的法術（各職業 KnownList／MemorizedList）與法術能力（SpecAbilityList），列名稱、最多 8 個。</summary>
    static string Spells(ClientContent c, GffStruct u)
    {
        var ids = new List<int>();
        foreach (var cls in u.GetList("ClassList"))
            for (int level = 0; level <= 9; level++)
            {
                foreach (var s in cls.GetList("KnownList" + level)) ids.Add((int)s.GetInt("Spell"));
                foreach (var s in cls.GetList("MemorizedList" + level)) ids.Add((int)s.GetInt("Spell"));
            }
        var abilities = u.GetList("SpecAbilityList").Select(s => (int)s.GetInt("Spell")).ToList();
        var lines = new List<string>();
        if (ids.Count > 0) lines.Add(SpellLine(c, "法術", ids));
        if (abilities.Count > 0) lines.Add(SpellLine(c, "法術能力", abilities));
        return string.Join(NL, lines);
    }

    static string SpellLine(ClientContent c, string label, List<int> ids)
    {
        var names = ids.Distinct().Select(id => NameOf(c, "spells", id)).ToList();
        string text = string.Join("、", names.Take(8));
        if (names.Count > 8) text += UiLanguage.F("…另 {0} 項", names.Count - 8);
        return Line(label, text);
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
