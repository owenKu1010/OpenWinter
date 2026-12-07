using System.Numerics;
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
    /// <summary>On one held at bay by a presented holy symbol, garlic or mirror: from whom, until when.</summary>
    public const string WardedByLocal = "OW_WARDED_BY", WardedUntilLocal = "OW_WARDED_UNTIL";
    const float Round = 6f;

    float _wait;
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
        if (kind is not ("holy" or "garlic" or "mirror") || !Weak(w, target, kind)) return false;
        target.Locals.Objects[WardedByLocal] = presenter.Id;
        target.Locals.Floats[WardedUntilLocal] = (float)(w.GameTime + Round);
        w.System<CombatSystem>().Stop(target, leaveCombat: false);
        return true;
    }

    public static bool WardedFrom(World w, Creature attacker, uint target) =>
        attacker.Locals.Objects.Count > 0 && attacker.Locals.Objects.TryGetValue(WardedByLocal, out uint by) && by == target
        && attacker.Locals.Floats.GetValueOrDefault(WardedUntilLocal) > w.GameTime;

    // ------------------------------------------------------------------ each round

    public void Step(float dt)
    {
        if ((_wait += dt) < Round) return;
        _wait = 0;
        if (!ForkTemplates.On(world)) return;
        foreach (var c in world.AllObjects.OfType<Creature>().Where(c => c.Area != null && !c.IsDead && !c.IsDestroyed && c.Locals.Strings.ContainsKey(ForkTemplates.ListLocal)).ToList())
        {
            if (Weak(world, c, "sun") && Sun(c)) continue;
            if (Weak(world, c, "water") && Water(c)) continue;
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
        bool wet = c.Locals.Ints.GetValueOrDefault(InWaterLocal) != 0
            || c.Area!.Locals.Ints.GetValueOrDefault(RunningWaterArea) != 0 && c.Area.Walkmesh.SurfaceAt(c.Position) is 6 or 17;
        if (!wet) return false;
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
        // dice, then optionally ":damage" (ability damage, which heals with rest) and ":tempN" (N temporary hit points instead of healing 5)
        if (Cells(world, c, "BloodDrain").LastOrDefault() is not { } cell) return;
        var words = cell.ToLowerInvariant().Split(':', StringSplitOptions.TrimEntries);
        string dice = words[0];
        int temp = words.Select(p => p.StartsWith("temp") && int.TryParse(p[4..], out int n) ? n : 0).Max();
        var combat = world.System<CombatSystem>();
        var near = new List<Creature>();
        c.Area!.CreatureGrid.Near(c.Position, 6f, near);
        var victim = near.FirstOrDefault(o => o != c && !o.IsDead && combat.PinnedBy(o) == c && o.Race != NwRules.RacialTypeUndead && o.Race != CombatK.RaceConstruct);
        if (victim == null) return;
        var k = EffectConstants.Of(world);
        var drain = new Effect { Type = k["EFFECT_TYPE_ABILITY_DECREASE"], SubType = k.Supernatural, Creator = c.Id, SpellId = -1 };
        drain.Ints[0] = NwRules.AbilityCon;
        drain.Ints[1] = Math.Max(1, int.TryParse(dice, out int flat) ? flat : Roll(dice));
        if (words.Contains("damage")) drain.Ints[2] = 1;
        world.System<EffectSystem>().Apply(drain, k.Permanent, victim, 0);
        if (temp <= 0) { HitPoints.Heal(world, c, 5); return; }
        var more = new Effect { Type = k["EFFECT_TYPE_TEMPORARY_HITPOINTS"], SubType = k.Supernatural, Creator = c.Id, SpellId = -1 };
        more.Ints[0] = temp;
        world.System<EffectSystem>().Apply(more, k.Temporary, c, 3600f);
    }
}
