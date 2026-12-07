using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The seven legacy feats (Weapons of Legacy ch.2): Channel, Curative, Empower, Focus, Master, Quicken, Transfer Legacy. They are
/// found by their feat.2da LABEL (<see cref="LabelChannel"/> ...). A feat the book lets one take again for another ability is more
/// rows with a number after the label (ZH_LegacyCurative2 ...): each row owned is one more ability to choose.
///
/// PRC8's own abilities (activated by PRC8's feats) can be channelled, but curative, empower and quicken don't reach them.
/// </summary>
public static partial class LegacyAbilities
{
    public const string LabelChannel = "ZH_LegacyChannel", LabelCurative = "ZH_LegacyCurative", LabelEmpower = "ZH_LegacyEmpower",
        LabelFocus = "ZH_LegacyFocus", LabelMaster = "ZH_LegacyMaster", LabelQuicken = "ZH_LegacyQuicken", LabelTransfer = "ZH_LegacyTransfer";
    /// <summary>On the item, per ability index: what a feat chose, and what it has done today.</summary>
    public const string ChannelPick = "OW_LEG_CHN", CurativePick = "OW_LEG_CUR", EmpowerPick = "OW_LEG_EMP", QuickenPick = "OW_LEG_QCK";
    public const string EmpowerUsed = "OW_LEG_EUSED", QuickenUsed = "OW_LEG_QUSED", SentLocal = "OW_LEG_SENT", AwayLocal = "OW_LEG_AWAY";
    /// <summary>On the item an ability was moved to: its row plus 1, the uses left, caster level, save DC and when it ends.</summary>
    public const string LentLocal = "OW_LEG_LENT", LentUses = "OW_LEG_LENT_N", LentCl = "OW_LEG_LENT_CL", LentDc = "OW_LEG_LENT_DC", LentUntil = "OW_LEG_LENT_UNTIL";
    /// <summary>On the creature: until when Master Legacy lasts, and that it was used today.</summary>
    public const string MasterUntil = "OW_LEG_MASTER", MasterUsed = "OW_LEG_MASTER_DAY";
    public const string ChannelTag = "OW_LEGACY_CHANNEL";
    /// <summary>Entries from an item an ability was moved to are numbered from here.</summary>
    public const int LentIndex = 100;
    const int PerDayFeat = 3;
    const float TouchRange = 2.5f;

    /// <summary>How many rows of this feat the creature has (the label, and the label with a number).</summary>
    public static int Taken(World w, Creature c, string label)
    {
        var feats = w.Resources.TwoDA("feat");
        int n = 0;
        for (int suffix = 1; suffix <= 8; suffix++)
        {
            int row = feats.Find("LABEL", suffix == 1 ? label : label + suffix);
            if (row < 0) break;
            if (CreatureRules.HasFeat(w, c, row, ignoreUses: true)) n++;
        }
        return n;
    }

    public static bool HasLegacyFeat(World w, Creature c, string label) => Taken(w, c, label) > 0;

    static float Now(World w) => (float)w.GameTime;
    static float Hours(World w, int hours) => hours * w.Clock.MinutesPerHour * 60f;

    static bool Picked(World w, Creature c, Item item, string pick, int index) => Changed(w, c, item, pick + index) > 0;

    // ------------------------------------------------------------------ choosing

    static (string Label, string Local)? Choice(string feat) => feat switch
    {
        "channel" => (LabelChannel, ChannelPick),
        "curative" => (LabelCurative, CurativePick),
        "empower" => (LabelEmpower, EmpowerPick),
        "quicken" => (LabelQuicken, QuickenPick),
        _ => null,
    };

    /// <summary>Whether this ability can be chosen for that feat (channel, curative, empower, quicken).</summary>
    public static bool CanPick(World w, Creature c, Entry e, string feat)
    {
        if (e.Index >= LentIndex || Choice(feat) is not { } ch || ItemOf(w, c) is not { } item || !e.Open) return false;
        bool fits = ch.Local is ChannelPick or CurativePick ? e.Max > 0 : e.Ability.Kind is "SPELL" or "SCRIPT" && e.Max != Permanent;
        if (!fits || Picked(w, c, item, ch.Local, e.Index)) return false;
        return List(w, c, item).Count(x => Picked(w, c, item, ch.Local, x.Index)) < Taken(w, c, ch.Label);
    }

    /// <summary>Chooses an ability for a feat, for good. "" or why not.</summary>
    public static string Pick(World w, Creature c, int index, string feat)
    {
        if (ItemOf(w, c) is not { } item || List(w, c, item).FirstOrDefault(x => x.Index == index) is not { } e) return "You have no such legacy ability.";
        if (!CanPick(w, c, e, feat)) return "You can't choose that ability for this feat.";
        TakeOver(w, c, item);
        Keep(item, Choice(feat)!.Value.Local + index, 1);
        w.MarkChanged(c);
        return "";
    }

    /// <summary>The feats whose lasting choice that ability already is (for the client to offer only those).</summary>
    public static string[] Chosen(World w, Creature c, int index) =>
        index < LentIndex && ItemOf(w, c) is { } item
            ? new[] { "channel", "curative", "empower", "quicken" }.Where(f => Picked(w, c, item, Choice(f)!.Value.Local, index)).ToArray()
            : [];

    /// <summary>A use of one of PRC8's feats was spent: Curative Legacy heals for the ability it stands for (not when it was channelled).</summary>
    public static void FeatUsed(World w, Creature c, int feat)
    {
        Item? item = null;
        foreach (var worn in c.Equipment.Values)
            if (worn.Locals.Strings.ContainsKey(HolderLocal)) { item = worn; break; }
        if (item == null) return;
        foreach (var (i, row, level) in Slots(w, item))
            if (Picked(w, c, item, CurativePick, i) && Changed(w, c, item, SwapLocal + i) == 0 && Changed(w, c, item, UsedLocal + i) == 0
                && PrcFeat(w, row) == feat && HasLegacyFeat(w, c, LabelCurative))
            {
                HitPoints.Heal(w, c, Tier(level) switch { 1 => 5, 2 => 10, _ => 25 });
                return;
            }
    }

    // ------------------------------------------------------------------ channel

    /// <summary>Channel Legacy: an immediate action spends all of a full daily ability for +2/+4/+6 on attacks, saves and checks until the next turn.</summary>
    public static string Channel(World w, Creature c, int index)
    {
        if (ItemOf(w, c) is not { } item || List(w, c, item).FirstOrDefault(x => x.Index == index) is not { } e) return "You have no such legacy ability.";
        if (!HasLegacyFeat(w, c, LabelChannel) || !Picked(w, c, item, ChannelPick, index)) return "You haven't chosen that ability for channelling.";
        if (!c.Equipment.ContainsValue(item)) return "You must be wearing your legacy item.";
        if (!e.Open) return "That ability has not woken yet.";
        if (e.Max <= 0 || e.Left < e.Max || Away(w, c, item, index)) return "Every use of it for the day must still be there.";
        if (!TurnEconomy.Spend(w, c, TurnEconomy.Immediate)) return "You have no immediate action left.";
        TakeOver(w, c, item);
        Keep(item, UsedLocal + index, e.Max);
        if (e.Ability.Kind == "PRC" && int.TryParse(e.Ability.Param1, out int feat)) CreatureRules.AdjustFeatUses(w, c, feat, -e.Max);
        int bonus = 2 * Tier(e.Level);
        var k = EffectConstants.Of(w);
        var effects = w.System<EffectSystem>();
        effects.RemoveWhere(c, x => x.Tag == ChannelTag);
        Effect Make(int type, params int[] ints)
        {
            var effect = new Effect { Type = type, SubType = k.Supernatural, Creator = c.Id, Tag = ChannelTag };
            for (int i = 0; i < ints.Length; i++) effect.Ints[i] = ints[i];
            return effect;
        }
        effects.Apply(Make(CombatK.EffectAttackIncrease, bonus, CombatK.AttackBonusMisc), k.Temporary, c, CombatSystem.RoundSeconds);
        effects.Apply(Make(NwRules.EffectSavingThrowIncrease, NwRules.SaveAll, bonus, NwRules.SaveTypeAll), k.Temporary, c, CombatSystem.RoundSeconds);
        effects.Apply(Make(NwRules.EffectSkillIncrease, NwRules.SkillAll, bonus), k.Temporary, c, CombatSystem.RoundSeconds);
        w.MarkChanged(c);
        return "";
    }

    // ------------------------------------------------------------------ master

    public static bool MasterActive(World w, Creature c) => c.Locals.Floats.GetValueOrDefault(MasterUntil) > Now(w);

    /// <summary>Master Legacy: once a day, for an hour, one level higher when it comes to which abilities have woken.</summary>
    public static string Master(World w, Creature c)
    {
        if (!HasLegacyFeat(w, c, LabelMaster)) return "You don't have that feat.";
        if (ItemOf(w, c) is not { } item) return "You have no such legacy ability.";
        if (c.Locals.Ints.GetValueOrDefault(MasterUsed) > 0) return "You have used it up until you rest.";
        if (Slots(w, item).All(s => s.Level != c.TotalLevel + 1 || !RitualDone(w, c, Tier(s.Level)))) return "No ability waits one level ahead of you.";
        if (!ForkCheat.NoCost(c)) c.Locals.Ints[MasterUsed] = 1;
        c.Locals.Floats[MasterUntil] = Now(w) + Hours(w, 1);
        Apply(w, c);
        w.After(Hours(w, 1) + 0.5f, () => Apply(w, c));
        w.MarkChanged(c);
        return "";
    }

    static void EndMaster(World w, Creature c)
    {
        c.Locals.Floats.Remove(MasterUntil);
        Apply(w, c);
    }

    // ------------------------------------------------------------------ transfer

    static bool Away(World w, Creature c, Item item, int index) =>
        Holds(w, c, item) && item.Locals.Floats.GetValueOrDefault(AwayLocal + index) > Now(w);

    public static int TransfersPerDay(World w, Creature c) => 1 + (RitualDone(w, c, 2) ? 1 : 0) + (RitualDone(w, c, 3) ? 1 : 0);

    /// <summary>Transfer Legacy: a standard action moves a daily ability to another magic item, touched, for 24 hours.</summary>
    public static string Transfer(World w, Creature c, int index, Item? to)
    {
        if (ItemOf(w, c) is not { } item || List(w, c, item).FirstOrDefault(x => x.Index == index) is not { } e) return "You have no such legacy ability.";
        if (!HasLegacyFeat(w, c, LabelTransfer)) return "You don't have that feat.";
        if (!c.Equipment.ContainsValue(item)) return "You must be wearing your legacy item.";
        if (!e.Open) return "That ability has not woken yet.";
        if (e.Ability.Kind is not ("SPELL" or "SCRIPT") || e.Max <= 0) return "Only an ability with uses a day can be moved.";
        if (e.Left < 1 || Away(w, c, item, index)) return "You have used it up until you rest.";
        if (Changed(w, c, item, SentLocal + index) > 0) return "That ability was moved already today.";
        if (List(w, c, item).Count(x => Changed(w, c, item, SentLocal + x.Index) > 0) >= TransfersPerDay(w, c)) return "You can't move another ability today.";
        if (to == null || to == item || to.Properties.Count == 0) return "It needs another magic item.";
        if (to.Locals.Floats.GetValueOrDefault(LentUntil) > Now(w) || Slots(w, to).Count > 0) return "That item can't take another ability.";
        var owner = w.Inventory.Owner(to);
        if (owner != c && (owner is not Creature other || other.Area != c.Area || System.Numerics.Vector3.Distance(other.Position, c.Position) > TouchRange))
            return "You must be able to touch it.";
        if (!TurnEconomy.Spend(w, c, TurnEconomy.Standard)) return "You have no standard action left.";
        float until = Now(w) + Hours(w, 24);
        int spell = e.Ability.Kind == "SPELL" ? SpellOf(w, e.Ability.Param1) : -1;
        to.Locals.Ints[LentLocal] = e.Ability.Row + 1;
        to.Locals.Ints[LentUses] = e.Left;
        to.Locals.Ints[LentCl] = e.Ability.CasterLevel > 0 ? e.Ability.CasterLevel : c.TotalLevel;
        to.Locals.Ints[LentDc] = spell >= 0 ? SaveDc(w, c, e.Ability, spell) : e.Ability.Dc;
        to.Locals.Floats[LentUntil] = until;
        foreach (var name in new[] { LentLocal, LentUses, LentCl, LentDc, LentUntil }) to.Locals.Touch(name);
        TakeOver(w, c, item);
        Keep(item, SentLocal + index, 1);
        item.Locals.Floats[AwayLocal + index] = until;
        item.Locals.Touch(AwayLocal + index);
        w.MarkChanged(c);
        return "";
    }

    /// <summary>The abilities moved onto items the creature wears, numbered from <see cref="LentIndex"/>.</summary>
    static List<(Entry Entry, Item Item)> Lent(World w, Creature c)
    {
        var list = new List<(Entry, Item)>();
        foreach (var (_, worn) in c.Equipment.OrderBy(x => x.Key))
        {
            if (worn.Locals.Floats.GetValueOrDefault(LentUntil) <= Now(w) || Read(w, worn.Locals.Ints.GetValueOrDefault(LentLocal) - 1) is not { } a) continue;
            int left = worn.Locals.Ints.GetValueOrDefault(LentUses);
            a = a with { CasterLevel = worn.Locals.Ints.GetValueOrDefault(LentCl), Dc = worn.Locals.Ints.GetValueOrDefault(LentDc) };
            list.Add((new Entry(LentIndex + list.Count, a, 0, true, Math.Max(left, 1), left, false, false), worn));
        }
        return list;
    }

    // ------------------------------------------------------------------ at activation

    /// <summary>The metamagic an activation asks the feats for; "" when they give it. Quicken takes the swift action.</summary>
    static string Metamagic(World w, Creature c, Item item, int index, bool empower, bool quicken, out int meta)
    {
        meta = 0;
        if (empower)
        {
            if (!HasLegacyFeat(w, c, LabelEmpower) || !Picked(w, c, item, EmpowerPick, index)) return "You haven't chosen that ability to empower.";
            if (Changed(w, c, item, EmpowerUsed + index) >= PerDayFeat) return "You have used it up until you rest.";
            meta |= NwRules.MetaEmpower;
        }
        if (quicken)
        {
            if (!HasLegacyFeat(w, c, LabelQuicken) || !Picked(w, c, item, QuickenPick, index)) return "You haven't chosen that ability to quicken.";
            if (Changed(w, c, item, QuickenUsed + index) >= PerDayFeat) return "You have used it up until you rest.";
            if (!TurnEconomy.Spend(w, c, TurnEconomy.Swift)) return "You have no swift action left.";
            meta |= NwRules.MetaQuicken;
        }
        return "";
    }

    /// <summary>After an ability was activated: the feats' daily counts, Curative Legacy's healing, Master Legacy's end.</summary>
    static void Activated(World w, Creature c, Item item, Entry e, int meta)
    {
        TakeOver(w, c, item);
        if ((meta & NwRules.MetaEmpower) != 0 && !ForkCheat.NoCost(c)) Keep(item, EmpowerUsed + e.Index, item.Locals.Ints.GetValueOrDefault(EmpowerUsed + e.Index) + 1);
        if ((meta & NwRules.MetaQuicken) != 0 && !ForkCheat.NoCost(c)) Keep(item, QuickenUsed + e.Index, item.Locals.Ints.GetValueOrDefault(QuickenUsed + e.Index) + 1);
        if (e.Max > 0 && Picked(w, c, item, CurativePick, e.Index) && HasLegacyFeat(w, c, LabelCurative))
            HitPoints.Heal(w, c, Tier(e.Level) switch { 1 => 5, 2 => 10, _ => 25 });
        if (e.Level > c.TotalLevel && MasterActive(w, c) && e.Max > 0 && e.Left <= 1) EndMaster(w, c);
    }
}
