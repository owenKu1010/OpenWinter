using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Familiar tables: NWN's classic hen_familiar vs PRC's PnP 3.5 prc_familiar.
/// The row ids are table-local; the creature stores which table it came from in the
/// "PnpFamiliar" local so a later toggle does not turn a bat into a panther.
/// </summary>
public static class FamiliarTables
{
    public const string Classic = "hen_familiar";
    public const string Pnp = "prc_familiar";
    public const string PnpLocal = "PnpFamiliar";

    public static bool PnpAvailable(World w) => w.Resources.TwoDA(Pnp).RowCount > 0;

    /// <summary>The table to use for a new pick: PnP only when asked for and the module has it.</summary>
    public static string Resolve(World w, bool pnp) => pnp && PnpAvailable(w) ? Pnp : Classic;

    /// <summary>Whether this creature was created with the PnP table (and that table still exists).</summary>
    public static bool IsPnp(World w, Creature c) =>
        c.Locals.Ints.GetValueOrDefault(PnpLocal) != 0 && PnpAvailable(w);

    public static string For(World w, Creature c) => IsPnp(w, c) ? Pnp : Classic;

    /// <summary>A row with a blueprint; rows 9-10 of PRC's table (lizard, toad) have none.</summary>
    public static bool Valid(World w, bool pnp, int row)
    {
        var t = w.Resources.TwoDA(Resolve(w, pnp));
        return row >= 0 && row < t.RowCount && t.Get(row, "BASERESREF").Length > 0;
    }

    /// <summary>First usable row (0 for the classic table, 1 for PRC's; its row 0 is blank).</summary>
    public static int Default(World w, bool pnp)
    {
        var t = w.Resources.TwoDA(Resolve(w, pnp));
        for (int r = 0; r < t.RowCount; r++) if (t.Get(r, "BASERESREF").Length > 0) return r;
        return 0;
    }

    public static string BaseResRef(World w, bool pnp, int row)
    {
        var t = w.Resources.TwoDA(Resolve(w, pnp));
        return row >= 0 && row < t.RowCount ? t.Get(row, "BASERESREF").ToLowerInvariant() : "";
    }

    /// <summary>
    /// 一只 PnP 魔宠给主人的加成（<c>prc_familiar.2da</c> 的 <c>BONUS / PARAM1 / PARAM2</c>）：
    /// <c>sk</c> 技能（PARAM1 = skills.2da 行）、<c>sv</c> 豁免（1 强韧 / 2 反射 / 3 意志）、<c>hp</c> 生命值（PARAM1 = 点数）。
    /// 经典 <c>hen_familiar</c> 没有这一列 → null。
    /// </summary>
    public static (string Kind, int Param, int Amount)? MasterBonus(World w, int row)
    {
        var t = w.Resources.TwoDA(Pnp);
        if (row < 0 || row >= t.RowCount || !t.Columns.Contains("BONUS")) return null;
        string kind = t.Get(row, "BONUS").ToLowerInvariant();
        if (kind.Length == 0) return null;
        int p1 = t.GetInt(row, "PARAM1", 0), p2 = t.GetInt(row, "PARAM2", 0);
        return kind switch
        {
            "sk" => ("sk", p1, p2),
            "sv" => ("sv", p1, p2),
            "hp" => ("hp", p1, p1),
            _ => null,
        };
    }

    /// <summary>
    /// 这个主人**此刻**应当拿到的魔宠加成：只有 PnP 魔宠、而且它真在场（召唤出来还没死）时才算。
    /// 引擎不走 PRC 的 effect 路线（那套要生命期管理），改成在豁免 / 技能 / 生命值的计算里现算。
    /// 只看玩家角色（NPC 没有魔宠），免得每次豁免都扫全场。
    /// </summary>
    public static (string Kind, int Param, int Amount)? ActiveMasterBonus(World w, Creature c)
    {
        if (!c.IsPC || !IsPnp(w, c)) return null;
        bool present = false;
        foreach (var x in w.AllObjects.OfType<Creature>())
            if (x.Master == c.Id && x.AssociateType == NwRules.AssociateFamiliar && !x.IsDestroyed) { present = true; break; }
        return present ? MasterBonus(w, c.FamiliarType) : null;
    }
}
