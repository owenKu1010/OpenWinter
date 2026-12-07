using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The core of relics (request 568; Magic Item Compendium, relics; design 設計-聖物系統.md). A relic is an item that carries its god's
/// power: its base effect works for anyone whose alignment is the god's or one step from it (<see cref="ForkDeity.Near"/>), and its relic
/// powers (one or two tiers) work only for a worshipper who has made the divine connection. Tabletop rules only; the classic rules leave every
/// item as it is.
/// <para>Items: local string <see cref="RelicLocal"/> (the relic's code, marks the item), <see cref="DeityLocal"/> (its god; else fork_relic.2da Deity),
/// <see cref="TierLocal"/> (the tier open now, kept by the engine). Each item property is put in a group by its tag: <see cref="BaseTag"/>,
/// <see cref="Tier1Tag"/>, <see cref="Tier2Tag"/>; a group that isn't open is switched off the way a suppressed item is (ItemPropertyEffects).
/// A tier's slot level and character level come from item locals OW_RELIC_SLOT1/2 and OW_RELIC_MINHD1/2, else fork_relicpower.2da
/// (Relic, Tier, SlotLevel, MinHD; MinHD missing is twice the slot level less one).</para>
/// <para>The connection: <see cref="OpenConnection"/> gives up one spell slot of the tier's level (a divine caster; a paladin only a slot of
/// level 4 or more). The slot is kept: it stays out of the class's slots, preparing doesn't bring it back, until a rest (<see cref="Rest"/>). The list
/// is the creature's local string <see cref="ReserveLocal"/>, so it is saved with the character. A character with the feat ZH_TrueBeliever whose level
/// reaches the tier's MinHD has the connection without giving up a slot. A higher tier gives every lower one.</para>
/// </summary>
public static class ForkRelic
{
    public const string RelicLocal = "OW_RELIC", DeityLocal = "OW_RELIC_DEITY", TierLocal = "OW_RELIC_TIER_OPEN", ReserveLocal = "OW_RELIC_RESERVE";
    public const string BaseTag = "OW_RELIC_BASE", Tier1Tag = "OW_RELIC_T1", Tier2Tag = "OW_RELIC_T2";
    public const string RelicTable = "fork_relic", PowerTable = "fork_relicpower", TrueBelieverLabel = "ZH_TrueBeliever", ChangedEvent = "OW_ON_RELIC_CHANGE";
    const int ClassPaladin = 6, MaxTiers = 3;

    public static bool IsRelic(Item item) => item.Locals.Strings.GetValueOrDefault(RelicLocal, "").Length > 0;

    // ---- the True Believer's daily bonus

    public const string DayLocal = "OW_TB_DAY", BonusMark = "OW_TRUE_BELIEVER";

    /// <summary>
    /// A True Believer's boon (Complete Divine, Perfect Divine Power; MIC): once a day +2 insight on one saving throw. Gives the day's
    /// one-time save bonus (ForkOnceEffect.SaveOnce, spent on the first save it turns into a success) unless today's was given; yesterday's unused one goes.
    /// Returns whether a new one was given.
    /// </summary>
    public static bool GrantDaily(World w, Creature c)
    {
        int today = (int)(w.Clock.TotalMs / (24 * w.Clock.HourMs));
        if (c.Locals.Ints.TryGetValue(DayLocal, out int day) && day == today) return false;
        var fx = w.System<EffectSystem>();
        foreach (var old in c.Effects.Where(e => e.Strings.Length > 2 && e.Strings[2] == BonusMark).ToList()) fx.Remove(c, old);
        var e = ForkOnceEffect.SaveOnce(w, 2);
        e.Strings[2] = BonusMark;
        fx.Apply(e, EffectConstants.Of(w).Permanent, c, 0);
        c.Locals.Ints[DayLocal] = today;
        return true;
    }

    // ---- reservations

    public static List<(int Ci, int Level, uint Item)> Reservations(Creature c)
    {
        var list = new List<(int, int, uint)>();
        if (!c.Locals.Strings.TryGetValue(ReserveLocal, out var s) || s.Length == 0) return list;
        foreach (var part in s.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var f = part.Split(':');
            if (f.Length == 3 && int.TryParse(f[0], out int ci) && int.TryParse(f[1], out int level) && uint.TryParse(f[2], System.Globalization.NumberStyles.HexNumber, null, out uint id))
                list.Add((ci, level, id));
        }
        return list;
    }

    static void Save(Creature c, List<(int Ci, int Level, uint Item)> list)
    {
        if (list.Count == 0) c.Locals.Strings.Remove(ReserveLocal);
        else c.Locals.Strings[ReserveLocal] = string.Join(';', list.Select(r => $"{r.Ci}:{r.Level}:{r.Item:X}"));
    }

    /// <summary>Slots of a spell level the creature's relics keep (what the class can't use today).</summary>
    public static int Reserved(Creature c, int classIndex, int level)
    {
        if (!c.Locals.Strings.TryGetValue(ReserveLocal, out var s) || s.Length == 0) return 0;
        return Reservations(c).Count(r => r.Ci == classIndex && r.Level == level);
    }

    /// <summary>A rest gives every kept slot back (and the connections end with the day).</summary>
    public static void Rest(World w, Creature c)
    {
        if (!c.Locals.Strings.Remove(ReserveLocal)) return;
        Refresh(w, c);
    }

    // ---- the relic

    public static string DeityOf(World w, Item item)
    {
        if (item.Locals.Strings.GetValueOrDefault(DeityLocal, "") is { Length: > 0 } own) return own;
        var t = w.Resources.TwoDA(RelicTable);
        string code = item.Locals.Strings.GetValueOrDefault(RelicLocal, "");
        for (int r = 0; r < t.RowCount; r++)
            if (string.Equals(t.Get(r, "Relic"), code, StringComparison.OrdinalIgnoreCase)) return t.Get(r, "Deity");
        return "";
    }

    /// <summary>The tiers of a relic: slot level and the character level a True Believer needs (index 0 is tier 1).</summary>
    public static List<(int Slot, int MinHd)> Tiers(World w, Item item)
    {
        var res = new List<(int, int)>();
        var t = w.Resources.TwoDA(PowerTable);
        string code = item.Locals.Strings.GetValueOrDefault(RelicLocal, "");
        for (int n = 1; n <= MaxTiers; n++)
        {
            int slot = item.Locals.Ints.GetValueOrDefault("OW_RELIC_SLOT" + n), hd = item.Locals.Ints.GetValueOrDefault("OW_RELIC_MINHD" + n);
            if (slot <= 0)
                for (int r = 0; r < t.RowCount; r++)
                    if (string.Equals(t.Get(r, "Relic"), code, StringComparison.OrdinalIgnoreCase) && t.GetInt(r, "Tier", 0) == n)
                    {
                        slot = t.GetInt(r, "SlotLevel", 0);
                        hd = t.GetInt(r, "MinHD", 0);
                        break;
                    }
            if (slot <= 0) break;
            res.Add((slot, hd > 0 ? hd : 2 * slot - 1));
        }
        return res;
    }

    public static bool Pnp(World w) => Combat.ForkClassRules.Pnp(w);

    /// <summary>Whether the creature worships the relic's god (the name on the character is the same deity).</summary>
    public static bool Worships(World w, Creature c, Item item)
    {
        int god = ForkDeity.Find(w, DeityOf(w, item));
        return god >= 0 && ForkDeity.Find(w, c.Deity) == god;
    }

    /// <summary>Whether the base effect works for the creature: its alignment is the god's or one step from it.</summary>
    public static bool BaseWorks(World w, Creature c, Item item) => ForkDeity.Near(w, c, DeityOf(w, item));

    public static bool TrueBeliever(World w, Creature c)
    {
        int feat = w.Resources.TwoDA("feat").Find("LABEL", TrueBelieverLabel);
        return feat >= 0 && CreatureRules.HasFeat(w, c, feat, ignoreUses: true);
    }

    /// <summary>The highest tier the creature has the connection for (0 none): a kept slot of the tier's level or more, or the True Believer's level.</summary>
    public static int OpenTier(World w, Creature c, Item item)
    {
        if (!Worships(w, c, item)) return 0;
        if (item.Locals.Ints.GetValueOrDefault(ForkRelicEffects.ShutLocal) > w.GameTime) return 0;   // request 651: shut for a while
        var tiers = Tiers(w, item);
        var kept = Reservations(c).Where(r => r.Item == item.Id).ToList();
        bool believer = tiers.Count > 0 && TrueBeliever(w, c);
        int open = 0;
        for (int t = 1; t <= tiers.Count; t++)
            if (kept.Any(r => r.Level >= tiers[t - 1].Slot) || believer && c.TotalLevel >= tiers[t - 1].MinHd) open = t;
        return open;
    }

    /// <summary>0 off, 1 the base effect only, 2 tier 1, 3 tier 2 (the relic powers take the base effect only if it works for the alignment).</summary>
    public static int State(World w, Creature c, Item item)
    {
        if (!IsRelic(item) || !Pnp(w)) return 0;
        int tier = OpenTier(w, c, item);
        return tier > 0 ? 1 + tier : BaseWorks(w, c, item) ? 1 : 0;
    }

    public static Creature? Holder(World w, Item item) => w.Get<Creature>(item.Possessor);

    /// <summary>State for whoever carries the item (0 when nobody does).</summary>
    public static int State(World w, Item item) => Holder(w, item) is { } c ? State(w, c, item) : 0;

    // ---- connection

    /// <summary>
    /// Opens the connection for a tier: with True Believer and the level, nothing is given up; otherwise one slot of the tier's level in the
    /// class at <paramref name="classIndex"/> is kept. A higher tier already open stays. False (nothing changed) when the creature doesn't worship the
    /// god, the item isn't a relic of that tier, the class can't, or it has no slot to give.
    /// </summary>
    public static bool OpenConnection(World w, Creature c, Item item, int tier, int classIndex)
    {
        if (!Pnp(w) || !IsRelic(item) || !Worships(w, c, item)) return false;
        var tiers = Tiers(w, item);
        if (tier < 1 || tier > tiers.Count) return false;
        if (OpenTier(w, c, item) >= tier) return true;
        if (classIndex < 0 || classIndex >= c.Classes.Count) return false;
        int cls = c.Classes[classIndex].Class, slot = tiers[tier - 1].Slot;
        var classes = w.Resources.TwoDA("classes");
        if (classes.GetInt(cls, "Arcane") != 0 || classes.Get(cls, "SpellGainTable") is not { Length: > 0 } g || g == "****") return false;
        if (cls == ClassPaladin && slot < 4) return false;
        int total = CreatureRules.SpellSlots(w, c, cls, slot);
        if (total <= 0) return false;
        bool prepared = CreatureRules.MemorizesSpells(w, cls);
        int before = prepared ? 0 : CreatureRules.SlotsLeft(w, c, classIndex, slot);
        if (!prepared && before <= 0) return false;
        var list = Reservations(c);
        // A lower tier kept earlier for this item gives way to the new one.
        foreach (var old in list.Where(r => r.Item == item.Id).ToList()) Release(w, c, list, old);
        total = CreatureRules.SpellSlots(w, c, cls, slot);
        if (total <= 0) return false;
        list.Add((classIndex, slot, item.Id));
        Save(c, list);
        if (prepared)
        {
            // The slot goes out of the memorised list: an empty one first, else the last.
            var mem = c.Classes[classIndex].Memorized[slot];
            int newTotal = CreatureRules.SpellSlots(w, c, cls, slot);
            while (mem.Count > newTotal)
            {
                int i = mem.FindLastIndex(m => m.Spell < 0);
                mem.RemoveAt(i >= 0 ? i : mem.Count - 1);
            }
        }
        else c.SpellSlotsLeft[(classIndex, slot)] = Math.Max(0, before - 1);
        Refresh(w, c);
        return true;
    }

    static void Release(World w, Creature c, List<(int Ci, int Level, uint Item)> list, (int Ci, int Level, uint Item) r)
    {
        int cls = c.Classes[r.Ci].Class;
        bool prepared = CreatureRules.MemorizesSpells(w, cls);
        int left = prepared ? 0 : CreatureRules.SlotsLeft(w, c, r.Ci, r.Level);
        list.Remove(r);
        Save(c, list);
        if (!prepared) c.SpellSlotsLeft[(r.Ci, r.Level)] = left + 1;   // the kept slot comes back unused
    }

    /// <summary>Ends the creature's connection for the item; the kept slot comes back unused.</summary>
    public static bool Close(World w, Creature c, Item item)
    {
        var list = Reservations(c);
        var mine = list.Where(r => r.Item == item.Id).ToList();
        if (mine.Count == 0) return false;
        foreach (var r in mine) Release(w, c, list, r);
        Refresh(w, c);
        return true;
    }

    // ---- groups

    /// <summary>Puts the item's property groups right for whoever carries it, and tells a script when the open tier changed.</summary>
    public static void Refresh(World w, Item item)
    {
        if (!IsRelic(item)) return;
        var holder = Holder(w, item);
        bool pnp = Pnp(w);
        int tier = pnp && holder != null ? OpenTier(w, holder, item) : 0;
        bool baseOn = !pnp || holder != null && BaseWorks(w, holder, item);
        bool whole = ForkItemSuppression.Suppressed(w, item);
        foreach (var p in item.Properties)
        {
            bool on = p.Tag switch
            {
                BaseTag => baseOn,
                Tier1Tag => pnp && tier >= 1 || !pnp,
                Tier2Tag => pnp && tier >= 2 || !pnp,
                _ => true,
            };
            if (p.Tag is not (BaseTag or Tier1Tag or Tier2Tag) || whole) continue;
            if (on) ItemPropertyEffects.Restore(p); else ItemPropertyEffects.Suppress(p);
        }
        int was = item.Locals.Ints.GetValueOrDefault(TierLocal, -1);
        if (was != tier)
        {
            item.Locals.Ints[TierLocal] = tier;
            if (was >= 0 || tier > 0)
                Nwnx.NwnxEvent.Begin(w, ChangedEvent, holder)?.AddObject("ITEM", item.Id).Add("TIER", tier).Add("STATE", holder != null ? State(w, holder, item) : 0).Fire();
            w.MarkChanged(item);
        }
    }

    /// <summary>Every relic the creature carries.</summary>
    public static void Refresh(World w, Creature c)
    {
        foreach (var item in c.Inventory.ToList()) Refresh(w, item);
        foreach (var item in c.Equipment.Values.ToList()) Refresh(w, item);
    }
}

/// <summary>Keeps the relics in the world right as gods, alignments, gear and the day change (within a second); finds new ones every half minute.</summary>
public sealed class ForkRelicSystem : IWorldSystem
{
    readonly World _world;
    readonly HashSet<uint> _items = new();
    float _tick, _belief, _rescan = 30f;

    public ForkRelicSystem(World world) { _world = world; }
    public int Order => 57;

    public void Step(float dt)
    {
        if ((_rescan += dt) >= 30f)
        {
            _rescan = 0;
            foreach (var o in _world.AllObjects) if (o is Item i && ForkRelic.IsRelic(i)) _items.Add(i.Id);
        }
        if ((_belief += dt) >= 6f)
        {
            _belief = 0;
            if (ForkRelic.Pnp(_world))
                foreach (var o in _world.AllObjects)
                    if (o is Creature c && c.IsPC && !c.IsDead && ForkRelic.TrueBeliever(_world, c)) ForkRelic.GrantDaily(_world, c);
        }
        if (_items.Count == 0 || (_tick += dt) < 1f) return;
        _tick = 0;
        foreach (uint id in _items.ToList())
        {
            if (_world.Get<Item>(id) is not { } item || !ForkRelic.IsRelic(item)) { _items.Remove(id); continue; }
            ForkRelic.Refresh(_world, item);
        }
    }
}
