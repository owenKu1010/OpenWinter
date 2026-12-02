using System.Globalization;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 225: items that exist for a while (EPH Minor/Major/True Creation, Summon Armor). Both rule sets.
/// OW_CreateTempItem(target, resref, duration, stack, offBody) makes the item as CreateItemOnObject does and puts on it a
/// hidden temporary magical effect for the duration: when the effect goes (time up, dispelled, removed) the item is
/// destroyed, wherever it is. Stores won't buy it. With offBody (seconds) above 0 it also goes once it has been off its
/// holder's body that long (Summon Armor: taken off for 2 rounds); the script equips it (ActionEquipItem).
/// The effect's fourth string: <see cref="Mark"/>offBody.
/// </summary>
public static class ForkTempItems
{
    public const string Mark = "OW_TEMP_ITEM|";

    public static Item? Create(World w, GameObject target, string resref, float duration, int stack = 1, float offBody = 0f)
    {
        if (duration <= 0f) return null;
        var item = w.System<InventorySystem>().CreateOn(resref, target, Math.Max(1, stack), "");
        if (item == null || item.IsDestroyed) return null;
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k.Icon, SubType = k.Magical };
        e.Ints[0] = 0;   // no icon
        e.Strings[3] = Mark + Math.Max(0f, offBody).ToString(CultureInfo.InvariantCulture);
        w.System<EffectSystem>().Apply(e, k.Temporary, item, duration);
        if (offBody > 0f) WatchOffBody(w, item.Id, offBody);
        return item;
    }

    static float? OffBody(Effect e) =>
        e.Strings.Length > 3 && e.Strings[3] is { } s && s.StartsWith(Mark, StringComparison.Ordinal)
            ? float.TryParse(s.AsSpan(Mark.Length), NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : 0f
            : null;

    /// <summary>Whether the item is one of these (stores won't buy it).</summary>
    public static bool IsTemporary(Item item) => item.Effects.Count > 0 && item.Effects.Any(e => OffBody(e) != null);

    /// <summary>EffectSystem, as an effect goes: this one takes its item with it.</summary>
    public static void Removed(World w, Effect e, GameObject target)
    {
        if (target is not Item { IsDestroyed: false } item || OffBody(e) == null) return;
        uint id = item.Id;
        w.After(0, () => { if (w.Get<Item>(id) is { IsDestroyed: false } gone) w.System<InventorySystem>().DestroyItem(gone); });
    }

    /// <summary>InventorySystem, as a creature takes an item off.</summary>
    public static void Unequipped(World w, Item item)
    {
        if (item.Effects.Count == 0) return;
        foreach (var e in item.Effects)
            if (OffBody(e) is > 0f and var wait) { WatchOffBody(w, item.Id, wait); return; }
    }

    const string OffCount = "OW_TEMP_OFF";

    /// <summary>Checks after the wait that the item is still off since this time (a later take-off starts its own wait).</summary>
    static void WatchOffBody(World w, uint id, float wait)
    {
        if (w.Get<Item>(id) is not { } fresh) return;
        int count = fresh.Locals.Ints.GetValueOrDefault(OffCount) + 1;
        fresh.Locals.Ints[OffCount] = count;
        w.After(wait, () =>
        {
            if (w.Get<Item>(id) is not { IsDestroyed: false } item || item.Locals.Ints.GetValueOrDefault(OffCount) != count) return;
            if (w.Get<Creature>(item.Possessor) is { } holder && InventorySystem.SlotOf(holder, item) >= 0) return;
            w.System<InventorySystem>().DestroyItem(item);
        });
    }

    /// <summary>CreateTempItem (push the target, the resref, the duration, the stack, the off-body seconds; pops OW_YES, then the item).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "CreateTempItem")]
    static void CreateCall(Nwnx.NwnxCall n)
    {
        float offBody = n.PopFloat();
        int stack = n.PopInt();
        float duration = n.PopFloat();
        string resref = n.PopString();
        var target = n.PopObject();
        var item = target == null ? null : Create(n.World, target, resref, duration, stack, offBody);
        n.Push(Nwnx.NwnxValue.Object(item?.Id ?? GameObject.InvalidId));
        n.Push(1);
    }
}
