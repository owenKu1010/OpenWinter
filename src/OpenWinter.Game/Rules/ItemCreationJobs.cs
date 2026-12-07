using System.Globalization;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Work in progress: an item whose making takes days (tabletop: a day for each 1000 gp). The first day's spell is the cast
/// that began the work; each later day needs the prerequisite spell cast again (use rule of the module's author, 2026-12-02):
/// the maker's own prepared spell, a scroll of it (used up), a charge of a wand, or an item that casts it every day
/// (a ring or a wondrous item). A day without a source waits until one is found. When every day is worked the item appears
/// in the maker's pack. Kept in a module local so a saved game carries it.
/// </summary>
public sealed class ItemCreationJobs : IWorldSystem
{
    public const string Variable = "OW_CRAFT_JOBS";
    const float HelperRange = 10f;   // metres: a helper must be near to work with the maker
    const int SweepEvery = 30;   // steps (about a second) between looks at the clock

    public sealed class Job
    {
        public uint Maker;
        public int Spell, SpellRow, Kind, CasterLevel, Charges, Days, Done;
        public long StartMs;
        public string Resref = "";
        public bool Waiting;
        /// <summary>An enchanting work (not a spell item): the item being enchanted, what it gets ("type,sub,cost,costValue,param,paramValue" joined by ';'), the prerequisite spell groups ("a,b;c": one of each group each day), and the masterwork quality row to add (-1 none).</summary>
        public uint Item = GameObject.InvalidId;
        public string Props = "", Groups = "";
        public int MasterworkRow = -1;
        public long DueMs(long dayMs) => StartMs + Done * dayMs;
        public long FinishMs(long dayMs) => StartMs + Days * dayMs;
    }

    readonly World _world;
    readonly List<Job> _jobs = new();
    string _loadedFrom = "";
    int _count;

    public ItemCreationJobs(World world) { _world = world; }
    public int Order => 0;

    public IReadOnlyList<Job> Jobs { get { Sync(); return _jobs; } }

    /// <summary>Jobs of one maker, for the work window.</summary>
    public IEnumerable<Job> Of(Creature maker) => Jobs.Where(j => j.Maker == maker.Id);

    public void Add(Job j) { Sync(); _jobs.Add(j); Save(); }

    /// <summary>Request 687 M (the cheat console): every work under way ends now, with no more days or casts; how many there were.</summary>
    public int FinishNow()
    {
        Sync();
        int done = 0;
        foreach (var j in _jobs.ToList())
        {
            if (_world.Get(j.Maker) is not Creature maker) continue;
            Finish(maker, j);
            _jobs.Remove(j);
            done++;
        }
        if (done > 0) Save();
        return done;
    }

    // A saved game carries jobs in the module local; read it when it changed from underneath us.
    void Sync()
    {
        string now = _world.Module.Locals.Strings.GetValueOrDefault(Variable, "");
        if (now == _loadedFrom) return;
        _loadedFrom = now;
        _jobs.Clear();
        foreach (var line in now.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            if (Read(line) is { } job) _jobs.Add(job);
    }

    // One saved line; null for one that can't be read (the others are still read). Props is the only field that may hold '|'
    // (a relic's god, a rune circle's place), so what follows it is counted from the end of the line.
    static Job? Read(string line)
    {
        var f = line.Split('|');
        if (f.Length < 11) return null;
        var c = CultureInfo.InvariantCulture;
        try
        {
            var j = new Job
            {
                Maker = uint.Parse(f[0], c), Spell = int.Parse(f[1], c), SpellRow = int.Parse(f[2], c), Kind = int.Parse(f[3], c),
                CasterLevel = int.Parse(f[4], c), Charges = int.Parse(f[5], c), Days = int.Parse(f[6], c), Done = int.Parse(f[7], c),
                StartMs = long.Parse(f[8], c), Resref = f[9], Waiting = f[10] == "1",
            };
            if (f.Length < 14) return j;
            int tail = f.Length == 14 ? 1 : 2;   // the oldest lines with an item have no masterwork row
            j.Item = uint.Parse(f[11], c);
            j.Props = string.Join('|', f[12..^tail]);
            j.Groups = f[^tail];
            if (tail == 2) j.MasterworkRow = int.Parse(f[^1], c);
            return j;
        }
        catch (Exception e) when (e is FormatException or OverflowException) { return null; }
    }

    void Save()
    {
        var c = CultureInfo.InvariantCulture;
        string text = string.Join('\n', _jobs.Select(j => string.Join('|',
            j.Maker.ToString(c), j.Spell.ToString(c), j.SpellRow.ToString(c), j.Kind.ToString(c), j.CasterLevel.ToString(c),
            j.Charges.ToString(c), j.Days.ToString(c), j.Done.ToString(c), j.StartMs.ToString(c), j.Resref, j.Waiting ? "1" : "0",
            j.Item.ToString(c), j.Props.Replace('\n', ' '), j.Groups, j.MasterworkRow.ToString(c))));
        _loadedFrom = text;
        if (text.Length > 0) _world.Module.Locals.Strings[Variable] = text; else _world.Module.Locals.Strings.Remove(Variable);
        _world.Module.Locals.Touch(Variable);
    }

    public void Step(float dt)
    {
        if (++_count % SweepEvery != 0) return;
        Sync();
        if (_jobs.Count == 0) return;
        long dayMs = 24 * _world.Clock.HourMs, now = _world.Clock.TotalMs;
        bool changed = false;
        foreach (var j in _jobs.ToList())
        {
            if (_world.Get(j.Maker) is not Creature maker) continue;
            // each later day wants its cast; a day with none waits
            while (j.Done < j.Days && now >= j.DueMs(dayMs))
            {
                if (!CastForDay(maker, j))
                {
                    if (!j.Waiting)
                    {
                        j.Waiting = true; changed = true;
                        _world.Output?.SendMessage(maker, j.Groups.StartsWith(PowerPrefix, StringComparison.Ordinal)
                            ? "The item's making waits: today's power points are needed." : "The item's making waits: the spell is needed again today.");
                    }
                    break;
                }
                j.Done++; j.Waiting = false; changed = true;
            }
            if (j.Done >= j.Days && now >= j.FinishMs(dayMs))
            {
                Finish(maker, j);
                _jobs.Remove(j); changed = true;
            }
        }
        if (changed) Save();
    }

    /// <summary>One day's casts of the work: its spell, or for an enchanting every prerequisite group (any one spell of each); nothing is spent unless all can be had.</summary>
    bool CastForDay(Creature maker, Job j)
    {
        // Psionic work (XPH p.89 of the Chinese text): a day costs the power points of the powers it names, none of them manifested.
        if (j.Groups.StartsWith(PowerPrefix, StringComparison.Ordinal))
        {
            int points = PowerCost(_world, maker, ParseGroups(j.Groups[PowerPrefix.Length..]));
            return points >= 0 && ForkPsionics.Spend(_world, maker, points);
        }
        // Without prerequisite groups only a spell item (or power item) has a spell of its own to cast again; other work asks for none.
        if (j.Groups.Length == 0)
            return (CraftKind)j.Kind is not (CraftKind.Potion or CraftKind.Scroll or CraftKind.Wand or CraftKind.PsionicItem) || Supply(maker, j.Spell, true);
        var chosen = new List<int>();
        foreach (var group in ParseGroups(j.Groups))
        {
            int spell = group.FirstOrDefault(s => Supply(maker, s, false), -1);
            if (spell < 0) return false;
            chosen.Add(spell);
        }
        foreach (int s in chosen) Supply(maker, s, true);
        return true;
    }

    /// <summary>The casts of one day of an enchanting (groups as in <see cref="Job.Groups"/>): false, spending nothing, when one can't be had.</summary>
    public bool CastDay(Creature maker, string groups) => groups.Length == 0 || CastForDay(maker, new Job { Item = 1, Groups = groups });

    /// <summary>Marks <see cref="Job.Groups"/> as powers paid for in points: "pp:a,b;c", one of each group a day; "pp:" alone, nothing after the first day.</summary>
    public const string PowerPrefix = "pp:";

    public static string PowerGroups(IEnumerable<int[]> groups) => PowerPrefix + string.Join(';', groups.Select(g => string.Join(',', g)));

    /// <summary>The power points a day of the work takes (the cheapest known power of each group, unaugmented); -1 when a group has none the maker knows.</summary>
    public static int PowerCost(World w, Creature maker, IEnumerable<int[]> groups)
    {
        var known = PsionicItemMaking.Known(w, maker);
        int total = 0;
        foreach (var group in groups)
        {
            var costs = known.Where(p => group.Contains(p.Spell)).Select(p => ForkPsionics.BaseCost(w, p.Spell, p.Level)).ToList();
            if (costs.Count == 0) return -1;
            total += costs.Min();
        }
        return total;
    }

    public static List<int[]> ParseGroups(string text) =>
        text.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(g => g.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray()).ToList();

    /// <summary>Whether the maker can supply the spell for one day (nothing is spent).</summary>
    public bool CanCast(Creature maker, int spell) => Supply(maker, spell, false);

    /// <summary>One cast of a spell for a day: the dearest-to-keep source first; with <paramref name="consume"/> false only looks.</summary>
    bool Supply(Creature maker, int spell, bool consume)
    {
        var j = new Job { Spell = spell };
        var inv = _world.Inventory;
        // an item that casts it every day
        foreach (var it in inv.AllItems(maker))
            foreach (var p in it.Properties)
                if (p.Type == ItemRules.PropCastSpell && SpellOf(p) == j.Spell && p.CostTableValue is not (>= 1 and <= 6) && inv.CanUseItemProperty(it, p)) return true;
        // a scroll of it (used up)
        foreach (var it in inv.AllItems(maker))
            if (it.BaseItem is ItemRules.SpellScrollBaseItem or 105 && it.Properties.Any(p => p.Type == ItemRules.PropCastSpell && SpellOf(p) == j.Spell))
            { if (consume) { if (it.StackSize > 1) it.StackSize--; else inv.DestroyItem(it); } return true; }
        // a charge of a wand
        foreach (var it in inv.AllItems(maker))
            if (it.Charges > 0 && it.BaseItem is not (ItemRules.SpellScrollBaseItem or 105 or 49 or 104) && it.Properties.Any(p => p.Type == ItemRules.PropCastSpell && SpellOf(p) == j.Spell))
            { if (consume) it.Charges--; return true; }
        // a helper: one of the maker's followers, nearby, with the spell prepared
        foreach (var helper in Society.AssociateService.AllAssociates(_world, maker))
            if (helper != maker && helper.Area == maker.Area && !helper.IsDead && System.Numerics.Vector3.Distance(helper.Position, maker.Position) <= HelperRange
                && CreatureRules.SpellCount(_world, helper, j.Spell) > 0)
            { if (consume) CreatureRules.SpendSpell(_world, helper, j.Spell); return true; }
        // the maker's own spell
        if (CreatureRules.SpellCount(_world, maker, j.Spell) > 0) { if (consume) CreatureRules.SpendSpell(_world, maker, j.Spell); return true; }
        // request 625: a skill check in place of the spell (the warlock's Imbue Item), the last way
        return ForkCraftSkill.Supply(_world, maker, j.Spell, consume);
    }

    int SpellOf(ItemProperty p) => _world.Resources.TwoDA("iprp_spells").GetInt(p.SubType, "SpellIndex", -1);

    void Finish(Creature maker, Job j)
    {
        // Request 627: what the job leaves in the maker's pack is the work; its recipe tags (OW_SPECIAL) are what the Craft deeds read.
        var before = _world.Inventory.AllItems(maker).Select(i => i.Id).ToHashSet();
        FinishWork(maker, j);
        var specials = _world.Inventory.AllItems(maker).Where(i => !before.Contains(i.Id) && !i.IsDestroyed)
            .Select(i => i.Locals.Strings.GetValueOrDefault("OW_SPECIAL", "")).Where(s => s.Length > 0).ToList();
        if (_world.Inventory.AllItems(maker).Any(i => !before.Contains(i.Id) && !i.IsDestroyed) || j.Item != GameObject.InvalidId)
            Combat.ForkDeedTable.Crafted(_world, maker, true, specials);
    }

    void FinishWork(Creature maker, Job j)
    {
        // Work done on an item the maker already has: the kinds with an ending of their own first, the rest is enchanting.
        if (j.Kind == (int)CraftKind.ElementBind) { ElementBindMaking.Finish(_world, maker, j); return; }
        if (j.Kind == (int)CraftKind.RelicDesign) { RelicDesign.Finish(_world, maker, j); return; }
        if (j.Item != GameObject.InvalidId) { ItemEnchanting.Finish(_world, maker, j); return; }
        if (j.Kind == (int)CraftKind.Staff) { StaffMaking.Finish(_world, maker, j); return; }
        if (j.Kind == (int)CraftKind.Rod) { RodMaking.Finish(_world, maker, j); return; }
        if (j.Kind == (int)CraftKind.Construct) { ConstructMaking.Finish(_world, maker, j); return; }
        if (j.Kind == (int)CraftKind.Contingent) { ContingentMaking.Finish(_world, maker, j); return; }
        if (j.Kind == (int)CraftKind.SkullTalisman) { SkullTalismanMaking.Finish(_world, maker, j); return; }
        if (j.Kind == (int)CraftKind.Scepter) { ScepterMaking.Finish(_world, maker, j); return; }
        if (j.Kind == (int)CraftKind.PsionicItem) { PsionicItemMaking.Finish(_world, maker, j); return; }
        if (j.Kind == (int)CraftKind.MinorSchema) { MinorSchemaMaking.Finish(_world, maker, j); return; }
        if (j.Kind == (int)CraftKind.Relic) { RelicMaking.Finish(_world, maker, j); return; }
        if (j.Kind == (int)CraftKind.SpecialItem) { SpecialItemMaking.Finish(_world, maker, j); return; }
        if (j.Kind == (int)CraftKind.Phylactery) { PhylacteryMaking.Finish(_world, maker, j); return; }
        if (j.Kind == (int)CraftKind.AbolethGlyph) { AbolethGlyphMaking.Finish(_world, maker, j); return; }
        if (j.Kind == (int)CraftKind.RuneCircle) { RuneCircleMaking.Finish(_world, maker, j); return; }
        var made = _world.Inventory.CreateOn(j.Resref, maker, 1, "");
        if (made == null) { _world.Output?.SendMessage(maker, "The item could not be finished."); return; }
        made.Properties.RemoveAll(p => p.Type == ItemRules.PropCastSpell);
        made.Properties.Add(new ItemProperty { Type = ItemRules.PropCastSpell, SubType = j.SpellRow, CostTable = 3, CostTableValue = ItemCreation.UseValue((CraftKind)j.Kind), OnItem = true });
        if (j.Charges > 0) made.Charges = j.Charges;
        _world.Output?.SendMessage(maker, "The item is finished.");
        _world.Output?.Notify("craft-done", maker, new { spell = j.Spell, kind = j.Kind }, maker);
    }
}
