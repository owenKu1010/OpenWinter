using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 650 (XPH, 灵冠 and 灵容): items that hold power points of their own, the item ints <see cref="Pool"/> (now) and <see cref="PoolMax"/>.
/// <list type="bullet">
/// <item>A psicrown: such an item with Cast Spell properties of powers (fork_powers rows). Worn, a manifester with the power on its class list triggers one, paying the power's cost from the crown; it may augment from the
/// crown too (the OW_PSI_AUGMENT setting) as long as the whole cost stays within its own manifester level, never with its own points. The manifester level is the higher of the wearer's and the item's; the save DC is the wearer's.
/// Charges and uses a day are not touched.</item>
/// <item>A cognizance crystal: such an item a manifester picks as its source (<see cref="Choose"/>) and has been attuned to for 10 minutes. A power it knows is then paid wholly from the crystal when it holds enough, else wholly from its
/// own points (never from both). <see cref="Charge"/> puts the manifester's points into it, one for one.</item>
/// </list>
/// </summary>
public static class ForkPsiPool
{
    public const string Pool = "OW_PSI_POOL", PoolMax = "OW_PSI_POOL_MAX";
    /// <summary>Creature object local: the crystal it pays from. Item: who is attuned to it, and 1 once the 10 minutes have passed.</summary>
    public const string From = "OW_PSI_POOL_FROM", AttunedBy = "OW_PSI_ATTUNED_BY", Attuned = "OW_PSI_ATTUNED";
    public const float AttuneSeconds = 600f;

    public static int Left(Item item) => Math.Clamp(item.Locals.Ints.GetValueOrDefault(Pool), 0, Max(item));
    public static int Max(Item item) => Math.Max(0, item.Locals.Ints.GetValueOrDefault(PoolMax));

    static void Set(Item item, int points)
    {
        item.Locals.Ints[Pool] = Math.Clamp(points, 0, Max(item));
        item.Locals.Touch(Pool);
    }

    /// <summary>The attuned crystal the creature chose, when it holds <paramref name="need"/> points; else null.</summary>
    public static Item? Source(World w, Creature c, int need) =>
        c.Locals.Objects.TryGetValue(From, out uint id) && w.Get<Item>(id) is { } item && w.Inventory.Owner(item) == c
        && item.Locals.Objects.GetValueOrDefault(AttunedBy, GameObject.InvalidId) == c.Id && item.Locals.Ints.GetValueOrDefault(Attuned) == 1
        && need > 0 && Left(item) >= need ? item : null;

    /// <summary>Picks the crystal to pay from (null: none). 0 ready, 1 attuning (ready in 10 minutes), 2 not a crystal the creature carries.</summary>
    public static int Choose(World w, Creature c, Item? item)
    {
        if (item == null) { c.Locals.Objects.Remove(From); return 0; }
        if (Max(item) <= 0 || w.Inventory.Owner(item) != c) return 2;
        c.Locals.Objects[From] = item.Id;
        if (item.Locals.Objects.GetValueOrDefault(AttunedBy, GameObject.InvalidId) == c.Id && item.Locals.Ints.GetValueOrDefault(Attuned) == 1) return 0;
        item.Locals.Objects[AttunedBy] = c.Id;
        item.Locals.Ints.Remove(Attuned);
        uint who = c.Id, what = item.Id;
        // not saved: after loading a game that cut the 10 minutes short, picking the crystal again starts them over
        w.After(AttuneSeconds, () =>
        {
            if (w.Get<Item>(what) is { IsDestroyed: false } held && held.Locals.Objects.GetValueOrDefault(AttunedBy, GameObject.InvalidId) == who) held.Locals.Ints[Attuned] = 1;
        }, persist: false);
        return 1;
    }

    /// <summary>Puts up to <paramref name="points"/> of the creature's power points into the item; returns how many went in.</summary>
    public static int Charge(World w, Creature c, Item item, int points)
    {
        if (w.Inventory.Owner(item) != c) return 0;
        int moved = Math.Min(Math.Min(points, Max(item) - Left(item)), ForkPsionics.PointsLeft(w, c));
        if (moved <= 0 || !ForkPsionics.Spend(w, c, moved)) return 0;
        Set(item, Left(item) + moved);
        return moved;
    }

    /// <summary>Pays for a manifestation: from the crystal it was priced against, else from the manifester's points.</summary>
    public static void Pay(World w, Creature c, SpellSlot slot)
    {
        if (slot.PoolItem != GameObject.InvalidId && w.Get<Item>(slot.PoolItem) is { } item) Set(item, Left(item) - slot.Points);
        else ForkPsionics.Spend(w, c, slot.Points);
    }

    public static void Refund(World w, Creature c, SpellSlot slot)
    {
        if (slot.PoolItem != GameObject.InvalidId && w.Get<Item>(slot.PoolItem) is { } item) Set(item, Left(item) + slot.Points);
        else ForkPsionics.GiveBack(c, slot.Points);
    }

    static int PowerRow(World w, int spell)
    {
        var t = w.Resources.TwoDA("fork_powers");
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Spell", -1) == spell) return r;
        return -1;
    }

    /// <summary>Whether using this spell of the item is a psicrown's power.</summary>
    public static bool IsCrownPower(World w, Item item, int spell) => Max(item) > 0 && spell >= 0 && ForkPsionics.On(w) && PowerRow(w, spell) >= 0;

    /// <summary>
    /// A psicrown's power is triggered (a standard action the item use already took). <paramref name="itemLevel"/> is the property's caster level. False, with the wearer told why, when nothing happened.
    /// </summary>
    public static bool Trigger(World w, Creature c, Item item, int spell, int itemLevel, GameObject? target, Location location)
    {
        bool Refuse(string why)
        {
            if (c.IsPC) w.Output?.SendMessage(c, why);
            return false;
        }
        if (!c.Equipment.ContainsValue(item)) return Refuse("要戴上灵冠才能使用。");
        if (NullField.Psionic(w, c)) return Refuse("这里的灵能不起作用。");
        int known = ForkPsionics.BaseOf(w, spell), cls = NwRules.ClassInvalid, level = -1, own = 0;
        foreach (int k in ForkPsionics.ClassesOf(w, c).ToList())
        {
            int onList = CreatureRules.SpellLevelForClass(w, k, known);
            if (onList < 0) onList = ForkPsionics.PowerLevel(w, c, k, known);
            int ml = ForkPsionics.ManifesterLevel(w, c, k);
            if (onList >= 1 && ml > own) (cls, level, own) = (k, onList, ml);
        }
        if (cls == NwRules.ClassInvalid) return Refuse("这个异能不在你的异能列表上。");
        var powers = w.Resources.TwoDA("fork_powers");
        int row = PowerRow(w, spell), cost = ForkPsionics.BaseCost(w, spell, level);
        int step = powers.GetInt(row, "Augment"), step2 = powers.GetInt(row, "Augment2");
        int augment = step > 0 ? Math.Max(0, Math.Min(c.Locals.Ints.GetValueOrDefault(ForkPsionics.LocalAugment), Math.Min(own - cost, Left(item) - cost))) / step * step : 0;
        int augment2 = step2 > 0 ? Math.Max(0, Math.Min(c.Locals.Ints.GetValueOrDefault(ForkPsionics.LocalAugment2), Math.Min(own - cost, Left(item) - cost) - augment)) / step2 * step2 : 0;
        int paid = cost + augment + augment2;
        if (paid > Left(item)) return Refuse("灵冠剩下的灵能点不够。");
        int casterLevel = Math.Max(1, Math.Max(own, Math.Max(itemLevel, ForkPsionicItem.Level(w, item))));
        var slot = new SpellSlot
        {
            Kind = SlotKind.Power, Class = cls, SlotLevel = level, SpellLevel = level, CasterLevel = casterLevel, Points = paid, Augment = augment, Augment2 = augment2,
            Choice = ForkPsionics.ChoiceOf(w, c, spell), Amount = ForkPsionics.AmountOf(w, c, spell, casterLevel), Script = powers.Get(row, "Script"),
        };
        Set(item, Left(item) - paid);
        ForkPsionics.Publish(w, c, slot);
        var info = new SpellCastInfo
        {
            SpellId = spell, CasterLevel = casterLevel, SaveDC = -1, FeatId = -1, ClassType = cls, SpellLevel = level, PowerPoints = paid,
            Target = target?.Id ?? GameObject.InvalidId, TargetLocation = target?.Location ?? location,
        };
        w.System<SpellSystem>().RunImpact(c, info, impactScript: slot.Script, power: true);
        return true;
    }

    /// <summary>PsiPoolSource (push the creature, then the crystal or OBJECT_INVALID; pops 0 ready, 1 attuning, 2 refused).</summary>
    [NwnxFunc("OpenWinter", "PsiPoolSource")]
    static void SourceCall(NwnxCall n)
    {
        var item = n.PopObject<Item>();
        n.Push(n.PopObject<Creature>() is { } c ? Choose(n.World, c, item) : 2);
    }

    /// <summary>PsiPoolCharge (push the creature, the item, the points; pops how many went in).</summary>
    [NwnxFunc("OpenWinter", "PsiPoolCharge")]
    static void ChargeCall(NwnxCall n)
    {
        int points = n.PopInt();
        var item = n.PopObject<Item>();
        n.Push(n.PopObject<Creature>() is { } c && item != null ? Charge(n.World, c, item, points) : 0);
    }
}
