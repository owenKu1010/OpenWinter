using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Inventory;

/// <summary>Item activation: charges, uses per day and the cast-spell property.</summary>
public sealed partial class InventorySystem
{
    /// <summary>iprp_chargecost rows for limited uses per day (1 to 5 uses).</summary>
    public static int MaxUsesPerDay(ItemProperty p) => MaxUsesPerDay(p.CostTable, p.CostTableValue);

    public static int MaxUsesPerDay(int costTable, int costValue) => costTable == 3 && costValue is >= 8 and <= 12 ? costValue - 7 : -1;

    /// <summary>
    /// Every item the creature carries (equipment and bags) gets its uses per day back; charges stay as
    /// they are. A rest does this in the original game (parity suite rest_item_uses).
    /// </summary>
    public bool RestoreUsesPerDay(Creature c)
    {
        bool any = false;
        foreach (var item in Items(c).Concat(c.Equipment.Values).Distinct())
        {
            bool changed = false;
            foreach (var p in item.Properties)
                if (MaxUsesPerDay(p) is int max and > 0 && p.UsesPerDay != max) { p.UsesPerDay = max; changed = true; }
            if (!changed) continue;
            Changed(item);
            _world.MarkChanged(item);
            any = true;
        }
        return any;
    }

    /// <summary>Charges a cast-spell property spends per use (iprp_chargecost rows 2..6 = 5..1 charges), 0 otherwise.</summary>
    internal static int ChargesPerUse(ItemProperty p) => p.CostTable == 3 && p.CostTableValue is >= 2 and <= 6 ? 7 - p.CostTableValue : 0;

    /// <summary>
    /// SetItemCharges as the original does it: at most 250; 0 or less leaves the charges alone and destroys
    /// the item once the running script ends (whether or not it had charges).
    /// </summary>
    public void SetCharges(Item item, int charges)
    {
        if (charges <= 0) { _world.After(0, () => { if (!item.IsDestroyed) DestroyItem(item); }); return; }
        item.Charges = Math.Min(charges, 250);
        Changed(item);
    }

    int SpellOf(ItemProperty p) => p.Type == ItemRules.PropCastSpell ? _world.Resources.TwoDA("iprp_spells").GetInt(p.SubType, "SpellIndex", -1) : -1;

    /// <summary>Whether a cast-spell property has a charge or daily use left for one activation.</summary>
    public bool CanUseItemProperty(Item item, ItemProperty prop)
    {
        if (!ItemPropertyEffects.Active(prop)) return false;
        int perUse = ChargesPerUse(prop), maxPerDay = MaxUsesPerDay(prop);
        // request 650: a psicrown's powers go by its points, not charges
        if (OpenWinter.Game.Rules.ForkPsiPool.IsCrownPower(_world, item, SpellOf(prop))) return OpenWinter.Game.Rules.ForkPsiPool.Left(item) > 0;
        if (perUse > 0 && item.Charges < perUse) return false;
        return maxPerDay <= 0 || Math.Min(prop.UsesPerDay, maxPerDay) > 0;
    }

    /// <summary>Item local string: the script its Unique Power runs on its user, in place of the module's OnActivateItem.</summary>
    public const string ActivateLocal = "OW_ON_ACTIVATE";

    /// <summary>
    /// Uses one of an item's properties: spends charges or a daily use (when <paramref name="decrement"/>),
    /// then casts the property's spell. Activate Item (Unique Power) fires the module's OnActivateItem.
    /// An item with the local string <see cref="ActivateLocal"/> runs that script instead.
    /// </summary>
    public bool UseItemProperty(GameObject user, Item item, ItemProperty prop, uint target, Location loc, bool decrement)
    {
        if (ForkItemLock.Locked(item)) return false; // being worked on (request 360)
        if (user is Creature barred && OpenWinter.Game.Rules.ForkTemplates.ItemBanned(_world, barred, item))   // request 780
        {
            if (barred.IsPC) _world.Output?.SendMessage(barred, "你无法使用灵能物品。");
            return false;
        }
        // Healer's kits, thieves' tools and trap kits are skill uses.
        if (prop.Type != ItemRules.PropCastSpell) return _world.System<Skills.SkillSystem>().UseSkillItem(user, item, prop, target, loc);
        if (!ItemPropertyEffects.Active(prop)) return false;   // suppressed or quenched (requests 116, 748)
        if (user is Creature wearer && OpenWinter.Game.Rules.ForkPsiPool.IsCrownPower(_world, item, SpellOf(prop)))   // request 650
        {
            var at = _world.Get(target);
            return OpenWinter.Game.Rules.ForkPsiPool.Trigger(_world, wearer, item, SpellOf(prop), _world.Resources.TwoDA("iprp_spells").GetInt(prop.SubType, "CasterLvl", 1), at, at?.Location ?? loc);
        }
        int perUse = ChargesPerUse(prop);
        bool singleUse = prop.CostTable == 3 && prop.CostTableValue == 1;
        int maxPerDay = MaxUsesPerDay(prop);
        if (maxPerDay > 0 && prop.UsesPerDay > maxPerDay) { prop.UsesPerDay = maxPerDay; Changed(item); } // 255 = never used yet
        // cheat-nocost: nothing of the item is used up (charges, uses a day, one of a stack)
        if (decrement && user is Creature unpaid && OpenWinter.Game.Rules.ForkCheat.NoCost(unpaid)) decrement = false;
        if (decrement)
        {
            if (perUse > 0 && item.Charges < perUse) return false;
            if (maxPerDay > 0 && prop.UsesPerDay <= 0) return false;
        }

        // Native potion_clock and item_use_clock: surviving stacks and charges
        // are spent before the impact script; the final item remains visible.
        // consumable_types/equip also cover crafted/custom rows, an equipped dagger and a ring.
        bool spentStack = decrement && singleUse && item.StackSize > 1;
        if (spentStack) { item.StackSize--; Changed(item); }
        bool spentCharges = decrement && perUse > 0;
        // Metamagic Spell Trigger: a wand or staff takes the armed metamagic for extra charges.
        var (triggerMeta, extraCharges) = spentCharges && user is Creature trigger
            ? OpenWinter.Game.Rules.ForkIncantatrix.TakeTrigger(_world, trigger, item, _world.Resources.TwoDA("iprp_spells").GetInt(prop.SubType, "SpellIndex", -1), perUse)
            : (0, 0);
        if (spentCharges)
        {
            item.Charges = Math.Max(0, item.Charges - perUse - extraCharges); // a value already read stays (ItemRules.UnitValue)
            Changed(item);
        }

        var spells = _world.Resources.TwoDA("spells");
        int spell = _world.Resources.TwoDA("iprp_spells").GetInt(prop.SubType, "SpellIndex", -1);
        string impact = spell >= 0 ? spells.Get(spell, "ImpactScript") : "";
        // "X uses <item>" for a potion, scroll or wand (castlines3, castlines4), to the players near.
        if (user is Creature itemUser && !impact.Equals("NW_S3_ActItem01", StringComparison.OrdinalIgnoreCase))
            Spells.CastingLines.Uses(_world, itemUser, item);
        var targetObj = _world.Get(target);
        var targetLoc = targetObj?.Location ?? loc;
        if (impact.Equals("NW_S3_ActItem01", StringComparison.OrdinalIgnoreCase))
        {
            // Request 636: a dragon blood elixir is drunk; nothing else runs.
            if (user is Creature drinker && OpenWinter.Game.Rules.ForkDragonCraft.IsElixir(_world, item))
            {
                OpenWinter.Game.Rules.ForkDragonCraft.Drink(_world, drinker, item);
            }
            else
            {
            // request 692: an elemental vehicle offers where it can go
            if (user is Creature driver && OpenWinter.Game.Rules.ForkVehicles.Of(item) != null) OpenWinter.Game.Rules.ForkVehicles.Use(_world, driver, item);
            // request 672: a holy symbol, garlic or a mirror presented
            if (user is Creature presenter) OpenWinter.Game.Rules.ForkTemplateVampire.Present(_world, presenter, item, targetObj as Creature);
            // A made rod (fork_rod, request 397) is the engine's: a metamagic rod arms itself, and spends nothing when it can't.
            if (item.Locals.Ints.ContainsKey(OpenWinter.Game.Rules.ForkRods.Local) && !OpenWinter.Game.Rules.ForkRods.Use(_world, user, item, targetObj)) return false;
            // Unique Power: the spell's script just signals the module; do that directly.
            var activation = new EventContext()
                .Set("ActivatedItem", item.Id).Set("Activator", user.Id)
                .Set("ActivatedTarget", targetObj?.Id ?? GameObject.InvalidId).Set("ActivatedLocation", targetLoc);
            // An item that names its own script (a fork addition, request 190) runs it on its user; the module's is skipped.
            if (item.Locals.Strings.GetValueOrDefault(ActivateLocal) is { Length: > 0 } own) _world.Scripts?.Run(own, user.Id, activation);
            else _world.RunEvent(_world.Module, "Mod_OnActvtItem", activation);
            }
        }
        else if (impact.Length > 0)
        {
            // The spell system runs the impact script with the item's caster level and spell context.
            // request 624 item 5: a hellfire infusion waits for the next wand, staff or the like, not a potion or a scroll
            if (user is Creature infused && ItemRules.SpellStyle(item.BaseItem) == ItemRules.SpellItemStyle.Ordinary)
            {
                int infusion = OpenWinter.Game.Rules.ForkHellfire.TakeInfusion(infused);
                if ((OpenWinter.Game.Rules.ForkMetaMagic.Base(triggerMeta) & OpenWinter.Game.Rules.ForkMetaMagic.Base(infusion)) == 0) triggerMeta |= infusion;   // not twice: their numbers would mix
            }
            _world.System<Spells.SpellSystem>().CastFromItem(user, item, prop.SubType, targetObj, targetLoc, triggerMeta);
        }

        if (!decrement || item.IsDestroyed) return true;
        if (singleUse)
        {
            if (!spentStack && item.StackSize > 1) item.StackSize--;
            else if (!spentStack)
            {
                // Native potion_expire/item_use_clock: the final consumable stays
                // script-visible for half a second after impact.
                // A drunk potion or read scroll goes without "Lost Item"; a single-use wand says it (castlines4). The
                // line follows whether the kind of item stacks (inferred from those three).
                item.UsedUp = Rules.MaxStack(item.BaseItem) > 1;
                _world.After(0.5f, () =>
                {
                    if (item.IsDestroyed) return;
                    DestroyItem(item);
                });
            }
        }
        else if (spentCharges)
        {
            // A wand's last charge does say "Lost Item" (castlines4).
            if (item.Charges == 0 && !Nwnx.Plugins.NwnxTweaks.Of(_world).PreserveDepletedItems)
                _world.After(0.5f, () => { if (!item.IsDestroyed) DestroyItem(item); });
        }
        else if (maxPerDay > 0) prop.UsesPerDay--;
        if (!item.IsDestroyed && (singleUse || maxPerDay > 0)) Changed(item);
        return true;
    }
}
