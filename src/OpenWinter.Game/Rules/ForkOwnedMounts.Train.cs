using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 705, training and handling (PHB p.74 Handle Animal, p.80 Ride): tricks (fork_animaltrick) and general purposes
/// (fork_animaltask) take game weeks with a check half way, raising a young beast one at the end; an order to a bought mount
/// takes a check; in a fight a mount not trained for combat riding takes a Ride check each round.
/// </summary>
public sealed partial class ForkOwnedMounts
{
    public const string TrickTable = "fork_animaltrick", TaskTable = "fork_animaltask";
    public const int Trick = 0, Purpose = 1, Raising = 2;
    const int HandleAnimal = 0;

    static long WeekMs(World w) => 7L * 24 * w.Clock.HourMs;

    public static List<int> TaskTricks(World w, int task) => task < 0 ? new() :
        Cell(w.Resources.TwoDA(TaskTable), task, "Tricks").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => int.TryParse(s, out int n) ? n : -1).Where(n => n >= 0).ToList();

    static int Slots(World w, IEnumerable<int> tricks) => tricks.Distinct().Sum(t => Math.Max(1, Number(w.Resources.TwoDA(TrickTable), t, "Slots", 1)));

    /// <summary>Whether this could be taught now: the DC and the weeks it takes, or the reason it can't.</summary>
    public static (int Result, int Dc, int Weeks) CanTrain(World w, Creature owner, Mount m, int kind, int row)
    {
        if (m.TrainKind >= 0) return (NotNow, 0, 0);
        if (m.Legacy) return (NotSuited, 0, 0);
        if (CreatureRules.SkillRankBase(owner, HandleAnimal) <= 0) return (NoSkill, 0, 0);
        var bred = Bred(w, m.Row);   // request 719, 12
        int extra = (m.Animal ? 0 : 5) + bred.Dc, most = Math.Max(bred.TrickCap, Math.Max(0, m.Int) * 3);
        int Quicker(int weeks) => Math.Max(1, weeks + bred.Weeks);
        if (kind == Raising)
        {
            if (!IsYoung(w, m.Row) || m.NoRaise) return (NotSuited, 0, 0);
            return (Done, 15 + Number(Shop(w), m.Row, "HD", 1) + bred.Dc, Quicker(Number(Shop(w), m.Row, "RaiseWeeks", 6)));
        }
        if (kind == Trick)
        {
            var t = w.Resources.TwoDA(TrickTable);
            if (row < 0 || row >= t.RowCount) return (NoSuchRow, 0, 0);
            if (m.Tricks.Contains(row) || Cell(t, row, "Req").Equals("SCENT", StringComparison.OrdinalIgnoreCase) && !m.Scent) return (NotSuited, 0, 0);
            if (Slots(w, m.Tricks.Append(row)) > most) return (TooManyTricks, 0, 0);
            return (Done, Number(t, row, "DC", 15) + extra, Quicker(Number(t, row, "Weeks", 1)));
        }
        if (kind != Purpose) return (NoSuchRow, 0, 0);
        var tasks = w.Resources.TwoDA(TaskTable);
        if (row < 0 || row >= tasks.RowCount) return (NoSuchRow, 0, 0);
        if (m.Task == row || m.Int < Number(tasks, row, "MinInt", 1)) return (NotSuited, 0, 0);
        var kept = m.Tricks.Except(TaskTricks(w, m.Task));
        if (Slots(w, kept.Concat(TaskTricks(w, row))) > most) return (TooManyTricks, 0, 0);
        bool upgrade = Number(tasks, row, "Upgrade", -1) is >= 0 and var from && from == m.Task;
        return (Done, Number(tasks, row, "DC", 15) + extra, Quicker(upgrade ? Number(tasks, row, "UpgradeWeeks", 3) : Number(tasks, row, "Weeks", 3)));
    }

    public static int Train(World w, Creature owner, int id, int kind, int row)
    {
        if (!On(w)) return Classic;
        var mounts = Of(owner);
        if (mounts.FirstOrDefault(m => m.Id == id) is not { } record) return NoSuchMount;
        var (result, _, weeks) = CanTrain(w, owner, record, kind, row);
        if (result != Done) return result;
        Begin(w, record, kind, row, weeks);
        Save(w, owner, mounts);
        return Done;
    }

    static void Begin(World w, Mount record, int kind, int row, int weeks)
    {
        record.TrainKind = kind; record.TrainRow = row; record.Rolled = false;
        record.TrainStartMs = w.Clock.TotalMs; record.TrainEndMs = w.Clock.TotalMs + weeks * WeekMs(w);
    }

    static void StartRaising(World w, Creature owner, Mount record)
    {
        var (result, _, weeks) = CanTrain(w, owner, record, Raising, -1);
        if (result == Done) Begin(w, record, Raising, -1, weeks);
    }

    public static int CancelTraining(World w, Creature owner, int id)
    {
        if (!On(w)) return Classic;
        var mounts = Of(owner);
        if (mounts.FirstOrDefault(m => m.Id == id) is not { } record) return NoSuchMount;
        if (record.TrainKind < 0) return NotNow;
        record.TrainKind = -1; record.TrainRow = -1;
        Save(w, owner, mounts);
        return Done;
    }

    /// <summary>fork_mountshop Template (optional, ";" fork_template labels): what the beast sold is (a magebred horse), and what that does for its training.</summary>
    static (int TrickCap, int Dc, int Weeks, List<int> Tricks) Bred(World w, int row) => ForkTemplates.Training(w, Cell(Shop(w), row, "Template"));

    static int TrainingDc(World w, Mount m) => Bred(w, m.Row).Dc + m.TrainKind switch
    {
        Raising => 15 + Number(Shop(w), m.Row, "HD", 1),
        Trick => Number(w.Resources.TwoDA(TrickTable), m.TrainRow, "DC", 15) + (m.Animal ? 0 : 5),
        _ => Number(w.Resources.TwoDA(TaskTable), m.TrainRow, "DC", 15) + (m.Animal ? 0 : 5),
    };

    static void TrainStep(World w, Creature owner)
    {
        var mounts = Of(owner);
        bool changed = false;
        foreach (var m in mounts.Where(m => m.TrainKind >= 0).ToList())
        {
            long now = w.Clock.TotalMs;
            bool end = now >= m.TrainEndMs, half = now >= m.TrainStartMs + (m.TrainEndMs - m.TrainStartMs) / 2;
            string name = RowName(w, m.Row);
            // a trick or purpose is checked half way; the raising of a young beast at the end
            if (!m.Rolled && (m.TrainKind == Raising ? end : half))
            {
                m.Rolled = true; changed = true;
                if (!CreatureRules.SkillCheck(w, owner, HandleAnimal, TrainingDc(w, m)))
                {
                    if (m.TrainKind == Raising) m.NoRaise = true;
                    m.TrainKind = -1; m.TrainRow = -1;
                    Tell(w, owner, m.NoRaise ? $"{name}没有养成。" : $"{name}的训练失败了。");
                    Raise(w, owner, "failed", m.Id, m.Row);
                    continue;
                }
            }
            if (!end) continue;
            changed = true;
            int kind = m.TrainKind, row = m.TrainRow;
            m.TrainKind = -1; m.TrainRow = -1;
            if (kind == Trick) m.Tricks.Add(row);
            else if (kind == Purpose)
            {
                var old = TaskTricks(w, m.Task);
                m.Tricks.RemoveAll(old.Contains);
                m.Task = row;
                m.Tricks.AddRange(TaskTricks(w, row).Where(t => !m.Tricks.Contains(t)));
            }
            else GrowUp(w, owner, m);
            Tell(w, owner, kind == Raising ? $"{name}长成了。" : $"{name}的训练完成了。");
            Raise(w, owner, "trained", m.Id, m.Row);
        }
        if (changed) Save(w, owner, mounts);
    }

    static void GrowUp(World w, Creature owner, Mount m)
    {
        if (Number(Shop(w), m.Row, "AdultRow", -1) is not (>= 0 and var adult)) return;
        m.Row = adult; m.Body = "";
        if (m.Stabled) return;
        if (Live(w, owner, m.Id) is { } young)
        {
            young.Locals.Ints.Remove(IdLocal);
            Society.AssociateService.Remove(w, owner, young);
            w.Destroy(young);
        }
        if (owner.Area != null && Unpack(w, owner, m) is { } grown) Place(w, owner, grown, m);
    }

    // ------------------------------------------------------------------ orders

    /// <summary>The key (fork_animaltrick Command) of an associate command, or "".</summary>
    public static string CommandKey(int command) => command switch
    {
        Society.AssociateService.CommandAttackNearest => "ATTACK",
        Society.AssociateService.CommandFollowMaster => "FOLLOW",
        Society.AssociateService.CommandStandGround => "STAY",
        Society.AssociateService.CommandGuardMaster => "GUARD",
        _ => "",
    };

    /// <summary>
    /// Whether the creature does what its master tells it. A bought mount takes a Handle Animal check (Charisma without ranks):
    /// DC 10 for a trick it knows (a move action), 25 for one it doesn't (a full round), 2 more when it is hurt. Others always do.
    /// </summary>
    public static bool Obeys(World w, Creature master, Creature creature, string key)
    {
        if (key.Length == 0 || !On(w) || Behind(w, creature) is not var (_, m)) return true;
        var tricks = w.Resources.TwoDA(TrickTable);
        bool known = m.Tricks.Any(t => Cell(tricks, t, "Command").Equals(key, StringComparison.OrdinalIgnoreCase));
        int dc = (known ? 10 : 25) + (creature.CurrentHitPoints < creature.MaxHitPoints ? 2 : 0);
        TurnEconomy.Note(w, master, known ? TurnEconomy.Move : TurnEconomy.FullRound);
        bool ok = CreatureRules.SkillRankBase(master, HandleAnimal) > 0 ? CreatureRules.SkillCheck(w, master, HandleAnimal, dc)
            : w.System<CombatSystem>().Dice.Roll(20) + CreatureRules.AbilityModifier(w, master, NwRules.AbilityCha) >= dc;
        if (!ok) Tell(w, master, $"{RowName(w, m.Row)}没有听从命令。");
        return ok;
    }

    // ------------------------------------------------------------------ riding

    /// <summary>Whether the creature may be ridden: a bought mount may not while young, under a pack saddle, or when its row says NoRide (donkeys and mules).</summary>
    public static bool CanBeRidden(World w, Creature creature)
    {
        if (!On(w) || Behind(w, creature) is not var (_, m)) return true;
        if (IsYoung(w, m.Row)) return false;
        string label = Cell(Shop(w), m.Row, "Label");
        string none = Cell(Shop(w), m.Row, "NoRide");
        if (none.Length > 0 ? none == "1" : label is "donkey" or "mule") return false;
        return m.Saddle < 0 || Number(w.Resources.TwoDA(SaddleTable), m.Saddle, "Pack") != 1;
    }

    /// <summary>What the saddle does to the rider's Ride checks on a bought mount: -5 without one; its RideBonus on checks to stay on.</summary>
    public static int RideAdjust(World w, Creature rider, bool staying)
    {
        if (!On(w) || w.System<ForkMountSystem>().MountOf(rider) is not { } mount || Behind(w, mount) is not var (_, m)) return 0;
        if (m.Saddle < 0) return -5;
        return staying ? Number(w.Resources.TwoDA(SaddleTable), m.Saddle, "RideBonus") : 0;
    }

    /// <summary>A rider has come off against its will.</summary>
    public static void Thrown(World w, Creature rider, Creature? mount)
    {
        if (mount != null && Behind(w, mount) is var (owner, m)) Raise(w, owner, "thrown", m.Id, m.Row);
    }

    readonly Dictionary<uint, double> _held = new();        // creature -> world time it may act again
    readonly Dictionary<uint, double> _checked = new();     // mount -> world time of its next riding check
    readonly HashSet<uint> _out = new();                    // riders down while mounted, their stay already rolled
    float _ride;
    Func<GameObject, ActHold>? _gate;

    bool WarTrained(Mount m) => m.Task >= 0 && Cell(_world.Resources.TwoDA(TaskTable), m.Task, "Label").Equals("warriding", StringComparison.OrdinalIgnoreCase);

    public void RideStep(float dt)
    {
        if ((_ride += dt) < 0.5f) return;
        _ride = 0;
        if (!On(_world)) return;
        var mounts = _world.System<ForkMountSystem>();
        var combat = _world.System<CombatSystem>();
        foreach (var mount in _world.AllObjects.OfType<Creature>().Where(c => !c.IsDead && !c.IsDestroyed && c.Locals.Ints.ContainsKey(IdLocal)).ToList())
        {
            if (mounts.RiderOf(mount) is not { IsDead: false } rider || Behind(_world, mount) is not var (_, m)) continue;
            if (rider.CurrentHitPoints <= 0)
            {
                // unconscious in the saddle: the saddle's chance to stay on
                int chance = m.Saddle < 0 ? 0 : Number(_world.Resources.TwoDA(SaddleTable), m.Saddle, "StayChance");
                if (_out.Add(rider.Id) && combat.Dice.Roll(100) > chance) { mounts.Throw(rider, ForkMountSystem.ReasonDeath); }
                continue;
            }
            _out.Remove(rider.Id);
            bool war = WarTrained(m);
            bool fighting = war ? combat.IsInCombat(mount) && combat.IsInCombat(rider) : combat.IsInCombat(rider) || combat.IsInCombat(mount);
            if (!fighting || _checked.GetValueOrDefault(mount.Id) > _world.Time) continue;
            _checked[mount.Id] = _world.Time + CombatSystem.RoundSeconds;
            if (!war) TurnEconomy.Note(_world, rider, TurnEconomy.Move);
            int dc = war ? 10 : 20;
            if (combat.Dice.Roll(20) + CreatureRules.SkillRank(_world, rider, ForkMountSystem.SkillRide) + RideAdjust(_world, rider, false) >= dc) continue;
            var stuck = war ? mount : rider;   // a war mount only loses its own attacks
            Hold(stuck);
            Tell(_world, rider, war ? "骑术检定失败：坐骑这一轮没有出手。" : "骑术检定失败：这一轮忙于控制坐骑。");
        }
    }

    void Hold(Creature c)
    {
        _held[c.Id] = _world.Time + CombatSystem.RoundSeconds;
        _gate ??= o => _held.TryGetValue(o.Id, out var until) && _world.Time < until ? ActHold.Hold : ActHold.None;
        if (!_world.ActGates.Asks(_gate)) _world.ActGates.Add(_gate);
    }
}
