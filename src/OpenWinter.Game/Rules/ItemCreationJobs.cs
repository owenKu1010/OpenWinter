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

    // A saved game carries jobs in the module local; read it when it changed from underneath us.
    void Sync()
    {
        string now = _world.Module.Locals.Strings.GetValueOrDefault(Variable, "");
        if (now == _loadedFrom) return;
        _loadedFrom = now;
        _jobs.Clear();
        foreach (var line in now.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var f = line.Split('|');
            if (f.Length < 11) continue;
            var c = CultureInfo.InvariantCulture;
            _jobs.Add(new Job
            {
                Maker = uint.Parse(f[0], c), Spell = int.Parse(f[1], c), SpellRow = int.Parse(f[2], c), Kind = int.Parse(f[3], c),
                CasterLevel = int.Parse(f[4], c), Charges = int.Parse(f[5], c), Days = int.Parse(f[6], c), Done = int.Parse(f[7], c),
                StartMs = long.Parse(f[8], c), Resref = f[9], Waiting = f[10] == "1",
            });
        }
    }

    void Save()
    {
        var c = CultureInfo.InvariantCulture;
        string text = string.Join('\n', _jobs.Select(j => string.Join('|',
            j.Maker.ToString(c), j.Spell.ToString(c), j.SpellRow.ToString(c), j.Kind.ToString(c), j.CasterLevel.ToString(c),
            j.Charges.ToString(c), j.Days.ToString(c), j.Done.ToString(c), j.StartMs.ToString(c), j.Resref, j.Waiting ? "1" : "0")));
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
                    if (!j.Waiting) { j.Waiting = true; changed = true; _world.Output?.SendMessage(maker, "The item's making waits: the spell is needed again today."); }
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

    /// <summary>One cast of the work's spell for a day: the dearest-to-keep source first.</summary>
    bool CastForDay(Creature maker, Job j)
    {
        var inv = _world.Inventory;
        // an item that casts it every day
        foreach (var it in inv.AllItems(maker))
            foreach (var p in it.Properties)
                if (p.Type == ItemRules.PropCastSpell && SpellOf(p) == j.Spell && p.CostTableValue is not (>= 1 and <= 6) && inv.CanUseItemProperty(it, p)) return true;
        // a scroll of it (used up)
        foreach (var it in inv.AllItems(maker))
            if (it.BaseItem is ItemRules.SpellScrollBaseItem or 105 && it.Properties.Any(p => p.Type == ItemRules.PropCastSpell && SpellOf(p) == j.Spell))
            { if (it.StackSize > 1) it.StackSize--; else inv.DestroyItem(it); return true; }
        // a charge of a wand
        foreach (var it in inv.AllItems(maker))
            if (it.Charges > 0 && it.BaseItem is not (ItemRules.SpellScrollBaseItem or 105 or 49 or 104) && it.Properties.Any(p => p.Type == ItemRules.PropCastSpell && SpellOf(p) == j.Spell))
            { it.Charges--; return true; }
        // a helper: one of the maker's followers, nearby, with the spell prepared
        foreach (var helper in Society.AssociateService.AllAssociates(_world, maker))
            if (helper != maker && helper.Area == maker.Area && !helper.IsDead && System.Numerics.Vector3.Distance(helper.Position, maker.Position) <= HelperRange
                && CreatureRules.SpellCount(_world, helper, j.Spell) > 0)
            { CreatureRules.SpendSpell(_world, helper, j.Spell); return true; }
        // the maker's own spell
        if (CreatureRules.SpellCount(_world, maker, j.Spell) > 0) { CreatureRules.SpendSpell(_world, maker, j.Spell); return true; }
        return false;
    }

    int SpellOf(ItemProperty p) => _world.Resources.TwoDA("iprp_spells").GetInt(p.SubType, "SpellIndex", -1);

    void Finish(Creature maker, Job j)
    {
        var made = _world.Inventory.CreateOn(j.Resref, maker, 1, "");
        if (made == null) { _world.Output?.SendMessage(maker, "The item could not be finished."); return; }
        made.Properties.RemoveAll(p => p.Type == ItemRules.PropCastSpell);
        made.Properties.Add(new ItemProperty { Type = ItemRules.PropCastSpell, SubType = j.SpellRow, CostTable = 3, CostTableValue = 1, OnItem = true });
        if (j.Charges > 0) made.Charges = j.Charges;
        _world.Output?.SendMessage(maker, "The item is finished.");
        _world.Output?.Notify("craft-done", maker, new { spell = j.Spell, kind = j.Kind }, maker);
    }
}
