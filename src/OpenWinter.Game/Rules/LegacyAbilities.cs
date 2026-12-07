using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 694: what a legacy item can do (传古武器; Weapons of Legacy), for PRC8's fixed items and for the ones a character unearths.
/// An item's abilities are its own locals (<see cref="CountLocal"/>, <see cref="AbilityLocal"/>i = row of fork_legacy_ability.2da,
/// <see cref="LevelLocal"/>i = character level it comes at, i from 1) or, without those, the rows of fork_legacy_item.2da with its tag.
/// An ability is open at that level once the ritual of its tier is done (feats 5300-5302). What a holder changed is kept on the item
/// too: <see cref="SwapLocal"/>i (the row it was exchanged for, plus 1), <see cref="ExtraLocal"/>i (one more use a day),
/// <see cref="UsedLocal"/>i (spent since the last rest); another holder starts as the book wrote the item.
///
/// Kinds: SPELL (activated by <see cref="Use"/>, or kept up when it has no uses a day), PROP (item properties on the legacy item),
/// FEAT (a bonus feat), SCRIPT (the module's <see cref="Event"/> with ROW and CODE; the engine does the codes <see cref="Handles"/> names), PRC (PRC8's own script gives it: only listed,
/// counted, given its extra use, and taken away when exchanged).
/// </summary>
public static partial class LegacyAbilities
{
    public const string ItemTable = "fork_legacy_item";
    public const string CountLocal = "OW_LEG_N", AbilityLocal = "OW_LEG_A", LevelLocal = "OW_LEG_L", ChoiceLocal = "OW_LEG_P";
    public const string SwapLocal = "OW_LEG_SWAP", ExtraLocal = "OW_LEG_EXTRA", UsedLocal = "OW_LEG_USED", HolderLocal = "OW_LEG_HOLDER";
    /// <summary>The tag of the item properties the engine puts on a legacy item.</summary>
    public const string PropertyTag = "OW_LEGACY";
    public const string Event = "OW_ON_LEGACY";
    public const int FeatFreeLesser = 27856, FeatFreeGreater = 27857, FeatSwap = 27859, FeatExtraUse = 27507;
    const string ChampionLabel = "LegacyChampion";
    const int Permanent = -1, MaxEnhancement = 5;

    /// <summary>One row of fork_legacy_ability.2da. PerDay: -1 always on, 0 at will.</summary>
    public sealed record Ability(int Row, string Label, string Name, string List, string Kind, string Param1, string Param2, int PerDay, int CasterLevel, int Dc, string Prop, string Desc);

    /// <summary>An ability of the holder's item. Max: -1 always on, 0 at will, else uses a day; Left: what is left of those.</summary>
    public sealed record Entry(int Index, Ability Ability, int Level, bool Open, int Max, int Left, bool Swapped, bool Extra);

    // ------------------------------------------------------------------ the data

    static string Cell(TwoDA t, int row, string column) => Array.IndexOf(t.Columns, column) >= 0 && t.Get(row, column) is { } s && s != "****" ? s.Trim() : "";

    public static Ability? Read(World w, int row)
    {
        var t = w.Resources.TwoDA(LegacyDiscovery.AbilityTable);
        if (row < 0 || row >= t.RowCount || Cell(t, row, "Label") is not { Length: > 0 } label) return null;
        string uses = Cell(t, row, "UsesPerDay");
        return new Ability(row, label, Cell(t, row, "Name") is { Length: > 0 } n ? n : label, Cell(t, row, "List").ToUpperInvariant(),
            Cell(t, row, "Kind").ToUpperInvariant(), Cell(t, row, "Param1"), Cell(t, row, "Param2"),
            int.TryParse(uses, out int day) ? day : Permanent, t.GetInt(row, "CL", 0), t.GetInt(row, "DC", 0), Cell(t, row, "Prop"), Cell(t, row, "Desc"));
    }

    /// <summary>The item's abilities as written: (index, ability row, level).</summary>
    public static List<(int Index, int Row, int Level)> Slots(World w, Item item)
    {
        var list = new List<(int, int, int)>();
        int own = item.Locals.Ints.GetValueOrDefault(CountLocal);
        if (own > 0)
        {
            for (int i = 1; i <= Math.Min(own, 64); i++)
                list.Add((i, item.Locals.Ints.GetValueOrDefault(AbilityLocal + i), item.Locals.Ints.GetValueOrDefault(LevelLocal + i)));
            return list;
        }
        if (item.Tag.Length == 0) return list;
        var t = w.Resources.TwoDA(ItemTable);
        for (int r = 0; r < t.RowCount; r++)
            if (Cell(t, r, "ItemTag").Equals(item.Tag, StringComparison.OrdinalIgnoreCase))
                list.Add((list.Count + 1, t.GetInt(r, "Ability", -1), t.GetInt(r, "LegacyLevel", 0)));
        return list;
    }

    /// <summary>The creature's legacy item: one it wears before one it carries; null when it has none.</summary>
    public static Item? ItemOf(World w, Creature c) =>
        c.Equipment.Values.FirstOrDefault(i => Slots(w, i).Count > 0) ?? c.Inventory.FirstOrDefault(i => Slots(w, i).Count > 0);

    static string Identity(World w, Creature c) => w.System<PersistenceSystem>().GetUuid(c);

    static bool Holds(World w, Creature c, Item item) => item.Locals.Strings.GetValueOrDefault(HolderLocal, "") == Identity(w, c);

    static int Changed(World w, Creature c, Item item, string name) => Holds(w, c, item) ? item.Locals.Ints.GetValueOrDefault(name) : 0;

    static void Keep(Item item, string name, int value)
    {
        if (value == 0) item.Locals.Ints.Remove(name); else item.Locals.Ints[name] = value;
        item.Locals.Touch(name);
    }

    static readonly string[] HolderPrefixes =
        [SwapLocal, ExtraLocal, UsedLocal, ChannelPick, CurativePick, EmpowerPick, QuickenPick, EmpowerUsed, QuickenUsed, SentLocal];

    /// <summary>Before something of this holder's is written: another's changes go, the book's item is back.</summary>
    static void TakeOver(World w, Creature c, Item item)
    {
        if (Holds(w, c, item)) return;
        foreach (var name in item.Locals.Ints.Keys.Where(k => HolderPrefixes.Any(p => k.StartsWith(p, StringComparison.Ordinal))).ToList())
            Keep(item, name, 0);
        foreach (var name in item.Locals.Floats.Keys.Where(k => k.StartsWith(AwayLocal, StringComparison.Ordinal)).ToList())
        {
            item.Locals.Floats.Remove(name);
            item.Locals.Touch(name);
        }
        item.Locals.Strings[HolderLocal] = Identity(w, c);
        item.Locals.Touch(HolderLocal);
    }

    // ------------------------------------------------------------------ listing

    public static int Tier(int level) => LegacyDiscovery.Tier(level);

    static bool RitualDone(World w, Creature c, int tier) => CreatureRules.HasFeat(w, c, LegacyWeapons.FeatLeast + tier - 1, ignoreUses: true);

    static bool IsOpen(World w, Creature c, int level) => c.TotalLevel + (MasterActive(w, c) ? 1 : 0) >= level && RitualDone(w, c, Tier(level));

    /// <summary>The abilities of the creature's legacy item, then those moved onto items it wears (Transfer Legacy).</summary>
    public static List<Entry> List(World w, Creature c)
    {
        var list = ItemOf(w, c) is { } item ? List(w, c, item) : [];
        list.AddRange(Lent(w, c).Select(x => x.Entry));
        return list;
    }

    static List<Entry> List(World w, Creature c, Item item)
    {
        var list = new List<Entry>();
        foreach (var (i, row, level) in Slots(w, item))
        {
            int swapped = Changed(w, c, item, SwapLocal + i);
            if (Read(w, swapped > 0 ? swapped - 1 : row) is not { } ability) continue;
            bool extra = Changed(w, c, item, ExtraLocal + i) > 0;
            int max = Commanded(ability) ? 0 : ability.PerDay <= 0 ? ability.PerDay : ability.PerDay + (extra ? 1 : 0);
            int left = max <= 0 ? max : Math.Max(0, max - Changed(w, c, item, UsedLocal + i));
            // PRC8's own ability is counted on its feat
            if (ability.Kind == "PRC" && int.TryParse(ability.Param1, out int feat) && max > 0 && CreatureRules.HasFeat(w, c, feat, ignoreUses: true))
                left = Math.Min(max, CreatureRules.RemainingFeatUses(w, c, feat));
            list.Add(new Entry(i, ability, level, IsOpen(w, c, level) && ForkLegacyCost.Allows(w, c, item, level) && (!IsMounted(item) || ability.Param1 == MountCode), max, left, swapped > 0, extra));
        }
        return list;
    }

    // ------------------------------------------------------------------ the champion's changes

    static int ChampionLevel(World w, Creature c)
    {
        int cls = w.Resources.TwoDA("classes").Find("Label", ChampionLabel);
        return cls >= 0 ? CreatureRules.ClassLevel(c, cls) : 0;
    }

    /// <summary>Whether one more change of this tier still fits: each of the class levels given allows one change, of its tier or a lower one.</summary>
    public static bool Fits(int classLevel, ReadOnlySpan<int> grantedAt, IEnumerable<int> madeTiers, int tier)
    {
        var tiers = madeTiers.Append(tier).ToList();
        for (int t = 1; t <= 3; t++)
        {
            int open = 0;
            for (int i = t - 1; i < grantedAt.Length; i++) if (classLevel >= grantedAt[i]) open++;
            if (tiers.Count(x => x >= t) > open) return false;
        }
        return true;
    }

    static readonly int[] SwapLevels = [2, 5, 10], ExtraLevels = [3, 6, 9];

    /// <summary>The list an exchanged ability is taken from: A (least), D (lesser), G (greater).</summary>
    public static string SwapList(int tier) => tier == 1 ? "A" : tier == 2 ? "D" : "G";

    /// <summary>The abilities of the holder's item that one of the champion's changes may still be made to.</summary>
    public static bool CanSwap(World w, Creature c, Entry e) => CreatureRules.HasFeat(w, c, FeatSwap, ignoreUses: true) && !e.Swapped && e.Index < LentIndex
        && Fits(ChampionLevel(w, c), SwapLevels, List(w, c).Where(x => x.Swapped).Select(x => Tier(x.Level)), Tier(e.Level));

    public static bool CanAddUse(World w, Creature c, Entry e) => CreatureRules.HasFeat(w, c, FeatExtraUse, ignoreUses: true) && !e.Extra && e.Max > 0 && e.Index < LentIndex
        && Fits(ChampionLevel(w, c), ExtraLevels, List(w, c).Where(x => x.Extra).Select(x => Tier(x.Level)), Tier(e.Level));

    /// <summary>What the champion may put in that ability's place; none when it can't be exchanged.</summary>
    public static List<Ability> Choices(World w, Creature c, int index)
    {
        var found = new List<Ability>();
        var list = List(w, c);
        if (list.FirstOrDefault(x => x.Index == index) is not { } e || !CanSwap(w, c, e)) return found;
        string wanted = SwapList(Tier(e.Level));
        var table = w.Resources.TwoDA(LegacyDiscovery.AbilityTable);
        for (int r = 0; r < table.RowCount; r++)
            if (Read(w, r) is { } a && a.List == wanted && (a.Kind == "PROP" || list.All(x => x.Ability.Row != r))) found.Add(a);
        return found;
    }

    /// <summary>Exchanges an ability for good. "" or why not.</summary>
    public static string Swap(World w, Creature c, int index, int row)
    {
        if (ItemOf(w, c) is not { } item || List(w, c, item).FirstOrDefault(x => x.Index == index) is not { } e) return "You have no such legacy ability.";
        if (!CanSwap(w, c, e)) return "You can't exchange that ability.";
        if (Read(w, row) is not { } wanted || wanted.List != SwapList(Tier(e.Level))) return "That ability can't take its place.";
        if (List(w, c, item).Any(x => x.Ability.Row == row && wanted.Kind != "PROP")) return "Your item has that ability already.";
        TakeOver(w, c, item);
        Keep(item, SwapLocal + index, row + 1);
        Keep(item, UsedLocal + index, 0);
        Apply(w, c);
        return "";
    }

    /// <summary>One more use a day of an ability, for good. "" or why not.</summary>
    public static string AddUse(World w, Creature c, int index)
    {
        if (ItemOf(w, c) is not { } item || List(w, c, item).FirstOrDefault(x => x.Index == index) is not { } e) return "You have no such legacy ability.";
        if (!CanAddUse(w, c, e)) return "You can't give that ability another use.";
        TakeOver(w, c, item);
        Keep(item, ExtraLocal + index, 1);
        if (e.Ability.Kind == "PRC" && int.TryParse(e.Ability.Param1, out int feat)) CreatureRules.AdjustFeatUses(w, c, feat, 1);
        w.MarkChanged(c);
        return "";
    }

    /// <summary>The extra uses a PRC8 legacy feat has from the champion.</summary>
    public static int ExtraFeatUses(World w, Creature c, int feat)
    {
        if (!HasChanges(c, w, out var item)) return 0;
        int n = 0;
        foreach (var (i, row, _) in Slots(w, item))
            if (Changed(w, c, item, ExtraLocal + i) > 0 && Changed(w, c, item, SwapLocal + i) == 0 && PrcFeat(w, row) == feat) n++;
        return n;
    }

    /// <summary>A PRC8 feat whose ability the holder exchanged away: it can't be used, and PRC8's scripts don't see it.</summary>
    public static bool Blocked(World w, Creature c, int feat)
    {
        if (!HasChanges(c, w, out var item)) return false;
        foreach (var (i, row, _) in Slots(w, item))
            if (Changed(w, c, item, SwapLocal + i) > 0 && PrcFeat(w, row) == feat) return true;
        return false;
    }

    // the cheap test first: this is asked of every feat of every creature
    static bool HasChanges(Creature c, World w, out Item item)
    {
        item = null!;
        if (!c.Feats.Contains(FeatSwap) && !c.Feats.Contains(FeatExtraUse)) return false;   // only the champion changes an item
        foreach (var worn in c.Equipment.Values)
            if (worn.Locals.Strings.ContainsKey(HolderLocal)) { item = worn; return true; }
        foreach (var carried in c.Inventory)
            if (carried.Locals.Strings.ContainsKey(HolderLocal)) { item = carried; return true; }
        return false;
    }

    static int PrcFeat(World w, int row) => Read(w, row) is { Kind: "PRC" } a && int.TryParse(a.Param1, out int feat) ? feat : -1;

    // ------------------------------------------------------------------ using

    static string Plain(string label) => new(label.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    public static int SpellOf(World w, string label)
    {
        var spells = w.Resources.TwoDA("spells");
        string wanted = Plain(label);
        if (wanted.Length > 0)
            for (int r = 0; r < spells.RowCount; r++)
                if (Plain(spells.Get(r, "Label")) == wanted) return r;
        return -1;
    }

    /// <summary>The save DC: the table's, or 10 + spell level + Charisma modifier when that is higher.</summary>
    public static int SaveDc(World w, Creature c, Ability a, int spell) =>
        Math.Max(a.Dc, 10 + Math.Max(0, SpellTable.Innate(w, spell)) + CreatureRules.AbilityModifier(w, c, NwRules.AbilityCha))
        + (HasLegacyFeat(w, c, LabelFocus) ? 1 : 0);

    static CastSpellAction Casting(World w, Creature c, Ability a, int spell, uint target, Location at) => new()
    {
        Spell = spell, Target = target, TargetLocation = at, Cheat = true, SpellLikeAbility = true,
        CasterLevel = a.CasterLevel > 0 ? a.CasterLevel : c.TotalLevel, SaveDc = SaveDc(w, c, a, spell),
        SlotlessMeta = a.Param2.Equals("maximized", StringComparison.OrdinalIgnoreCase) ? NwRules.MetaMaximize : NwRules.MetaNone,
    };

    /// <summary>Activates an ability at an object or a spot (neither: oneself), empowered or quickened by the feats. "" or why not.</summary>
    public static string Use(World w, Creature c, int index, uint target = GameObject.InvalidId, Vector3? spot = null, bool empower = false, bool quicken = false)
    {
        Item? item = null;
        Entry? e = null;
        bool lent = index >= LentIndex;
        if (lent)
        {
            var found = Lent(w, c).FirstOrDefault(x => x.Entry.Index == index);
            (e, item) = (found.Entry, found.Item);
        }
        else if (ItemOf(w, c) is { } own) (item, e) = (own, List(w, c, own).FirstOrDefault(x => x.Index == index));
        if (item == null || e == null) return "You have no such legacy ability.";
        if (!lent && !c.Equipment.ContainsValue(item) && !(IsMounted(item) && e.Ability.Param1 == MountCode)) return "You must be wearing your legacy item.";
        if (!e.Open) return "That ability has not woken yet.";
        if (!lent && Dominates(w, item)) return Refused;                // request 718: a sentient item's will
        if (e.Ability.Kind is not ("SPELL" or "SCRIPT") || e.Max == Permanent) return "That ability is not activated.";
        if (!lent && Away(w, c, item, index)) return "That ability is on another item now.";
        if (e.Max > 0 && e.Left <= 0) return "You have used it up until you rest.";
        var a = e.Ability;
        int spell = a.Kind == "SPELL" ? SpellOf(w, a.Param1) : -1;
        var at = Location.Invalid;
        if (a.Kind == "SPELL")
        {
            if (spell < 0) return "Something it needs isn't in the game yet.";
            if (a.Param2.StartsWith("self", StringComparison.OrdinalIgnoreCase)) target = c.Id;
            else if (spot is { } p && c.Area != null) { at = new Location(c.Area.Id, p, 0); target = GameObject.InvalidId; }
            else if (target == GameObject.InvalidId) target = c.Id;
            else if (w.Get(target) == null) return "You have no such target.";
        }
        int meta = 0;
        if ((empower || quicken) && lent) return "You can't do that with a moved ability.";
        if ((empower || quicken) && Metamagic(w, c, item, index, empower, quicken, out meta) is { Length: > 0 } why) return why;
        // the day's use and what the feats do, once the ability has taken effect
        void Spent()
        {
            if (lent)
            {
                if (ForkCheat.NoCost(c)) return;
                item.Locals.Ints[LentUses] = e.Left - 1;
                item.Locals.Touch(LentUses);
                return;
            }
            if (e.Max > 0)
            {
                TakeOver(w, c, item);
                if (!ForkCheat.NoCost(c)) Keep(item, UsedLocal + index, item.Locals.Ints.GetValueOrDefault(UsedLocal + index) + 1);
            }
            Activated(w, c, item, e, meta);
        }
        if (a.Kind == "SPELL")
        {
            var cast = Casting(w, c, a, spell, target, at);
            if (lent) cast.SaveDc = a.Dc;                               // as its owner had it
            cast.SlotlessMeta |= meta;
            if ((meta & NwRules.MetaQuicken) != 0 || a.Param2.Equals("self_swift", StringComparison.OrdinalIgnoreCase)) cast.Instant = true;
            c.Actions.Add(cast);
        }
        else
        {
            // a module that skips the event has done it itself
            bool taken = Nwnx.NwnxEvent.Begin(w, Event, c)?.Add("ROW", a.Row).Add("CODE", a.Param1).Add("TARGET", (int)target)
                .Add("EMPOWER", (meta & NwRules.MetaEmpower) != 0 ? 1 : 0).Fire() == true;
            if (!taken && Handles(a.Param1))
            {
                var aimed = spot is { } q && c.Area != null ? new Location(c.Area.Id, q, 0) : Location.Invalid;
                return Activate(w, c, item, e, aimed.Area != GameObject.InvalidId ? GameObject.InvalidId : target, aimed, meta, Spent);
            }
        }
        Spent();
        return "";
    }

    /// <summary>A finished rest: the day's uses come back (not those of an ability used once ever) and what is always on goes on again.</summary>
    public static void Rested(World w, Creature c)
    {
        c.Locals.Ints.Remove(MasterUsed);
        c.Locals.Floats.Remove(MasterUntil);
        ForkOnceBonus.ClearAny(c);                 // a moment foreseen does not outlast the night
        Set(w, c, XrayRoundsLocal, 0);             // request 718: x-ray sight's ten minutes a day
        if (ItemOf(w, c) is not { } item) return;
        foreach (var e in List(w, c, item))
        {
            if (!e.Ability.Param2.Equals("once_ever", StringComparison.OrdinalIgnoreCase)) Keep(item, UsedLocal + e.Index, 0);
            foreach (var name in new[] { EmpowerUsed, QuickenUsed, SentLocal }) Keep(item, name + e.Index, 0);
        }
        Apply(w, c);
    }

    // ------------------------------------------------------------------ what is always on

    /// <summary>
    /// Puts the always-on abilities of the holder's item on afresh: its PROP and FEAT properties, its lasting spells, and the PRC8
    /// properties of exchanged abilities off again. Called after a change, a rest, a ritual, putting it on and a level.
    /// </summary>
    public static void Apply(World w, Creature c)
    {
        if (ItemOf(w, c) is not { } item) { Granted(w, c, null, []); return; }
        ForkLegacyCost.Update(w, c);                      // request 697: a ritual just done has its levels paid first
        var effects = w.System<EffectSystem>();
        var open = List(w, c, item).Where(e => e.Open).ToList();
        Granted(w, c, item, c.Equipment.ContainsValue(item) ? open : []);
        var kept = StripExchanged(w, c, item);
        var wanted = Properties(w, item, open);
        wanted.AddRange(kept);
        var had = item.Properties.Where(p => p.Tag == PropertyTag).ToList();
        if (!had.Select(Key).Order().SequenceEqual(wanted.Select(Key).Order()))
        {
            foreach (var p in had) effects.RemoveItemProperty(item, p);
            foreach (var p in wanted) effects.AddItemProperty(item, p, EffectConstants.Of(w).Permanent, 0);
            w.MarkChanged(c);
        }
        if (!c.Equipment.ContainsValue(item)) return;
        foreach (var e in open.Where(e => e.Ability.Kind == "SPELL" && e.Max == Permanent))
        {
            int spell = SpellOf(w, e.Ability.Param1);
            if (spell < 0 || c.Effects.Any(x => x.SpellId == spell)) continue;
            var cast = Casting(w, c, e.Ability, spell, c.Id, Location.Invalid);
            cast.Instant = true;
            c.Actions.Add(cast);
        }

        static string Key(ItemProperty p) => $"{p.Type},{p.SubType},{p.CostTableValue}";
    }

    static ItemProperty Property(World w, int type, int sub, int value) => new()
    {
        Type = type, SubType = sub, CostTable = w.Resources.TwoDA("itempropdef").GetInt(type, "CostTableResRef", -1),
        CostTableValue = value, Param1 = -1, Param1Value = -1, OnItem = true, Tag = PropertyTag,
    };

    /// <summary>"1/N": a step of 1 up to N; "table": a step up to +5.</summary>
    static int Cap(string param2) => param2.Split('/') is [_, var n] && int.TryParse(n, out int cap) ? cap : MaxEnhancement;

    static readonly string[] Energies = ["ACID", "COLD", "ELECTRICAL", "FIRE", "SONIC"];

    static int Number(string text, int otherwise) => int.TryParse(text, out int n) ? n : otherwise;

    static List<ItemProperty> Properties(World w, Item item, List<Entry> open)
    {
        var k = EffectConstants.Of(w);
        var list = new List<ItemProperty>();
        // steps of one kind add up to the highest cap among them
        foreach (var steps in open.Where(e => e.Ability.Kind == "PROP" && e.Ability.Param1 is "enh_weapon" or "enh_armor" or "deflect" or "save_resist")
                     .GroupBy(e => e.Ability.Param1))
        {
            // request 712: on an item of one's own making each enhancement slot says what the bonus stands at once it is had
            int written = steps.Key is "enh_weapon" or "enh_armor" && item.Locals.Ints.ContainsKey(CountLocal)
                ? steps.Max(e => item.Locals.Ints.GetValueOrDefault(ChoiceLocal + e.Index)) : 0;
            int value = written > 0 ? Math.Min(written, MaxEnhancement) : Math.Min(steps.Count(), steps.Max(e => Cap(e.Ability.Param2)));
            list.Add(steps.Key switch
            {
                "enh_weapon" => Property(w, k["ITEM_PROPERTY_ENHANCEMENT_BONUS"], -1, value),
                "save_resist" => Property(w, k["ITEM_PROPERTY_SAVING_THROW_BONUS"], k["IP_CONST_SAVEVS_UNIVERSAL"], value),
                _ => Property(w, k["ITEM_PROPERTY_AC_BONUS"], -1, value),
            });
        }
        // Request 760: an enhancement slot of one's own making that gives a special ability instead.
        foreach (var e in open.Where(e => e.Ability.Kind == "PROP" && e.Ability.Param1 is "enh_weapon" or "enh_armor"))
            if (item.Locals.Strings.GetValueOrDefault(LegacyDiscovery.SpecialLocal + e.Index) is { Length: > 0 } spec && ItemEnchanting.Parse(spec) is { } special)
            {
                special.Tag = PropertyTag;
                list.Add(special);
            }
        foreach (var e in open.Where(e => e.Ability.Kind == "PROP"))
        {
            // what the maker chose with the ability (a skill, an ability score, a kind of energy)
            int choice = item.Locals.Ints.TryGetValue(ChoiceLocal + e.Index, out int p) ? p : -1;
            switch (e.Ability.Param1)
            {
                case "skill" when choice >= 0: list.Add(Property(w, k["ITEM_PROPERTY_SKILL_BONUS"], choice, Number(e.Ability.Param2, 5))); break;
                case "ability" when choice >= 0: list.Add(Property(w, k["ITEM_PROPERTY_ABILITY_BONUS"], choice, Number(e.Ability.Param2, 2))); break;
                case "energy_resist" when choice >= 0 && choice < Energies.Length:   // the maker's 0-4, in the order of LegacyDiscovery.EnergyNames
                    list.Add(Property(w, k["ITEM_PROPERTY_DAMAGE_RESISTANCE"], k["IP_CONST_DAMAGETYPE_" + Energies[choice]], Number(e.Ability.Param2, 5) / 5));   // iprp_resistcost: a row each 5
                    break;
                case "immune_poison": list.Add(Property(w, k["ITEM_PROPERTY_IMMUNITY_MISCELLANEOUS"], k["IP_CONST_IMMUNITYMISC_POISON"], -1)); break;
                case "save_mind":
                    list.Add(Property(w, k["ITEM_PROPERTY_SAVING_THROW_BONUS"], k["IP_CONST_SAVEVS_MINDAFFECTING"], Number(e.Ability.Param2, 3)));
                    break;
            }
        }
        foreach (var e in open.Where(e => e.Ability.Kind == "FEAT"))
        {
            int feat = w.Resources.TwoDA("feat").Find("LABEL", e.Ability.Param1);
            int ip = feat >= 0 ? w.Resources.TwoDA("iprp_feats").Find("FeatIndex", feat.ToString()) : -1;
            if (ip >= 0) list.Add(Property(w, k["ITEM_PROPERTY_BONUS_FEAT"], ip, -1));
        }
        return list;
    }

    /// <summary>
    /// PRC8 gives its constant abilities as properties on the item or the skin (fork_legacy_ability's Prop), added up and raised level
    /// by level through its composite bonuses. So for every kind of property one of whose abilities was exchanged, what PRC8 left of it
    /// is taken off (the whole value, or the difference its composite makes after one was removed), and the best of the abilities of
    /// that kind still held is put back by the engine (returned here). Properties on ammunition and the neck slot are left alone.
    /// </summary>
    static List<ItemProperty> StripExchanged(World w, Creature c, Item item)
    {
        var kept = new List<ItemProperty>();
        var rows = new List<(int[] V, bool Gone, bool Open)>();
        foreach (var (i, row, level) in Slots(w, item))
        {
            if (Read(w, row) is not { Kind: "PRC" } a || a.Prop.Length == 0) continue;
            var v = a.Prop.Split(',').Select(x => Number(x.Trim(), int.MinValue)).ToArray();
            if (v.Length >= 4) rows.Add((v, Changed(w, c, item, SwapLocal + i) > 0, IsOpen(w, c, level) && ForkLegacyCost.Allows(w, c, item, level)));
        }
        var effects = w.System<EffectSystem>();
        var holders = new[] { item, c.Equipment.GetValueOrDefault(EquipSlot.CreatureArmour) };
        foreach (var kind in rows.GroupBy(r => (Type: r.V[0], Sub: r.V[1], Table: r.V[2])).Where(g => g.Any(r => r.Gone)))
        {
            var values = kind.Select(r => r.V[3]).ToHashSet();
            foreach (var high in kind.Select(r => r.V[3]))
                foreach (var low in kind.Select(r => r.V[3]))
                    if (low > 0 && high > low) values.Add(high - low);
            foreach (var holder in holders)
            {
                if (holder == null) continue;
                foreach (var p in holder.Properties.Where(p => p.Tag != PropertyTag && p.Type == kind.Key.Type && p.SubType == kind.Key.Sub
                             && p.CostTable == kind.Key.Table && values.Contains(p.CostTableValue)).ToList())
                    effects.RemoveItemProperty(holder, p);
            }
            if (kind.Where(r => !r.Gone && r.Open).OrderByDescending(r => r.V[3]).FirstOrDefault() is { V: { } best })
                kept.Add(new ItemProperty
                {
                    Type = best[0], SubType = best[1], CostTable = best[2], CostTableValue = best[3], Param1 = best.Length > 4 ? best[4] : -1,
                    Param1Value = best.Length > 5 ? best[5] : -1, OnItem = true, Tag = PropertyTag,
                });
        }
        return kept;
    }

    // ------------------------------------------------------------------ what no item property says

    /// <summary>On the creature: the spell levels (bits) a wizardry ability doubles now.</summary>
    public const string WizardryLocal = "OW_LEG_WIZ";
    /// <summary>The tag of the damage reduction against ranged attacks.</summary>
    public const string ReductionTag = "OW_LEGACY_DR";

    /// <summary>Wizardry (list F to I) doubles the arcane slots a day of one spell level: the table's number again.</summary>
    public static int WizardrySlots(World w, Creature c, int cls, int level, int tableSlots) =>
        c.Locals.Ints.Count != 0 && level is >= 0 and < 31 && (c.Locals.Ints.GetValueOrDefault(WizardryLocal) & 1 << level) != 0
        && w.Resources.TwoDA("classes").GetInt(cls, "Arcane") != 0 ? tableSlots : 0;

    /// <summary>The feet enhanced movement adds to one way of moving (<see cref="LegacyDiscovery.SpeedNames"/>: land, swim, fly, climb).</summary>
    public const string SpeedLocal = "OW_LEG_SPD";

    public static int Speed(Creature c, int way) => c.Locals.Ints.Count == 0 ? 0 : c.Locals.Ints.GetValueOrDefault(SpeedLocal + way);

    /// <summary>Wizardry, the reduction against ranged weapons and enhanced movement, from the abilities of the item worn (none when it isn't).</summary>
    static void Granted(World w, Creature c, Item? item, List<Entry> worn)
    {
        Lasting(w, c, worn);
        Awaken(w, c, item, worn);
        LastingInsight(w, c, item, worn);
        for (int way = 0; way < LegacyDiscovery.SpeedNames.Length; way++)
        {
            // the best one for that way: they are enhancement bonuses, which don't add up
            int feet = item == null ? 0 : worn.Where(e => e.Ability.Param1 == "speed" && item.Locals.Ints.TryGetValue(ChoiceLocal + e.Index, out int chosen) && chosen == way)
                .Select(e => Number(e.Ability.Param2, 5)).DefaultIfEmpty(0).Max();
            if (feet == Speed(c, way)) continue;
            if (feet == 0) c.Locals.Ints.Remove(SpeedLocal + way); else c.Locals.Ints[SpeedLocal + way] = feet;
            c.Locals.Touch(SpeedLocal + way);
            w.MarkChanged(c);
        }
        int levels = 0, reduction = 0;
        foreach (var e in worn.Where(e => e.Ability.Kind == "PROP"))
        {
            if (e.Ability.Param1 == "wizardry" && Number(e.Ability.Param2, 0) is > 0 and < 10 and var circle) levels |= 1 << circle;
            if (e.Ability.Param1 == "dr_ranged") reduction = Math.Max(reduction, Number(e.Ability.Param2, 10));
        }
        if (levels != c.Locals.Ints.GetValueOrDefault(WizardryLocal))
        {
            if (levels == 0) c.Locals.Ints.Remove(WizardryLocal); else c.Locals.Ints[WizardryLocal] = levels;
            c.Locals.Touch(WizardryLocal);
            w.MarkChanged(c);
        }
        var effects = w.System<EffectSystem>();
        var had = c.Effects.FirstOrDefault(x => x.Tag == ReductionTag);
        if (had != null && had.Ints[0] == reduction) return;
        if (had != null) effects.RemoveWhere(c, x => x.Tag == ReductionTag);
        if (reduction <= 0) return;
        var k = EffectConstants.Of(w);
        var against = new Effect { Type = k["EFFECT_TYPE_DAMAGE_REDUCTION"], SubType = k.Supernatural, Creator = c.Id, Tag = ReductionTag };
        against.Ints[0] = reduction;
        against.Ints[1] = k["DAMAGE_POWER_PLUS_ONE"];   // overcome by magic
        against.Ints[3] = 1;                            // ranged attacks only
        effects.Apply(against, k.Permanent, c, 0);
    }

    /// <summary>After an item came off: what only a legacy item worn gives goes with it.</summary>
    public static void Unworn(World w, Creature c, Item item)
    {
        if (!c.IsDestroyed && !c.Destroying && Slots(w, item).Count > 0) w.After(0.5, () => { if (!c.IsDestroyed) Apply(w, c); });
    }

    /// <summary>After something that has PRC8 hand its legacy abilities out again (putting the item on, a level, a ritual): once its scripts are done.</summary>
    public static void ApplyLater(World w, Creature c, float seconds = 3f)
    {
        if (c.Equipment.Values.Concat(c.Inventory).Any(i => Slots(w, i).Count > 0)) w.After(seconds, () => Apply(w, c));
    }
}
