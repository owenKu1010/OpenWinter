using System.Globalization;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Work in progress on ordinary items (see <see cref="MundaneCraft"/>): a Craft check each game week. Kept in the module local
/// <see cref="Variable"/> (one line per job) so a saved game carries it. Separate from K2's <see cref="ItemCreationJobs"/>
/// (magic items), which it doesn't touch.
/// </summary>
public sealed class MundaneCraftJobs : IWorldSystem
{
    public const string Variable = "OW_MCRAFT_JOBS";
    const int SweepEvery = 30;

    public sealed class Job
    {
        public uint Maker;
        public int Mighty, MasterworkGp, Dc, Skill, RawGp, ProgressSp, Component;
        public string Material = "", Key = "", Dragon = "", Energy = "", DragonKind = "";
        public int DragonGp, DragonDc;
        public bool Masterwork, Hurry;
        public int PriceSp;
        public long StartMs, NextMs;
    }

    readonly World _world;
    readonly List<Job> _jobs = new();
    string _loadedFrom = "";
    int _count;

    public MundaneCraftJobs(World world) { _world = world; }
    public int Order => 0;

    public IReadOnlyList<Job> Jobs { get { Sync(); return _jobs; } }
    public IEnumerable<Job> Of(Creature maker) => Jobs.Where(j => j.Maker == maker.Id);

    public void Add(Job j) { Sync(); _jobs.Add(j); Save(); }

    void Sync()
    {
        string now = _world.Module.Locals.Strings.GetValueOrDefault(Variable, "");
        if (now == _loadedFrom) return;
        _loadedFrom = now;
        _jobs.Clear();
        var c = CultureInfo.InvariantCulture;
        foreach (var line in now.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var f = line.Split('|');
            if (f.Length < 14) continue;
            _jobs.Add(new Job
            {
                Maker = uint.Parse(f[0], c), Key = f[1].Contains(':') ? f[1] : "item:" + f[1], Material = f[2], Masterwork = f[3] == "1", MasterworkGp = int.Parse(f[4], c),
                Hurry = f[5] == "1", PriceSp = int.Parse(f[6], c), Dc = int.Parse(f[7], c), Skill = int.Parse(f[8], c), RawGp = int.Parse(f[9], c),
                StartMs = long.Parse(f[10], c), NextMs = long.Parse(f[11], c), ProgressSp = int.Parse(f[12], c), Component = int.Parse(f[13], c), Mighty = f.Length > 14 ? int.Parse(f[14], c) : 0,
                Dragon = f.Length > 15 ? f[15] : "", DragonGp = f.Length > 16 ? int.Parse(f[16], c) : 0, DragonDc = f.Length > 17 ? int.Parse(f[17], c) : 0,
                Energy = f.Length > 18 ? f[18] : "", DragonKind = f.Length > 19 ? f[19] : "",
            });
        }
    }

    void Save()
    {
        string text = string.Join('\n', _jobs.Select(MundaneCraft.Wire));
        _loadedFrom = text;
        if (text.Length > 0) _world.Module.Locals.Strings[Variable] = text; else _world.Module.Locals.Strings.Remove(Variable);
        _world.Module.Locals.Touch(Variable);
    }

    public void Step(float dt)
    {
        if (++_count % SweepEvery != 0) return;
        Sync();
        if (_jobs.Count == 0) return;
        long weekMs = 7 * 24 * _world.Clock.HourMs, now = _world.Clock.TotalMs;
        bool changed = false;
        foreach (var j in _jobs.ToList())
        {
            if (_world.Get(j.Maker) is not Creature maker) continue;
            while (now >= j.NextMs + weekMs)
            {
                j.NextMs += weekMs;
                MundaneCraft.Week(_world, maker, j, _world.System<CombatSystem>().Dice.Roll(20));
                changed = true;
                if (MundaneCraft.Advance(j))
                {
                    MundaneCraft.Finish(_world, maker, j.Key, j.Material, j.Masterwork, j.Mighty, j.Dragon, j.Energy, j.DragonKind);
                    _jobs.Remove(j);
                    break;
                }
            }
        }
        if (changed) Save();
    }
}
