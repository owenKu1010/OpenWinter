using System.Globalization;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 597 item 17 (XPH Minor, Major and True Creation, CPsi Fabricate / Greater Fabricate): conjuring an object of a given size and stuff. Both rule sets.
/// <see cref="Make"/> (OW_CreateCreation) puts the item on the ground a pace before the maker, not in the pack, lasting a while (ForkTempItems: gone when time is up), after four checks, which give a code:
/// <see cref="NoBlueprint"/> -1 (there is no such item), <see cref="TooBig"/> -2 (its volume, <see cref="ForkVolume.Of"/>, above the cubic feet allowed; an item whose volume is unknown counts as 1),
/// <see cref="WrongStuff"/> -3 (its material is not among those the power can make), <see cref="NoRaw"/> -4 (a raw item was required, or given, and it is not of the stuff the object is made from or is not carried by the maker).
/// The item's material comes from fork_creation.2da (Type: Resref, Base or Material; Key: the resref, baseitems row or fork_material label; Stuff: VEGETABLE, MINERAL, PRECIOUS or others, ";" between;
/// a row of Type Material goes by the item's material, ForkMaterial), the first row that fits; no row: no stuff. The mask sent is a sum of <see cref="Vegetable"/> 1, <see cref="Mineral"/> 2, <see cref="Precious"/> 4 and 8, 16, 32 for
/// materials of your own named OTHER1–3 in the table. A raw item (a carried item of the stuff) is used up when given: the object takes its place (one of a stack). With masterwork the item gets the masterwork quality
/// (a weapon, armour or shield: the property of iprp_qualcost); without it, what the blueprint has stays.
/// </summary>
public static class ForkCreation
{
    public const string Table = "fork_creation";
    public const int Vegetable = 1, Mineral = 2, Precious = 4, Other1 = 8, Other2 = 16, Other3 = 32;
    public const int NoBlueprint = -1, TooBig = -2, WrongStuff = -3, NoRaw = -4;
    const int PropQuality = 86;

    static int Bit(string name) => name.Trim().ToUpperInvariant() switch
    {
        "VEGETABLE" => Vegetable, "MINERAL" => Mineral, "PRECIOUS" => Precious, "OTHER1" => Other1, "OTHER2" => Other2, "OTHER3" => Other3, _ => 0,
    };

    /// <summary>What the item is made of (a mask of the stuff; 0 when no row says).</summary>
    public static int Stuff(World w, Item item)
    {
        var t = w.Resources.TwoDA(Table);
        int mask = 0;
        string material = ForkMaterial.Row(w, item) is var row && row >= 0 && ForkMaterial.Sheet(w) is { } sheet ? sheet.Get(row, "Label").Trim() : "";
        for (int r = 0; r < t.RowCount; r++)
        {
            string key = t.Get(r, "Key").Trim();
            bool fits = t.Get(r, "Type").Trim().ToUpperInvariant() switch
            {
                "RESREF" => string.Equals(key, item.ResRef, StringComparison.OrdinalIgnoreCase),
                "BASE" => int.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out int b) && b == item.BaseItem,
                "MATERIAL" => material.Length > 0 && string.Equals(key, material, StringComparison.OrdinalIgnoreCase),
                _ => false,
            };
            if (!fits) continue;
            foreach (var part in t.Get(r, "Stuff").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) mask |= Bit(part);
            if (mask != 0) return mask;
        }
        return mask;
    }

    static int Masterwork(World w)
    {
        var t = w.Resources.TwoDA("iprp_qualcost");
        for (int r = 0; r < t.RowCount; r++)
            if (t.Get(r, "Label").Contains("masterwork", StringComparison.OrdinalIgnoreCase)) return r;
        return -1;
    }

    /// <summary>The item, or a negative code (see the class comment).</summary>
    public static (Item? Item, int Code) Make(World w, Creature maker, string resref, float duration, int maxCuft, int stuffMask, Item? raw, bool masterwork)
    {
        if (maker.Area is not { } area) return (null, NoBlueprint);
        var inv = w.System<InventorySystem>();
        // The blueprint is made first, off in the area, so that its real volume and stuff can be looked at before it is kept.
        var made = ObjectFunctionsSpawn(w, resref, area, maker);
        if (made == null) return (null, NoBlueprint);
        int cuft = ForkVolume.Of(w, made);
        if (cuft < 0) cuft = 1;
        int stuff = Stuff(w, made);
        int code = cuft > maxCuft ? TooBig : stuffMask != 0 && (stuff & stuffMask) == 0 ? WrongStuff : 0;
        if (code == 0 && raw != null && (raw.IsDestroyed || w.Inventory.Owner(raw) != maker || (Stuff(w, raw) & (stuff == 0 ? stuffMask : stuff)) == 0)) code = NoRaw;
        if (code != 0) { inv.DestroyItem(made); return (null, code); }
        if (raw != null)
        {
            if (raw.StackSize > 1 && inv.Split(raw, 1) is { } one) inv.DestroyItem(one);
            else inv.DestroyItem(raw);
        }
        if (masterwork && Masterwork(w) is >= 0 and var q && !OccultSlayerRulesHas(w, made))
            made.Properties.Add(new ItemProperty { Type = PropQuality, CostTableValue = q, DurationType = ItemRules.DurationPermanent });
        ForkTempItems.MakeTemporary(w, made, duration);
        w.MarkChanged(made);
        return (made, 0);
    }

    static bool OccultSlayerRulesHas(World w, Item item) => Combat.OccultSlayerRules.IsMasterwork(w, item);

    static Item? ObjectFunctionsSpawn(World w, string resref, Areas.Area area, Creature maker)
    {
        var ahead = maker.Position + new System.Numerics.Vector3(MathF.Cos(maker.Facing), MathF.Sin(maker.Facing), 0f) * 1.5f;
        return Scripting.Functions.ObjectFunctions.Spawn(w, 2, resref, area, ahead, maker.Facing) as Item;
    }

    /// <summary>CreateCreation (push the maker, the resref, the duration in seconds, the cubic feet allowed, the stuff mask, the raw item or OBJECT_INVALID, masterwork; pops OW_YES, then the item (OBJECT_INVALID when refused), then the code: 0 or a negative one).</summary>
    [NwnxFunc("OpenWinter", "CreateCreation")]
    static void Call(NwnxCall n)
    {
        bool masterwork = n.PopInt() != 0;
        var raw = n.PopObject<Item>();
        int mask = n.PopInt(), cuft = n.PopInt();
        float duration = n.PopFloat();
        string resref = n.PopString();
        var (item, code) = n.PopObject<Creature>() is { } maker ? Make(n.World, maker, resref, duration, cuft, mask, raw, masterwork) : (null, NoBlueprint);
        n.Push(code);
        n.Push(NwnxValue.Object(item?.Id ?? GameObject.InvalidId));
        n.Push(1);
    }
}
