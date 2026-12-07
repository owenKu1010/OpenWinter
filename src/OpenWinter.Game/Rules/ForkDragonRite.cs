using System.Numerics;
using System.Text.Json;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Requests;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The dragonborn's rite of rebirth, server side (request 425; Races of the Dragon p.8-11, tabletop rules only). The
/// feat 26678 or the spell 19600 opens the "dragon-rite" notify (docs/NOTIFY.md) on that player's client, which draws
/// the window; every rule is decided here. The requests "dragon-rite" (the state), "dragon-rite-start", "dragon-rite-abandon"
/// and "dragon-rite-finish" are each answered with the state again.
/// <para>
/// Starting checks the conditions again and takes 100 gold and one scale. The rite then takes 48 game hours: 24 of
/// fasting (any time), then 24 of sleep (only the time the character is resting counts, and a finished rest's hours
/// pass at once, see <see cref="Slept"/>). Fighting, moving away, or putting on any gear starts it over (nothing is
/// given back, nor for abandoning it). When the hours are full the player chooses: the aspect, what to give back for
/// the debts the new race leaves (<see cref="ForkRaceOverlay"/>) and one feat to swap for a dragon-blood feat. The
/// finish then lays the overlay row over the race (data: the rite table), pays the debts, records the aspect for good,
/// takes the age modifiers off and swaps the feats. Progress is kept in the character's locals.
/// </para>
/// </summary>
public sealed class ForkDragonRite : IWorldSystem
{
    public const string NotifyKind = "dragon-rite";
    public const int EntryFeat = 26678, EntrySpell = 19600, Cost = 100, Hours = 48, PhaseHours = 24;
    public const string ScaleResRef = "zh_it_mdscale";
    public const string AspectTable = "fork_dragonaspect", RiteTable = "fork_dragonrite", BloodTable = "fork_dragonblood";
    /// <summary>Creature locals: 1 the rite runs, 2 its hours are full and the player is to choose; the hours done in thousandths of an hour; the aspect (row + 1) chosen for good.</summary>
    public const string StageLocal = "OW_DRAGON_RITE", FastLocal = "OW_DRAGON_RITE_FAST", SleepLocal = "OW_DRAGON_RITE_SLEEP", AspectLocal = "OW_DRAGON_ASPECT";
    const int GearSlots = 0x3FFF, Full = PhaseHours * 1000;

    /// <summary>Why a finish was refused (the state's "error").</summary>
    public enum Refusal { None, NotChoosing, BadAspect, NoRow, BadFeats, BadSkills, BadSwap, NotLaid }

    public sealed record Choice(IReadOnlyList<int> Feats, IReadOnlyList<(int Skill, int Ranks)> Skills, int Aspect, int SwapFrom, int SwapTo);

    sealed class Watch { public long Ms; public Vector3 At; public uint Area; public string Json = ""; }

    readonly World _world;
    readonly Dictionary<uint, Watch> _watch = new();
    float _timer;

    public ForkDragonRite(World world) { _world = world; }

    public int Order => 105;

    // ---------------------------------------------------------------------------------------------------- data

    public static bool Classic(World w) => !ForkRaceGaps.Tabletop(w);

    /// <summary>The racialtypes.2da row the race lays over its own (the rite table), or -1: that race cannot take the rite.</summary>
    public static int OverlayFor(World w, int race)
    {
        var t = w.Resources.TwoDA(RiteTable);
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "Race", -1) == race && t.GetInt(i, "Overlay", -1) >= 0) return t.GetInt(i, "Overlay", -1);
        return -1;
    }

    static string Text(World w, string cell, string fallback)
    {
        if (uint.TryParse(cell, out uint strref)) return w.Resources.TlkString(strref) is { Length: > 0 } s ? s : fallback;
        return cell.Length > 0 && cell != "****" ? cell : fallback;
    }

    /// <summary>The aspects the table offers: row, name, description, the feat it grants.</summary>
    public static List<(int Id, string Name, string Desc, int Feat)> Aspects(World w)
    {
        var t = w.Resources.TwoDA(AspectTable);
        var list = new List<(int, string, string, int)>();
        for (int i = 0; i < t.RowCount; i++)
        {
            int feat = t.GetInt(i, "Feat", -1);
            if (t.Get(i, "Label").Length == 0 || feat < 0) continue;
            list.Add((i, Text(w, t.Get(i, "Name"), t.Get(i, "Label")), Text(w, t.Get(i, "Desc"), ""), feat));
        }
        return list;
    }

    /// <summary>The dragon-blood feats the table lists (what a swapped feat can become).</summary>
    public static List<int> Blood(World w)
    {
        var t = w.Resources.TwoDA(BloodTable);
        var list = new List<int>();
        for (int i = 0; i < t.RowCount; i++)
        {
            int f = t.GetInt(i, "Feat", -1);
            if (f >= 0 && !list.Contains(f)) list.Add(f);
        }
        return list;
    }

    public static string FeatName(World w, int feat)
    {
        var t = w.Resources.TwoDA("feat");
        return Text(w, t.Get(feat, "FEAT"), t.Get(feat, "LABEL"));
    }

    static string SkillName(World w, int skill)
    {
        var t = w.Resources.TwoDA("skills");
        return Text(w, t.Get(skill, "Name"), t.Get(skill, "Label"));
    }

    /// <summary>The aspect chosen for good (a row of the aspect table), or -1.</summary>
    public static int AspectOf(Creature c) => c.Locals.Ints.GetValueOrDefault(AspectLocal) - 1;

    /// <summary>0 not begun, 1 running, 2 its hours are full.</summary>
    public static int Stage(Creature c) => c.Locals.Ints.GetValueOrDefault(StageLocal);

    /// <summary>The hours of each part done (fast, sleep), whole hours.</summary>
    public static (int Fast, int Sleep) Done(Creature c) =>
        (Math.Min(PhaseHours, c.Locals.Ints.GetValueOrDefault(FastLocal) / 1000), Math.Min(PhaseHours, c.Locals.Ints.GetValueOrDefault(SleepLocal) / 1000));

    static IEnumerable<Item> Carried(World w, Creature c) =>
        w.Inventory.AllItems(c).Where(i => !i.IsDestroyed && i.ResRef.Equals(ScaleResRef, StringComparison.OrdinalIgnoreCase) && !c.Equipment.ContainsValue(i));

    public static int Scales(World w, Creature c) => Carried(w, c).Sum(i => Math.Max(1, i.StackSize));

    static bool Geared(Creature c) => c.Equipment.Any(kv => (kv.Key & GearSlots) != 0 && !kv.Value.IsDestroyed);

    /// <summary>The conditions to start, each with whether it holds and (when not) what is lacking.</summary>
    public static List<(string Code, bool Ok, string Need)> Checks(World w, Creature c) =>
    [
        ("pnp", !Classic(w), "The rite is for the tabletop rules"),
        ("race", OverlayFor(w, c.Race) >= 0, "Your race can't take the rite yet"),
        ("humanoid", CreatureRules.IsHumanoid(w, c), "Only a humanoid can take the rite"),
        ("alignment", c.GoodEvil > 30, "Only one who is not evil can take the rite"),
        ("int", CreatureRules.AbilityScore(w, c, NwRules.AbilityInt, baseOnly: true) >= 3, "Intelligence 3 or more"),
        ("scale", Scales(w, c) >= 1, "One dragon scale"),
        ("gold", c.Gold >= Cost, $"{Cost} gold"),
        ("gear", !Geared(c), "Take off all your gear"),
        ("once", ForkRaceOverlay.Of(c) < 0 && AspectOf(c) < 0, "The rite can be taken only once"),
    ];

    // ---------------------------------------------------------------------------------------------------- state

    /// <summary>The notify's data.</summary>
    public static Dictionary<string, object?> Describe(World w, Creature c, Refusal error = Refusal.None)
    {
        var d = new Dictionary<string, object?>();
        if (Classic(w)) { d["stage"] = "classic"; return d; }
        int stage = Stage(c);
        d["stage"] = stage == 2 ? "choose" : stage == 1 ? "running" : AspectOf(c) >= 0 ? "done" : "check";
        d["checks"] = Checks(w, c).Select(k => new { code = k.Code, ok = k.Ok, need = k.Ok ? "" : k.Need }).ToList();
        d["gold"] = c.Gold;
        d["scales"] = Scales(w, c);
        d["hours"] = Hours;
        var (fast, sleep) = Done(c);
        if (stage == 1) d["running"] = new { fast, sleep };
        if (stage == 2) d["choose"] = Choosing(w, c);
        if (error != Refusal.None) d["error"] = error.ToString();
        return d;
    }

    static List<int> RaceFeatsOf(World w, int race) => race >= 0 ? ProgressionRules.RaceFeats(w, race) : [];

    /// <summary>The feats that could be given back or swapped: its own choices, not what its race or classes gave nor the rite's.</summary>
    static List<int> Own(World w, Creature c, int overlay)
    {
        var not = new HashSet<int>(RaceFeatsOf(w, c.Race)) { EntryFeat };
        foreach (int f in RaceFeatsOf(w, overlay)) not.Add(f);
        foreach (var a in Aspects(w)) not.Add(a.Feat);
        foreach (int f in Blood(w)) not.Add(f);
        foreach (var cl in c.Classes)
            foreach (var kv in ProgressionRules.ClassFeats(w, cl.Class))
                if ((kv.Value.Granted > 0 && cl.Level >= kv.Value.Granted) || (kv.Value.Lists & 0b1000) != 0) not.Add(kv.Key);
        return c.Feats.Distinct().Where(f => !not.Contains(f)).OrderBy(f => f).ToList();
    }

    static object Choosing(World w, Creature c)
    {
        int overlay = OverlayFor(w, c.Race);
        var (skillDebt, featDebt) = ForkRaceOverlay.Preview(w, c, overlay);
        var own = Own(w, c, overlay);
        var skills = new List<object>();
        var table = w.Resources.TwoDA("skills");
        for (int s = 0; s < c.Skills.Length; s++)
            if (c.Skills[s] > 0 && table.Get(s, "Label").Length > 0) skills.Add(new { skill = s, name = SkillName(w, s), ranks = c.Skills[s] });
        return new
        {
            featDebt,
            skillDebt,
            feats = own.Select(f => new { feat = f, name = FeatName(w, f) }).ToList(),
            skills,
            aspects = Aspects(w).Select(a => new { id = a.Id, name = a.Name, desc = a.Desc }).ToList(),
            swapFrom = own.Select(f => new { feat = f, name = FeatName(w, f) }).ToList(),
            swapTo = Blood(w).Where(f => !c.Feats.Contains(f)).Select(f => new { feat = f, name = FeatName(w, f) }).ToList(),
        };
    }

    /// <summary>Sends the player the state.</summary>
    public static void Send(World w, Creature c, Refusal error = Refusal.None)
    {
        if (!c.HasPlayer) return;
        var data = Describe(w, c, error);
        if (w.System<ForkDragonRite>()._watch.TryGetValue(c.Id, out var seen)) seen.Json = JsonSerializer.Serialize(data);
        w.Output?.Notify(NotifyKind, c, data, c);
    }

    // ---------------------------------------------------------------------------------------------------- actions

    /// <summary>The feat or the spell was used: opens the window. False when it is not the rite's.</summary>
    public static bool Entered(World w, Creature c, int feat, int spell)
    {
        if (feat != EntryFeat && spell != EntrySpell) return false;
        Send(w, c);
        return true;
    }

    /// <summary>Takes the gold and a scale and begins; false when a condition fails (nothing is taken).</summary>
    public static bool Start(World w, Creature c)
    {
        if (Classic(w) || Stage(c) != 0 || c.IsDead || c.Area == null || Checks(w, c).Any(k => !k.Ok)) return false;
        w.Inventory.AddGold(c, -Cost);
        if (Carried(w, c).FirstOrDefault() is { } scale)
        {
            if (scale.StackSize > 1) { scale.StackSize--; w.MarkChanged(scale); }
            else w.Inventory.DestroyItem(scale);
        }
        c.Locals.Ints[StageLocal] = 1;
        c.Locals.Ints.Remove(FastLocal);
        c.Locals.Ints.Remove(SleepLocal);
        c.Locals.Touch(StageLocal);
        w.System<ForkDragonRite>()._watch.Remove(c.Id);
        return true;
    }

    /// <summary>Gives the rite up (what it cost is not given back).</summary>
    public static bool Abandon(World w, Creature c)
    {
        if (Stage(c) == 0) return false;
        foreach (var name in new[] { StageLocal, FastLocal, SleepLocal }) c.Locals.Ints.Remove(name);
        w.System<ForkDragonRite>()._watch.Remove(c.Id);
        return true;
    }

    /// <summary>Finishes the rite with the player's choices; <see cref="Refusal.None"/> when it is done.</summary>
    public static Refusal Finish(World w, Creature c, Choice pick)
    {
        if (Classic(w) || Stage(c) != 2) return Refusal.NotChoosing;
        int aspectAt = Aspects(w).FindIndex(a => a.Id == pick.Aspect);
        if (aspectAt < 0) return Refusal.BadAspect;
        int aspectFeat = Aspects(w)[aspectAt].Feat;
        int overlay = OverlayFor(w, c.Race);
        if (overlay < 0) return Refusal.NoRow;
        var (skillDebt, featDebt) = ForkRaceOverlay.Preview(w, c, overlay);
        var own = Own(w, c, overlay);
        if (pick.Feats.Count != featDebt || pick.Feats.Distinct().Count() != featDebt || pick.Feats.Any(f => !own.Contains(f))) return Refusal.BadFeats;
        if (pick.Skills.Sum(s => s.Ranks) != skillDebt || pick.Skills.Any(s => s.Ranks <= 0 || s.Skill < 0 || s.Skill >= c.Skills.Length)
            || pick.Skills.GroupBy(s => s.Skill).Any(g => g.Sum(s => s.Ranks) > c.Skills[g.Key])) return Refusal.BadSkills;
        if ((pick.SwapFrom == 0) != (pick.SwapTo == 0)) return Refusal.BadSwap;
        if (pick.SwapFrom != 0 && (!own.Contains(pick.SwapFrom) || pick.Feats.Contains(pick.SwapFrom)
            || !Blood(w).Contains(pick.SwapTo) || c.Feats.Contains(pick.SwapTo))) return Refusal.BadSwap;

        if (ForkRaceOverlay.Lay(w, c, overlay) != ForkRaceOverlay.Done) return Refusal.NotLaid;
        foreach (int f in pick.Feats) c.Feats.Remove(f);
        foreach (var (skill, ranks) in pick.Skills) c.Skills[skill] -= ranks;
        c.Locals.Ints.Remove(ForkRaceOverlay.FeatDebtLocal);
        c.Locals.Ints.Remove(ForkRaceOverlay.SkillDebtLocal);
        if (pick.SwapFrom != 0) { c.Feats.Remove(pick.SwapFrom); c.Feats.Add(pick.SwapTo); }
        if (!c.Feats.Contains(aspectFeat)) c.Feats.Add(aspectFeat);
        c.Locals.Ints[AspectLocal] = pick.Aspect + 1;
        c.Locals.Touch(AspectLocal);
        foreach (var name in new[] { StageLocal, FastLocal, SleepLocal }) c.Locals.Ints.Remove(name);
        ForkAging.Reborn(w, c);                            // a new adult body (Races of the Dragon p.10): the years' marks are gone, the years go on
        CreatureRules.SyncHitPoints(w, c);
        w.System<ForkDragonRite>()._watch.Remove(c.Id);
        return Refusal.None;
    }

    /// <summary>A finished rest's hours pass at once: they are the sleeping of every character in the second half of the rite.</summary>
    public static void Slept(IEnumerable<Creature> players, int hours)
    {
        foreach (var c in players)
        {
            if (Stage(c) != 1 || c.Locals.Ints.GetValueOrDefault(FastLocal) < Full) continue;
            c.Locals.Ints[SleepLocal] = Math.Min(Full, c.Locals.Ints.GetValueOrDefault(SleepLocal) + hours * 1000);
            c.Locals.Touch(SleepLocal);
        }
    }

    // ---------------------------------------------------------------------------------------------------- time

    public void Step(float dt)
    {
        _timer -= dt;
        if (_timer > 0 || _world.Output == null) return;
        _timer = 1f;
        var live = new HashSet<uint>();
        foreach (var pc in _world.ConnectedPCs.ToList())
        {
            if (pc.IsDestroyed || pc.IsDMAvatar || !pc.HasPlayer || Stage(pc) != 1) continue;
            live.Add(pc.Id);
            Tick(pc);
        }
        foreach (var id in _watch.Keys.ToList()) if (!live.Contains(id)) _watch.Remove(id);
    }

    /// <summary>Request 687 M: the hours of a rite under way are full now.</summary>
    public bool FinishNow(Creature c)
    {
        if (Stage(c) != 1) return false;
        c.Locals.Ints[FastLocal] = c.Locals.Ints[SleepLocal] = Full;
        c.Locals.Ints[StageLocal] = 2;
        c.Locals.Touch(FastLocal); c.Locals.Touch(SleepLocal); c.Locals.Touch(StageLocal);
        _watch.Remove(c.Id);
        Send(_world, c);
        return true;
    }

    /// <summary>One look at a character whose rite runs: the game time that passed counts, or the rite starts over.</summary>
    public void Tick(Creature c)
    {
        if (Classic(_world)) return;
        long now = _world.Clock.TotalMs;
        bool fresh = !_watch.TryGetValue(c.Id, out var s);
        s ??= _watch[c.Id] = new Watch { Ms = now, At = c.Position, Area = c.Area?.Id ?? 0 };
        long passed = Math.Max(0, now - s.Ms);
        s.Ms = now;
        if (c.IsDead || c.Area == null) return;
        bool moved = !fresh && (c.Area.Id != s.Area || Vector3.Distance(c.Position, s.At) > 0.75f);
        if (c.InCombat || Geared(c) || moved)
        {
            c.Locals.Ints.Remove(FastLocal);
            c.Locals.Ints.Remove(SleepLocal);
            s.At = c.Position; s.Area = c.Area.Id;
            _world.Output?.SendMessage(c, "The rite is broken: it must begin again.");
            Send(_world, c);
            return;
        }
        int thousandths = (int)Math.Min(Full, passed * 1000 / Math.Max(1, _world.Clock.HourMs));
        int fast = c.Locals.Ints.GetValueOrDefault(FastLocal), sleep = c.Locals.Ints.GetValueOrDefault(SleepLocal);
        if (fast < Full) fast = Math.Min(Full, fast + thousandths);
        else if (c.IsResting) sleep = Math.Min(Full, sleep + thousandths);
        c.Locals.Ints[FastLocal] = fast;
        c.Locals.Ints[SleepLocal] = Math.Max(sleep, c.Locals.Ints.GetValueOrDefault(SleepLocal));
        c.Locals.Touch(FastLocal); c.Locals.Touch(SleepLocal);
        if (fast >= Full && c.Locals.Ints[SleepLocal] >= Full)
        {
            c.Locals.Ints[StageLocal] = 2;
            Send(_world, c);
            return;
        }
        if (JsonSerializer.Serialize(Describe(_world, c)) != s.Json) Send(_world, c);
    }

    // ---------------------------------------------------------------------------------------------------- requests

    [ClientRequest(NotifyKind)]
    static void Ask(Request r) => Send(r.World, r.Player);

    [ClientRequest("dragon-rite-start")]
    static void StartIt(Request r)
    {
        if (!Start(r.World, r.Player)) r.World.Output?.SendMessage(r.Player, "You can't begin the rite.");
        Send(r.World, r.Player);
    }

    [ClientRequest("dragon-rite-abandon")]
    static void AbandonIt(Request r)
    {
        Abandon(r.World, r.Player);
        Send(r.World, r.Player);
    }

    [ClientRequest("dragon-rite-finish")]
    static void FinishIt(Request r)
    {
        var feats = new List<int>();
        if (r.Element("feats") is { ValueKind: JsonValueKind.Array } a)
            foreach (var e in a.EnumerateArray().Take(64)) if (e.TryGetInt32(out int f)) feats.Add(f);
        var skills = new List<(int, int)>();
        if (r.Element("skills") is { ValueKind: JsonValueKind.Array } b)
            foreach (var e in b.EnumerateArray().Take(64))
                if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty("skill", out var sk) && sk.TryGetInt32(out int skill)
                    && e.TryGetProperty("ranks", out var rk) && rk.TryGetInt32(out int ranks)) skills.Add((skill, ranks));
        var result = Finish(r.World, r.Player, new Choice(feats, skills, r.Int("aspect", -1), r.Int("swapFrom"), r.Int("swapTo")));
        if (result != Refusal.None) r.World.Output?.SendMessage(r.Player, "The rite can't be finished with these choices.");
        Send(r.World, r.Player, result);
    }
}
