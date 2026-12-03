using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>A power the class's list teaches: its list row, the class's spell, its level and whether only Expanded Knowledge reaches it.</summary>
public readonly record struct PrcPsiChoice(int Row, int Spell, int Level, bool Outside);

/// <summary>What a manifester may still learn: powers of its own list, Expanded Knowledge and the epic one, and the choices.</summary>
public sealed record PrcPsiOffer(int Own, int Expanded, int Epic, int MaxLevel, List<PrcPsiChoice> Choices)
{
    public int Count => Own + Expanded + Epic;
}

/// <summary>
/// Learning PRC8's own psionic powers in OpenWinter's windows (the level-up window and the psionics book) instead of PRC8's.
/// Counts, choices and storage follow psi_inc_powknown and prc_nui_lv_inc: the powers go into PRC8's known-power arrays and
/// their feats onto the character's PRC8 skin, so its scripts see them as their own.
/// </summary>
public static class PrcPsionicLearning
{
    const string ListName = "PRC_PsionicsPowerList_", TotalKnown = "_TotalKnown", Modifier = "_KnownModifier",
        LevelArray = "_PowersKnownLevelArray_";
    public const int ExpandedList = -1, EpicList = -2;
    const int ExpandedKnowledge1 = 4867, EpicExpandedKnowledge1 = 4877;
    public const string SkinResRef = "base_prc_skin";
    const int SlotCreatureArmour = 17;

    static int PowerKnowledge1(int cls) => cls switch
    {
        PrcPsionics.Psion => 4907, PrcPsionics.Psywar => 4917, PrcPsionics.Wilder => 4927, PrcPsionics.FistOfZuoken => 4945,
        PrcPsionics.Warmind => 4955, PrcPsionics.PsychicRogue => 24265, _ => -1,
    };

    /// <summary>How many of the ten feats from <paramref name="first"/> the creature has, counted without a gap as PRC does.</summary>
    static int Ranks(World w, Creature c, int first)
    {
        int n = 0;
        while (first > 0 && n < 10 && CreatureRules.OwnsFeat(w, c, first + n)) n++;
        return n;
    }

    static string Table(World w, string prefix, int cls)
    {
        var feats = w.Resources.TwoDA("classes").Get(cls, "FeatsTable").ToLowerInvariant();
        return feats.Length > 8 ? prefix + feats[8..] : "";
    }

    /// <summary>
    /// What <paramref name="owner"/> may still learn for the class, with the levels and feats of <paramref name="state"/>
    /// (the owner itself, or its copy with the level being taken). Null for a class that isn't played as PRC8's psionics.
    /// </summary>
    public static PrcPsiOffer? Offer(World w, Creature owner, Creature state, int cls)
    {
        if (!PrcPsionics.Active(w, cls) || CreatureRules.ClassLevel(state, cls) <= 0) return null;
        var known = w.Resources.TwoDA(Table(w, "cls_psbk", cls));
        int level = Math.Min(CreatureRules.ClassLevel(state, cls) + PrcPsionics.PrestigeLevels(w, state, cls), known.RowCount);
        if (level <= 0) return null;
        int most = known.GetInt(level - 1, "MaxPowerLevel", 0);
        int Left(int list, int allowed) =>
            Math.Max(0, allowed + PrcPsionics.Read(w, owner, ListName + list + Modifier) - PrcPsionics.Read(w, owner, ListName + list + TotalKnown));
        int own = Left(cls, known.GetInt(level - 1, "PowersKnown", 0) + 2 * Ranks(w, state, PowerKnowledge1(cls)));
        int expanded = Left(ExpandedList, Ranks(w, state, ExpandedKnowledge1));
        int epic = Left(EpicList, Ranks(w, state, EpicExpandedKnowledge1));

        var have = CreatureRules.AllFeats(w, owner).Concat(state.Feats).ToHashSet();
        var list = w.Resources.TwoDA(Table(w, "cls_psipw", cls));
        var feats = w.Resources.TwoDA("feat");
        var spells = w.Resources.TwoDA("spells");
        var choices = new List<PrcPsiChoice>();
        for (int row = 0; row < list.RowCount; row++)
        {
            int spell = list.GetInt(row, "SpellID", -1), at = list.GetInt(row, "Level", -1);
            if (spell <= 0 || spell >= spells.RowCount || at is < 1 or > 9 || at > most) continue;
            int feat = list.GetInt(row, "FeatID", -1), granted = list.GetInt(row, "IPFeatID", -1);
            if (granted <= 0 || (feat > 0 && have.Contains(feat)) || have.Contains(granted)) continue;
            bool outside = list.GetInt(row, "Exp", 0) != 0 || (feat > 0 && !Prerequisites(feats, feat, have));
            // An outside power needs a free Expanded Knowledge choice, below the highest level unless it is the epic one.
            bool open = outside ? (expanded > 0 && at <= most - 1) || epic > 0 : own > 0 || (expanded > 0 && at <= most - 1) || epic > 0;
            if (open) choices.Add(new PrcPsiChoice(row, spell, at, outside));
        }
        return new PrcPsiOffer(own, expanded, epic, most, choices);
    }

    /// <summary>CheckPowerPrereqs: every feat the power's feat row asks for (PRC reads the "or" columns as needed too).</summary>
    static bool Prerequisites(Aurora.Formats.TwoDA feats, int feat, HashSet<int> have)
    {
        if (feat >= feats.RowCount) return true;
        foreach (var column in new[] { "PREREQFEAT1", "PREREQFEAT2", "OrReqFeat0", "OrReqFeat1", "OrReqFeat2", "OrReqFeat3", "OrReqFeat4" })
            if (feats.GetInt(feat, column, -1) is >= 0 and var need && !have.Contains(need)) return false;
        return true;
    }

    /// <summary>
    /// Which list each chosen power is learnt into (the class's own, or Expanded Knowledge), taken in the order chosen as
    /// PRC's window does: an outside power uses Expanded Knowledge, an own one only once the class's own choices are gone.
    /// Null when the choices don't fit.
    /// </summary>
    public static List<(PrcPsiChoice Power, int List)>? Fit(PrcPsiOffer offer, IReadOnlyList<int> chosen)
    {
        int own = offer.Own, expanded = offer.Expanded, epic = offer.Epic;
        var result = new List<(PrcPsiChoice, int)>();
        // Outside powers first: they have nowhere else to go.
        var powers = new List<PrcPsiChoice>();
        foreach (int spell in chosen)
        {
            if (offer.Choices.FirstOrDefault(p => p.Spell == spell) is not { Spell: > 0 } power || powers.Contains(power)) return null;
            powers.Add(power);
        }
        foreach (var p in powers.OrderBy(p => p.Outside ? 0 : 1).ThenBy(p => p.Level))
        {
            if (!p.Outside && own > 0) { own--; result.Add((p, 0)); }
            else if (expanded > 0 && p.Level <= offer.MaxLevel - 1) { expanded--; result.Add((p, ExpandedList)); }
            else if (epic > 0) { epic--; result.Add((p, EpicList)); }
            else return null;
        }
        return result;
    }

    /// <summary>Learns the powers (spells of the class's list) if they fit what is left; false and nothing learnt otherwise.</summary>
    public static bool Learn(World w, Creature c, int cls, IReadOnlyList<int> chosen)
    {
        if (chosen.Count == 0) return true;
        if (Offer(w, c, c, cls) is not { } offer || Fit(offer, chosen) is not { } fit || Skin(w, c) is not { } skin) return false;
        var list = w.Resources.TwoDA(Table(w, "cls_psipw", cls));
        foreach (var (power, into) in fit)
        {
            string name = ListName + (into < 0 ? into : cls), array = name + LevelArray + c.TotalLevel;
            // persistant_array_*: the array's variable holds its size plus one, the entries are strings.
            int size = Math.Max(0, PrcPsionics.Read(w, c, array) - 1);
            PrcPsionics.WriteText(w, c, array + "_" + size, power.Spell.ToString(System.Globalization.CultureInfo.InvariantCulture));
            PrcPsionics.Write(w, c, array, size + 2);
            PrcPsionics.Write(w, c, name + TotalKnown, PrcPsionics.Read(w, c, name + TotalKnown) + 1);
            foreach (var column in new[] { "IPFeatID", "IPFeatID2" })
                if (list.GetInt(power.Row, column, -1) is > 0 and var ip) Grant(w, skin, ip);
        }
        return true;
    }

    /// <summary>GetPCSkin: the worn skin, else the one carried, else a new one, worn.</summary>
    internal static Item? Skin(World w, Creature c)
    {
        if (c.Equipment.GetValueOrDefault(EquipSlot.CreatureArmour) is { } worn) return worn;
        var carried = c.Inventory.FirstOrDefault(i => string.Equals(i.Tag, SkinResRef, StringComparison.OrdinalIgnoreCase))
            ?? w.Inventory.CreateOn(SkinResRef, c, 1, "");
        if (carried == null) return null;
        carried.Droppable = false;
        return w.Inventory.Equip(c, carried, SlotCreatureArmour) ? carried : null;
    }

    internal static void Grant(World w, Item skin, int ip)
    {
        if (skin.Properties.Any(p => p.Type == NwRules.IpBonusFeat && p.SubType == ip)) return;
        var def = w.Resources.TwoDA("itempropdef");
        w.System<EffectSystem>().AddItemProperty(skin, new ItemProperty
        {
            Type = NwRules.IpBonusFeat, SubType = ip, CostTable = def.GetInt(NwRules.IpBonusFeat, "CostTableResRef", -1),
            CostTableValue = -1, Param1 = -1, Param1Value = -1, OnItem = true,
        }, DurationPermanent, 0);
    }

    const int DurationPermanent = 2;

    /// <summary>A power as the level-up window and the book name it.</summary>
    public static string Name(World w, int spell) =>
        ProgressionRules.StripColors(w.Resources.TlkString((uint)w.Resources.TwoDA("spells").GetInt(spell, "Name", 0)));
}
