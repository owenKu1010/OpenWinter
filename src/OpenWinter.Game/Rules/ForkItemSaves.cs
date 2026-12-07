using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 743-2 (PHB p.177, items surviving after a saving throw; tabletop rules; on unless the module int OW_ITEM_SAVES is -1, request 745): a
/// creature that rolls a natural 1 on its save against a damaging spell exposes one item it wears or holds; the item saves (its
/// bearer's bonus or its own, the higher; +5 luck with luck points for the luck feat that guards items) or takes half the damage.
/// </summary>
public static class ForkItemSaves
{
    public const string Switch = "OW_ITEM_SAVES";
    /// <summary>The d20 of the item's save. Tests replace it.</summary>
    public static Func<int> Die = () => Random.Shared.Next(1, 21);

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ForkRollLog.Entry, object> Used = new();
    static readonly int[] Order = [EquipSlot.LeftHand, EquipSlot.Chest, EquipSlot.Head, EquipSlot.RightHand, EquipSlot.Cloak];

    public static void Struck(World w, Creature c, int spell, int damage)
    {
        if (spell < 0 || damage <= 1 || w.Module.Locals.Ints.GetValueOrDefault(Switch) == -1 || !Combat.ForkClassRules.Pnp(w)) return;
        var save = w.System<ForkRollLog>().Recent().FirstOrDefault(e => e.Kind == ForkRollLog.Save && e.Roller == c.Id && e.Spell == spell && e.Roll == 1 && w.GameTime - e.Time <= 1);
        if (save == null || Used.TryGetValue(save, out _)) return;
        Used.Add(save, Used);
        var item = Order.Select(slot => (c.Equipment.TryGetValue(slot, out var worn) ? worn : null)).FirstOrDefault(i => i != null);
        if (item == null) return;
        int enhancement = item.Properties.Where(p => p.Type is Combat.CombatK.IpEnhancement).Select(p => p.CostTableValue).DefaultIfEmpty(0).Max();
        int own = enhancement > 0 ? 2 + 3 * enhancement / 2 : 0;
        if (Combat.ForkSunder.IsLegacy(w, item)) own = 20;   // request 760: a legacy item saves at +20
        int bonus = Math.Max(own, CreatureRules.SavingThrow(w, c, save.SaveKind)) + ForkLuckFeats.ItemGuard(w, c);
        int die = Die();
        if (die == 20 || die != 1 && die + bonus >= save.Dc) return;
        var (dealt, destroyed) = Combat.ForkSunder.Damage(w, item, damage / 2, null);
        if (dealt > 0) w.Output?.SendMessage(c, destroyed ? "你的一件物品被毁了。" : "你的一件物品受损了。");
    }
}
