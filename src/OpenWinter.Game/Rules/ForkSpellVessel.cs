using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 720 (a Harper's magic instrument): an item that takes in its maker's spells. The item local int OW_VESSEL_CAPACITY is
/// the value it can still take (gold pieces) and OW_VESSEL_MAKER the maker; a script makes one (it takes the gold and the
/// experience itself, then OW_MakeSpellVessel). The maker casting a spell of their own at it (from a spell slot, the item in their
/// pack or hands) gives it that spell's Cast Spell property at one use a day, each further casting one use more, five at most;
/// the spell does not go off. A step costs the difference of iprp_chargecost Cost times the spell's iprp_spells Cost.
/// </summary>
public static class ForkSpellVessel
{
    public const string CapacityLocal = "OW_VESSEL_CAPACITY", MakerLocal = "OW_VESSEL_MAKER";
    /// <summary>iprp_chargecost rows 8..12: one to five uses a day.</summary>
    const int OnePerDay = 8, FivePerDay = 12;

    public static void Make(World w, Item item, Creature maker, int capacity)
    {
        item.Locals.Ints[CapacityLocal] = Math.Max(0, capacity);
        item.Locals.Strings[MakerLocal] = w.System<PersistenceSystem>().GetUuid(maker);
        item.Locals.Touch(CapacityLocal); item.Locals.Touch(MakerLocal);
        item.Identified = true;
        w.MarkChanged(item);
    }

    record Step(int Row, ItemProperty? Old, int Uses, int Cost, string? Problem);

    /// <summary>What this cast would do to the item; null when it is no infusion (not a vessel, not its maker, not a spell of the caster's own).</summary>
    static Step? Plan(World w, Creature caster, SpellCastInfo info, Item item)
    {
        if (!item.Locals.Ints.TryGetValue(CapacityLocal, out int capacity) || w.Inventory.Owner(item) != caster) return null;
        if (info.CastItem != GameObject.InvalidId || info.SpellLike || info.ClassType == NwRules.ClassInvalid) return null;
        if (item.Locals.Strings.GetValueOrDefault(MakerLocal) != w.System<PersistenceSystem>().GetUuid(caster)) return null;
        var spells = w.Resources.TwoDA("iprp_spells");
        var old = item.Properties.FirstOrDefault(p => p.Type == ItemRules.PropCastSpell && spells.GetInt(p.SubType, "SpellIndex", -1) == info.SpellId);
        int row = old?.SubType ?? ItemCreation.SpellRow(w, info.SpellId, info.CasterLevel);
        if (row < 0) return new(row, old, 0, 0, "这个法术无法灌入乐器。");
        if (old != null && old.CostTableValue is < OnePerDay or >= FivePerDay) return new(row, old, 0, 0, "这个法术在这件乐器上已经不能再增加次数。");
        int uses = old == null ? OnePerDay : old.CostTableValue + 1;
        var charges = w.Resources.TwoDA("iprp_chargecost");
        float Of(int value) => float.TryParse(charges.Get(value, "Cost"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var f) ? f : 0;
        float each = float.TryParse(spells.Get(row, "Cost"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s) ? s : 0;
        int cost = (int)((Of(uses) - (old == null ? 0 : Of(old.CostTableValue))) * each);
        return new(row, old, uses, cost, cost > capacity ? $"乐器的容量不够（需要 {cost}，还剩 {capacity}）。" : null);
    }

    /// <summary>Before anything is spent: an infusion that can't be made is told and the cast stopped (true).</summary>
    public static bool Preview(World w, Creature caster, SpellCastInfo info, Item item)
    {
        if (Plan(w, caster, info, item) is not { Problem: { } why }) return false;
        w.Output?.SendMessage(caster, why);
        return true;
    }

    /// <summary>The cast lands: true when it was an infusion (the spell's own impact must not run).</summary>
    public static bool TryInfuse(World w, Creature caster, SpellCastInfo info, Item item)
    {
        if (Plan(w, caster, info, item) is not { } step) return false;
        if (step.Problem is { } why) { w.Output?.SendMessage(caster, why); return true; }
        if (step.Old != null) step.Old.CostTableValue = step.Uses;
        else item.Properties.Add(new ItemProperty { Type = ItemRules.PropCastSpell, SubType = step.Row, CostTable = 3, CostTableValue = step.Uses, OnItem = true });
        int left = item.Locals.Ints[CapacityLocal] - step.Cost;
        item.Locals.Ints[CapacityLocal] = left;
        item.Locals.Touch(CapacityLocal);
        w.MarkChanged(item);
        w.Output?.SendMessage(caster, $"{ItemCreation.SpellName(w, info.SpellId)}灌入乐器：每日 {step.Uses - OnePerDay + 1} 次，剩余容量 {left}。");
        return true;
    }
}
