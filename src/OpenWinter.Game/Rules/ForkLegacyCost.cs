using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 697: the personal costs of a legacy item one unearthed (Weapons of Legacy ch.1 and 4; fork_legacy_cost.2da, tables 4-1 to
/// 4-10, read by <see cref="LegacyDiscovery.Tables"/>). A cost is paid at once on reaching its level, once the ritual of that tier is
/// done; it is the character's for good, with or without the item, until the item is given up (<see cref="Abandon"/>) or destroyed,
/// when everything comes back. What can't be paid (no slot of that spell level, too few points) stops the legacy at the level before.
///
/// The numbers are kept on the character (<c>OW_LEGCOST_*</c>), so nothing dispels them; PRC8's own legacy items keep charging their
/// costs by their own scripts and never come here.
/// </summary>
public static class ForkLegacyCost
{
    public const string TableLocal = "OW_LEGCOST_TABLE", ItemLocal = "OW_LEGCOST_ITEM", OwnerLocal = "OW_LEGCOST_OWNER";
    public const string WhichSave = "OW_LEGCOST_WHICH", PaidLocal = "OW_LEGCOST_PAID", StuckLocal = "OW_LEGCOST_STUCK";
    public const string AttackLocal = "OW_LEGCOST_ATK", SaveLocal = "OW_LEGCOST_SAV", OneSaveLocal = "OW_LEGCOST_ONE", SkillLocal = "OW_LEGCOST_SKL";
    public const string CasterLocal = "OW_LEGCOST_CL", ManifesterLocal = "OW_LEGCOST_ML", HpLocal = "OW_LEGCOST_HP", PointsLocal = "OW_LEGCOST_PP";
    /// <summary>Per spell level: the class (classes.2da row + 1) one slot of that level is gone from.</summary>
    public const string SlotLocal = "OW_LEGCOST_SLOT";
    /// <summary>Skill points taken from the unspent ones, and (per skill row) ranks taken.</summary>
    public const string UnspentLocal = "OW_LEGCOST_SKU", RankLocal = "OW_LEGCOST_SK_";
    const string Prefix = "OW_LEGCOST";
    const string SkillPointsField = "SkillPoints";

    static int Of(Creature c, string name) => c.Locals.Ints.Count == 0 ? 0 : c.Locals.Ints.GetValueOrDefault(name);

    public static bool Has(Creature c) => c.Locals.Strings.ContainsKey(TableLocal);
    public static int PaidLevel(Creature c) => Of(c, PaidLocal);

    // ------------------------------------------------------------------ what the rules read

    public static int Attack(Creature c) => Of(c, AttackLocal);
    public static int Save(Creature c, int save) => Of(c, SaveLocal) + (Of(c, WhichSave) == save ? Of(c, OneSaveLocal) : 0);
    public static int Skill(Creature c) => Of(c, SkillLocal);
    public static int CasterLevel(Creature c) => Of(c, CasterLocal);
    public static int ManifesterLevel(Creature c) => Of(c, ManifesterLocal);
    public static int HitPoints(Creature c) => Of(c, HpLocal);
    public static int PowerPoints(Creature c) => Of(c, PointsLocal);
    public static int SlotsLost(Creature c, int cls, int level) => Of(c, SlotLocal + level) == cls + 1 ? 1 : 0;

    /// <summary>Whether an ability coming at that level may wake: everything up to it has been paid for (or the item charges no cost here).</summary>
    public static bool Allows(World w, Creature c, Item item, int level) =>
        !c.Locals.Strings.TryGetValue(ItemLocal, out var uuid) || item.Locals.Strings.GetValueOrDefault(OwnerLocal, "").Length == 0
        || uuid != Uuid(w, item) || PaidLevel(c) >= Math.Min(level, c.TotalLevel);

    static string Uuid(World w, GameObject o) => w.System<Persistence.PersistenceSystem>().GetUuid(o);

    // ------------------------------------------------------------------ taking them on and paying

    /// <summary>
    /// The item becomes the character's legacy with that table's costs; <paramref name="oneSave"/> (1 Fortitude, 2 Reflex, 3 Will) is
    /// the save a table with a single-save column lowers. Pays what is due now. "" or why not.
    /// </summary>
    public static string Begin(World w, Creature c, Item item, string table, int oneSave = 0)
    {
        if (Has(c)) return "You already have a legacy item.";
        var found = LegacyDiscovery.Tables(w).FirstOrDefault(x => x.Code == table);
        if (found == null) return "Choose a table of personal costs.";
        if (found.Levels.Any(l => l.OneSave > 0) && oneSave is < 1 or > 3) return "Choose the saving throw the cost falls on.";
        c.Locals.Strings[TableLocal] = table;
        c.Locals.Strings[ItemLocal] = Uuid(w, item);
        item.Locals.Strings[OwnerLocal] = Uuid(w, c);
        c.Locals.Ints[WhichSave] = oneSave;
        c.Locals.Ints[PaidLocal] = LegacyDiscovery.FirstLevel - 1;
        c.Locals.Touch(TableLocal);
        c.Locals.Touch(ItemLocal);
        item.Locals.Touch(OwnerLocal);
        Update(w, c);
        return "";
    }

    /// <summary>The highest level costs are due for: the character's, held to the tiers whose ritual is done.</summary>
    static int Due(World w, Creature c)
    {
        bool Done(int feat) => CreatureRules.HasFeat(w, c, feat, ignoreUses: true);
        int most = Done(LegacyWeapons.FeatGreater) ? LegacyDiscovery.LastLevel : Done(LegacyWeapons.FeatLesser) ? 16 : Done(LegacyWeapons.FeatLeast) ? 10 : 0;
        return Math.Min(c.TotalLevel, most);
    }

    /// <summary>Pays every level now due, in order. False when one can't be paid (the character is told once).</summary>
    public static bool Update(World w, Creature c)
    {
        if (!c.Locals.Strings.TryGetValue(TableLocal, out var code)) return true;
        int due = Due(w, c);
        if (PaidLevel(c) >= due) return true;
        var table = LegacyDiscovery.Tables(w).FirstOrDefault(x => x.Code == code);
        if (table == null) return true;
        bool changed = false, all = true;
        for (int level = PaidLevel(c) + 1; level <= due; level++)
        {
            var row = table.Levels.FirstOrDefault(l => l.Level == level);
            if (row != null && !Pay(w, c, row))
            {
                all = false;
                if (Of(c, StuckLocal) != level)
                {
                    Keep(c, StuckLocal, level);
                    w.Output?.SendMessage(c, "You can't pay your legacy's next price: it wakes no further until you can.");
                }
                break;
            }
            Keep(c, PaidLocal, level);
            changed = true;
        }
        if (changed)
        {
            CreatureRules.SyncHitPoints(w, c);
            w.MarkChanged(c);
        }
        return all;
    }

    static void Keep(Creature c, string name, int value)
    {
        if (value == 0) c.Locals.Ints.Remove(name); else c.Locals.Ints[name] = value;
        c.Locals.Touch(name);
    }

    /// <summary>The class that loses the slot: the one with most slots of that spell level; -1 when none has one.</summary>
    static int SlotClass(World w, Creature c, int level) =>
        c.Classes.Select((k, i) => (k.Class, Slots: Math.Max(Math.Max(CreatureRules.SpellSlots(w, c, k.Class, level), Prepared(w, c, k.Class, level).Count),
                ForkRaceWords.NewBook(w, c, k.Class) != null ? ForkRaceWords.FreeSlots(w, c, i, level) : 0))).Where(x => x.Slots > 0)
            .OrderByDescending(x => x.Slots).Select(x => x.Class).DefaultIfEmpty(-1).First();

    /// <summary>What a PRC8 prepared book of the class has put in its slots of the level (its spellbook ids), in slot order.</summary>
    static List<int> Prepared(World w, Creature c, int cls, int level)
    {
        var ids = new List<int>();
        if (level < 1 || !CreatureRules.MemorizesSpells(w, cls)) return ids;
        for (int slot = 0; slot < PreparedSlotsRead; slot++)
            if (int.TryParse(PrcPsionics.ReadText(w, c, $"Spellbook{level}_{cls}_{slot}"), out int id) && id > 0) ids.Add(id);
        return ids;
    }

    /// <summary>More than any book has slots of one level.</summary>
    const int PreparedSlotsRead = 32;

    /// <summary>
    /// Request 775 (2): a PRC8 prepared book counts casts by spell (NewSpellbookMem_class_id), so the slot lost to a legacy comes
    /// out of the prepared spell of that level with the most casts left (of equals, the one in the later slot).
    /// </summary>
    public static void TakeFromPrepared(World w, Creature c)
    {
        foreach (var cl in c.Classes)
            for (int level = 1; level <= 9; level++)
            {
                if (SlotsLost(c, cl.Class, level) <= 0) continue;
                int best = 0, most = 0;
                foreach (int id in Prepared(w, c, cl.Class, level))
                    if (int.TryParse(PrcPsionics.ReadText(w, c, $"NewSpellbookMem_{cl.Class}_{id}"), out int left) && left > 0 && left >= most)
                        (best, most) = (id, left);
                if (best > 0) PrcPsionics.WriteText(w, c, $"NewSpellbookMem_{cl.Class}_{best}", (most - 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
    }

    /// <summary>
    /// Request 760: PRC8 keeps a spontaneous book's casts left itself and fills them at a rest, so the slot lost to a legacy is taken
    /// from them a little after the rest. A PRC8 prepared book: <see cref="TakeFromPrepared"/>.
    /// </summary>
    public static void Rested(World w, Creature c)
    {
        if (!Has(c)) return;
        w.After(RestDelay, () =>
        {
            if (c.IsDestroyed) return;
            TakeFromPrepared(w, c);
            for (int level = 1; level <= 9; level++)
            {
                int ci = -1;
                for (int i = 0; i < c.Classes.Count; i++) if (SlotsLost(c, c.Classes[i].Class, level) > 0) ci = i;
                if (ci < 0 || ForkRaceWords.NewBook(w, c, c.Classes[ci].Class) is not { } book) continue;
                int left = ForkRaceWords.FreeSlots(w, c, ci, level);
                if (left > 0) PrcPsionics.WriteText(w, c, $"{book}_{level}", (left - 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
        });
    }

    public const double RestDelay = 6.0;

    static int UnspentPoints(Creature c) => (int)c.Template.GetInt(SkillPointsField);

    static bool Pay(World w, Creature c, LegacyDiscovery.CostLevel row)
    {
        int slotClass = row.SpellSlot > 0 ? SlotClass(w, c, row.SpellSlot) : -1;
        if (row.SpellSlot > 0 && slotClass < 0) return false;
        if (row.SkillPoints > 0 && UnspentPoints(c) + c.Skills.Sum() < row.SkillPoints) return false;
        if (row.PowerPoints > 0 && Math.Max(ForkPsionics.MaxPoints(w, c), PrcPsionics.MaxPoints(w, c)) < row.PowerPoints) return false;

        if (slotClass >= 0) Keep(c, SlotLocal + row.SpellSlot, slotClass + 1);
        if (row.SkillPoints > 0) TakeSkillPoints(c, row.SkillPoints);
        // these say the whole penalty from that level on; an empty cell leaves it as it was
        foreach (var (name, total) in new[]
                 { (AttackLocal, row.Attack), (SaveLocal, row.Save), (OneSaveLocal, row.OneSave), (SkillLocal, row.Skill), (CasterLocal, row.CasterLevel), (ManifesterLocal, row.ManifesterLevel) })
            if (total > 0) Keep(c, name, total);
        if (row.HitPoints > 0) Keep(c, HpLocal, Of(c, HpLocal) + row.HitPoints);
        if (row.PowerPoints > 0) Keep(c, PointsLocal, Of(c, PointsLocal) + row.PowerPoints);
        return true;
    }

    /// <summary>Unspent points first, then ranks, from the highest skill each time.</summary>
    static void TakeSkillPoints(Creature c, int points)
    {
        int unspent = Math.Min(points, UnspentPoints(c));
        if (unspent > 0)
        {
            c.Template.SetWord(SkillPointsField, (ushort)(UnspentPoints(c) - unspent));
            Keep(c, UnspentLocal, Of(c, UnspentLocal) + unspent);
        }
        for (int left = points - unspent; left > 0; left--)
        {
            int best = 0;
            for (int s = 1; s < c.Skills.Length; s++) if (c.Skills[s] > c.Skills[best]) best = s;
            if (c.Skills[best] <= 0) break;
            c.Skills[best]--;
            Keep(c, RankLocal + best, Of(c, RankLocal + best) + 1);
        }
    }

    // ------------------------------------------------------------------ getting them back

    /// <summary>The legacy is over (given up, or its item destroyed): every cost comes back. The ritual's price does not.</summary>
    public static void Abandon(World w, Creature c)
    {
        if (!Has(c)) return;
        if (Of(c, UnspentLocal) is > 0 and var unspent) c.Template.SetWord(SkillPointsField, (ushort)(UnspentPoints(c) + unspent));
        for (int s = 0; s < c.Skills.Length; s++) c.Skills[s] += Of(c, RankLocal + s);
        if (w.System<Persistence.PersistenceSystem>().ByUuid(c.Locals.Strings.GetValueOrDefault(ItemLocal, "")) is Item item)
        {
            item.Locals.Strings.Remove(OwnerLocal);
            item.Locals.Touch(OwnerLocal);
        }
        foreach (var name in c.Locals.Ints.Keys.Where(k => k.StartsWith(Prefix, StringComparison.Ordinal)).ToList()) Keep(c, name, 0);
        foreach (var name in new[] { TableLocal, ItemLocal })
        {
            c.Locals.Strings.Remove(name);
            c.Locals.Touch(name);
        }
        CreatureRules.SyncHitPoints(w, c);
        w.MarkChanged(c);
    }

    /// <summary>An item is being destroyed: if it was someone's legacy and nothing carries its identity a moment later, the costs return.</summary>
    public static void ItemDestroyed(World w, Item item)
    {
        if (!item.Locals.Strings.TryGetValue(OwnerLocal, out var owner)) return;
        if (w.Inventory.Owner(item) is { Destroying: true }) return;   // leaving with its holder (a player logging out)
        string uuid = Uuid(w, item);
        w.After(1, () =>
        {
            var persistence = w.System<Persistence.PersistenceSystem>();
            if (persistence.ByUuid(uuid) is { IsDestroyed: false }) return;
            if (persistence.ByUuid(owner) is Creature { IsDestroyed: false } c && c.Locals.Strings.GetValueOrDefault(ItemLocal, "") == uuid)
            {
                Abandon(w, c);
                w.Output?.SendMessage(c, "Your legacy item is destroyed: what you paid for it comes back to you.");
            }
        });
    }
}
