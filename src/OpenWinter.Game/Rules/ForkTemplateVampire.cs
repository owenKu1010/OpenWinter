using System.Numerics;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 672 (template special qualities; tabletop rules with the new templates): fork_template's
/// Weakness (";": sun, water, holy, garlic, mirror — MM vampire), BloodDrain (dice of Constitution drain a round from a
/// creature it pins, MM p.250, healing itself 5) and HDStep (racial Hit Dice that many die sizes bigger: the half-dragon).
/// </summary>
public sealed class ForkTemplateVampire(World world) : IWorldSystem
{
    /// <summary>Creature int: it has been in sunlight one round and is destroyed on the next.</summary>
    public const string SunlitLocal = "OW_SUNLIT";
    /// <summary>Area int 1: its water runs. Creature int 1: it stands in running water (a trigger sets it).</summary>
    public const string RunningWaterArea = "OW_RUNNING_WATER", InWaterLocal = "OW_IN_RUNNING_WATER";
    /// <summary>Item local string "holy", "garlic" or "mirror" (";" between): using the item (Unique Power) presents it; held in a hand (garlic: worn anywhere) it keeps off the weak ones close by.</summary>
    public const string WardLocal = "OW_WARD";
    /// <summary>How close (metres) a held ward works, and how far a used one reaches when no creature is picked.</summary>
    public const float HeldReach = 2.5f, UsedReach = 3.5f;
    /// <summary>On one held at bay by a presented holy symbol, garlic or mirror: from whom, until when.</summary>
    public const string WardedByLocal = "OW_WARDED_BY", WardedUntilLocal = "OW_WARDED_UNTIL";
    const float Round = 6f;
    /// <summary>Request 780: the vampire's location local OW_COFFIN (a script sets it), its float while it rests there, the area int of a home.</summary>
    public const string CoffinLocal = "OW_COFFIN", RestingLocal = "OW_COFFIN_REST", HomeArea = "OW_PRIVATE_HOME", InvitedPrefix = "OW_INVITED_", CoffinTag = "OW_COFFIN_REST";
    const float DryEvery = 0.2f;
    readonly Dictionary<uint, System.Numerics.Vector3> _dry = new();

    float _wait, _look;
    public Func<string, int> Roll = ForkGraft.Roll;

    static IEnumerable<string> Cells(World w, Creature c, string column)
    {
        if (!c.Locals.Strings.ContainsKey(ForkTemplates.ListLocal) || !ForkTemplates.On(w)) yield break;
        var t = w.Resources.TwoDA(ForkTemplates.Table);
        if (Array.IndexOf(t.Columns, column) < 0) yield break;
        foreach (var label in ForkTemplates.Of(c))
            if (ForkTemplates.Row(w, label) is >= 0 and var row && t.Get(row, column).Trim() is { Length: > 0 } v && v != "****") yield return v;
    }

    public static bool Weak(World w, Creature c, string kind) => Rounds(w, c, kind, 1) > 0;

    /// <summary>
    /// 0 without that weakness; else the rounds it takes to destroy: "sun" or "water" alone, <paramref name="usual"/>; "sun:3",
    /// "water:5" (the lesser vampire of Savage Progressions), that many. The harshest of its rows counts.
    /// </summary>
    static int Rounds(World w, Creature c, string kind, int usual) => Cells(w, c, "Weakness")
        .SelectMany(v => v.Split(';', StringSplitOptions.TrimEntries)).Select(part => part.Split(':'))
        .Where(p => p[0].Equals(kind, StringComparison.OrdinalIgnoreCase))
        .Select(p => p.Length > 1 && int.TryParse(p[1], out int n) && n > 0 ? n : usual).DefaultIfEmpty(0).Min();

    /// <summary>Hit points racial Hit Dice gain from HDStep: each step up is a bigger die, to d12 at most; class levels' dice stay.</summary>
    public static int HitDiceBonus(World w, Creature c)
    {
        int steps = Cells(w, c, "HDStep").Sum(v => int.TryParse(v, out int n) ? n : 0);
        if (steps <= 0) return 0;
        bool max = w.System<ProgressionSystem>().AlwaysMaxHitPoints;
        int bonus = 0;
        foreach (var cc in c.Classes.Where(k => !ProgressionRules.IsPlayerClass(w, k.Class)))
        {
            int die = ProgressionRules.HitDie(w, cc.Class);
            if (die <= 0 || die >= 12) continue;
            int more = Math.Min(12, die + 2 * steps) - die;
            bonus += cc.Level * (max ? more : more / 2);
        }
        return bonus;
    }

    // ------------------------------------------------------------------ held at bay

    /// <summary>
    /// <paramref name="presenter"/> strongly presents a holy symbol, garlic or a mirror: a creature weak to it recoils and can't
    /// attack the presenter for a round. False when it has no such weakness.
    /// </summary>
    public static bool WardOff(World w, Creature presenter, Creature target, string kind)
    {
        kind = kind.Trim().ToLowerInvariant();
        // Request 780 (MM p.253): a wooden stake through the heart of one that can't defend itself destroys it.
        if (kind == "stake")
        {
            if (!Weak(w, target, kind) || !CombatVision.Helpless(target)) return false;
            target.Locals.Ints[ForkRebirth.NoRebirthLocal] = 1;
            HitPoints.Die(w, target, presenter.Id);
            return true;
        }
        if (kind is not ("holy" or "garlic" or "mirror") || !Weak(w, target, kind)) return false;
        target.Locals.Objects[WardedByLocal] = presenter.Id;
        target.Locals.Floats[WardedUntilLocal] = (float)(w.GameTime + Round);
        w.System<CombatSystem>().Stop(target, leaveCombat: false);
        return true;
    }

    static IEnumerable<string> Kinds(Item item) =>
        (item.Locals.Strings.GetValueOrDefault(WardLocal) ?? "").ToLowerInvariant().Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>The item is used: at the creature picked, else at every one close by. How many recoiled.</summary>
    public static int Present(World w, Creature presenter, Item item, Creature? at)
    {
        var kinds = Kinds(item).ToList();
        if (kinds.Count == 0 || presenter.Area is not { } area) return 0;
        var near = new List<Creature>();
        if (at != null && at != presenter) near.Add(at);
        else area.CreatureGrid.Near(presenter.Position, UsedReach, near);
        return near.Count(o => o != presenter && !o.IsDead && o.Area == area && Vector3.Distance(o.Position, presenter.Position) <= 10f
            && kinds.Count(kind => WardOff(w, presenter, o, kind)) > 0);
    }

    // a foe close by holds one up
    void Held(Creature c)
    {
        var kinds = new[] { "holy", "garlic", "mirror" }.Where(k => Weak(world, c, k)).ToList();
        if (kinds.Count == 0) return;
        var near = new List<Creature>();
        c.Area!.CreatureGrid.Near(c.Position, HeldReach, near);
        foreach (var other in near.Where(o => o != c && !o.IsDead && world.Factions.IsEnemyOf(o, c)))
            foreach (var (slot, item) in other.Equipment)
                if (Kinds(item).FirstOrDefault(k => kinds.Contains(k) && (k == "garlic" ? EquipSlot.Worn(slot) : slot is EquipSlot.RightHand or EquipSlot.LeftHand)) is { } kind
                    && WardOff(world, other, c, kind)) return;
    }

    /// <summary>
    /// Whether the creature stands in running water: its own int OW_IN_RUNNING_WATER; a trigger it is in that has OW_RUNNING_WATER
    /// (a string or an int); or water underfoot in an area that has it.
    /// </summary>
    public static bool InRunningWater(Creature c)
    {
        if (c.Locals.Ints.GetValueOrDefault(InWaterLocal) != 0) return true;
        if (c.Area is not { } area) return false;
        static bool Marked(GameObject o) => o.Locals.Ints.GetValueOrDefault(RunningWaterArea) != 0 || (o.Locals.Strings.GetValueOrDefault(RunningWaterArea) ?? "").Length > 0;
        int high = 0, low = 0;
        WorldObjects.AreaZones.Mark(area, c.Position, RunningWaterArea, ref high, ref low);   // a zone marks like a trigger
        return high != 0 || WorldObjects.AreaZones.Text(area, c.Position, RunningWaterArea) != null
            || area.Objects.OfType<Trigger>().Any(t => !t.IsDestroyed && Marked(t) && t.Contains(c.Position))
            || Marked(area) && area.Walkmesh.SurfaceAt(c.Position) is 6 or 17;
    }

    public static bool WardedFrom(World w, Creature attacker, uint target) =>
        attacker.Locals.Objects.Count > 0 && attacker.Locals.Objects.TryGetValue(WardedByLocal, out uint by) && by == target
        && attacker.Locals.Floats.GetValueOrDefault(WardedUntilLocal) > w.GameTime;

    // ------------------------------------------------------------------ each round

    /// <summary>
    /// Request 780, fork_template Coffin (game hours): a vampire brought to 0 that has a coffin (its location local OW_COFFIN)
    /// goes to it as mist instead, lies there helpless that long and gets up with 1 hit point. Without one, or struck down
    /// again while it lies there, it is destroyed. True when it went.
    /// </summary>
    public static bool ToCoffin(World w, Creature c)
    {
        if (Cells(w, c, "Coffin").LastOrDefault() is not { } cell || !int.TryParse(cell, out int hours) || hours <= 0) return false;
        if (!c.Locals.Locations.TryGetValue(CoffinLocal, out var coffin) || w.Get(coffin.Area) is not Area) return false;
        if (c.Locals.Floats.GetValueOrDefault(RestingLocal) > w.GameTime) return false;
        float seconds = hours * w.Clock.MinutesPerHour * 60f;
        c.Locals.Floats[RestingLocal] = (float)w.GameTime + seconds;
        c.Locals.Touch(RestingLocal);
        c.CurrentHitPoints = 1;
        w.MarkChanged(c);
        ActionQueues.Clear(w, c);
        w.Jump(c, coffin, teleport: true);
        var k = EffectConstants.Of(w);
        w.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_CUTSCENE_PARALYZE"], SubType = k.Supernatural, Creator = c.Id, SpellId = -1, Tag = CoffinTag }, k.Temporary, c, seconds);
        if (c.IsPC) w.Output?.SendMessage(c, "你化为雾气退回棺材，要躺一阵子才能起身。");
        return true;
    }

    /// <summary>Request 780: a home (area int OW_PRIVATE_HOME) one with the "invite" weakness can't enter unasked (its int OW_INVITED_ plus the area's tag).</summary>
    public static bool Uninvited(World w, Creature c, Area to) =>
        to != c.Area && to.Locals.Ints.GetValueOrDefault(HomeArea) != 0 && ForkTemplates.On(w) && Weak(w, c, "invite")
        && c.Locals.Ints.GetValueOrDefault(InvitedPrefix + to.Tag) == 0;

    /// <summary>Request 780, fork_template FamiliarOnly (words in a familiar's blueprint name): any other familiar will not come.</summary>
    public static bool FamiliarAllowed(World w, Creature c, string resref)
    {
        var words = Cells(w, c, "FamiliarOnly").SelectMany(v => v.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).ToList();
        return words.Count == 0 || words.Any(word => resref.Contains(word, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>It will not walk into running water ("water" weakness): one that moved there by itself is back where it was. One thrown in stays.</summary>
    public void Shy(Creature c)
    {
        if (!InRunningWater(c)) { _dry[c.Id] = c.Position; return; }
        if (!_dry.TryGetValue(c.Id, out var back) || CombatVision.Helpless(c) || c.MoveDirection == System.Numerics.Vector3.Zero && !c.Actions.Any()) return;
        ActionQueues.Clear(world, c);
        c.MoveDirection = System.Numerics.Vector3.Zero;
        world.Jump(c, new Location(c.Area!.Id, back, c.FacingDegrees), teleport: true);
        if (c.IsPC) world.Output?.SendMessage(c, "你无法渡过流水。");
    }

    public void Step(float dt)
    {
        if ((_look += dt) >= DryEvery)
        {
            _look = 0;
            if (ForkTemplates.On(world))
                foreach (var c in world.AllObjects.OfType<Creature>().Where(c => c.Area != null && !c.IsDead && !c.IsDestroyed && c.Locals.Strings.ContainsKey(ForkTemplates.ListLocal)).ToList())
                    if (Weak(world, c, "water")) Shy(c);
        }
        if ((_wait += dt) < Round) return;
        _wait = 0;
        if (!ForkTemplates.On(world)) return;
        foreach (var c in world.AllObjects.OfType<Creature>().Where(c => c.Area != null && !c.IsDead && !c.IsDestroyed && c.Locals.Strings.ContainsKey(ForkTemplates.ListLocal)).ToList())
        {
            if (Weak(world, c, "sun") && Sun(c)) continue;
            if (Weak(world, c, "water") && Water(c)) continue;
            Held(c);
            Drain(c);
        }
    }

    /// <summary>Destroyed for good: nothing of its returns.</summary>
    void Destroy(Creature c)
    {
        c.Locals.Ints[ForkRebirth.NoRebirthLocal] = 1;
        HitPoints.Die(world, c, GameObject.InvalidId);
    }

    /// <summary>One round of sunlight leaves it a move or a standard action; the next destroys it (MM p.253). True when destroyed.</summary>
    public bool Sun(Creature c)
    {
        bool lit = c.Area is { IsInterior: false, IsUnderground: false } && world.Clock.IsDay;
        if (!lit) { c.Locals.Ints.Remove(SunlitLocal); return false; }
        int rounds = c.Locals.Ints.GetValueOrDefault(SunlitLocal) + 1;
        if (rounds >= Math.Max(2, Rounds(world, c, "sun", 2))) { Destroy(c); return true; }
        c.Locals.Ints[SunlitLocal] = rounds;
        var k = EffectConstants.Of(world);
        world.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_SLOW"], SubType = k.Extraordinary, Creator = c.Id, SpellId = -1 }, k.Temporary, c, Round);
        if (c.IsPC) world.Output?.SendMessage(c, "The sunlight is destroying you. Get out of it at once.");
        return false;
    }

    /// <summary>A third of its hit points a round in running water, destroyed in the third (MM p.253). True when destroyed.</summary>
    public bool Water(Creature c)
    {
        if (!InRunningWater(c)) return false;
        CreatureRules.EnsureInit(world, c);
        int parts = Math.Max(1, Rounds(world, c, "water", 3));
        int share = (c.MaxHitPoints + parts - 1) / parts;
        if (c.CurrentHitPoints <= share) { Destroy(c); return true; }
        c.CurrentHitPoints -= share;
        world.MarkChanged(c);
        return false;
    }

    void Drain(Creature c)
    {
        // dice, then optionally ":damage" (ability damage, which heals with rest), ":tempN" (N temporary hit points instead of healing 5)
        // and ":cap" (request 780, the half-vampire: no more Constitution in a game hour than its own Constitution modifier)
        if (Cells(world, c, "BloodDrain").LastOrDefault() is not { } cell) return;
        var words = cell.ToLowerInvariant().Split(':', StringSplitOptions.TrimEntries);
        string dice = words[0];
        int temp = words.Select(p => p.StartsWith("temp") && int.TryParse(p[4..], out int n) ? n : 0).Max();
        var combat = world.System<CombatSystem>();
        var near = new List<Creature>();
        c.Area!.CreatureGrid.Near(c.Position, 6f, near);
        var victim = near.FirstOrDefault(o => o != c && !o.IsDead && combat.PinnedBy(o) == c && o.Race != NwRules.RacialTypeUndead && o.Race != CombatK.RaceConstruct);
        if (victim == null) return;
        int amount = Math.Max(1, int.TryParse(dice, out int flat) ? flat : Roll(dice));
        if (words.Contains("cap") && (amount = TakeFromHour(world, c, amount)) <= 0) return;
        ForkTemplateCond.Fed(world, c, "blood");   // request 696: a need:blood row is met by drinking
        var k = EffectConstants.Of(world);
        var drain = new Effect { Type = k["EFFECT_TYPE_ABILITY_DECREASE"], SubType = k.Supernatural, Creator = c.Id, SpellId = -1 };
        drain.Ints[0] = NwRules.AbilityCon;
        drain.Ints[1] = amount;
        if (words.Contains("damage")) drain.Ints[2] = 1;
        world.System<EffectSystem>().Apply(drain, k.Permanent, victim, 0);
        if (temp <= 0) { HitPoints.Heal(world, c, 5); return; }
        var more = new Effect { Type = k["EFFECT_TYPE_TEMPORARY_HITPOINTS"], SubType = k.Supernatural, Creator = c.Id, SpellId = -1 };
        more.Ints[0] = temp;
        world.System<EffectSystem>().Apply(more, k.Temporary, c, world.Clock.HourMs / 1000f);   // an hour
    }

    /// <summary>Creature local string: when the hour of drinking began (calendar milliseconds) and the points taken in it.</summary>
    public const string BloodHourLocal = "OW_BLOOD_HOUR";

    /// <summary>How much of <paramref name="wanted"/> the hour still allows (its Constitution modifier in all), counting it as taken.</summary>
    public static int TakeFromHour(World w, Creature c, int wanted)
    {
        var parts = (c.Locals.Strings.GetValueOrDefault(BloodHourLocal) ?? "").Split('|');
        long now = w.Clock.TotalMs, since = 0;
        int taken = 0;
        if (parts.Length != 2 || !long.TryParse(parts[0], out since) || now - since >= w.Clock.HourMs || !int.TryParse(parts[1], out taken)) { since = now; taken = 0; }
        int can = Math.Clamp(CreatureRules.AbilityModifier(w, c, NwRules.AbilityCon) - taken, 0, wanted);
        c.Locals.Strings[BloodHourLocal] = since + "|" + (taken + can);
        c.Locals.Touch(BloodHourLocal);
        return can;
    }
}
