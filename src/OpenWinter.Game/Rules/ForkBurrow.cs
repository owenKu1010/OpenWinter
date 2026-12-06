using System.Numerics;
using System.Runtime.CompilerServices;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// What can be done about a burrower under the tabletop rules (the classic rules have none of it): foes ready for it
/// strike as it comes up (<see cref="CombatSystem.StrikeSurfacing"/>), creatures with tremorsense or blindsight see the
/// ground move where it is (though they still can't reach it), an earthquake drives it out, and after attacking it
/// stays up for a round. A monster whose local <see cref="HuntsLocal"/> is 1 burrows up to foes by itself.
/// Under either rules, burrowers can fight each other under the ground: neither sees the other (half the swings miss),
/// and whoever finds the other must feel it (tremorsense, blindsense) or bump into it. With <see cref="HuntsLocal"/> 2
/// (a dragon companion told to) a creature goes down after a foe that has dug in, and bites it there.
/// </summary>
public static class ForkBurrow
{
    /// <summary>On an observer: its tremorsense, in feet.</summary>
    public const string TremorLocal = "OW_TREMOR";
    /// <summary>On a creature with a burrow speed: 1 = it burrows up to foes that are out of reach; 2 = it also goes after foes under the ground.</summary>
    public const string HuntsLocal = "OW_BURROW_HUNTS";

    /// <summary>The Earthquake spell's 80 feet.</summary>
    public const float EarthquakeRadius = 24.4f;
    public const float Round = 6f;
    const float DustEvery = 2f, DustAfter = 0.5f, HuntFrom = 8f, HuntGivesUp = 30f;
    const int DustVfx = 460;                       // VFX_IMP_DUST_EXPLOSION

    sealed class State
    {
        public double NoDigUntil, NoHuntUntil, NextDust, UnderSince;
        public Vector3 DustAt;
        public bool Forced;
        public uint Prey = GameObject.InvalidId;
        public Creature? Below;
    }

    /// <summary>
    /// Monsters that burrow by their kind (request 57): fork_burrow.2da, columns ResRef (a blueprint, or ****),
    /// Appearance (an appearance.2da row, or ****), Burrow and Tremor in feet, Hunts (<see cref="HuntsLocal"/>). A row
    /// answers by blueprint first, then by appearance.
    /// </summary>
    public const string Table = "fork_burrow";

    /// <summary>
    /// A creature the rules play, entering the world under the tabletop rules without a burrow speed of its own, takes its
    /// kind's from <see cref="Table"/>. Locals a blueprint or a script gave it are kept.
    /// </summary>
    public static void FromTable(World w, Creature c)
    {
        if (c.Player != null || !ForkClassRules.Pnp(w) || c.Locals.Ints.ContainsKey(CreatureRules.BurrowSpeedLocal)) return;
        var table = w.Resources.TwoDA(Table);
        int found = -1;
        for (int r = 0; r < table.RowCount; r++)
        {
            string blueprint = table.Get(r, "ResRef");
            if (blueprint.Length > 0 && c.ResRef.Length > 0 && blueprint.Equals(c.ResRef, StringComparison.OrdinalIgnoreCase)) { found = r; break; }
            if (found < 0 && blueprint.Length == 0 && table.GetInt(r, "Appearance", -1) == c.AppearanceType) found = r;
        }
        if (found < 0) return;
        void Give(string local, string column)
        {
            if (table.GetInt(found, column, 0) is > 0 and var value && !c.Locals.Ints.ContainsKey(local)) c.Locals.Ints[local] = value;
        }
        Give(CreatureRules.BurrowSpeedLocal, "Burrow");
        Give(TremorLocal, "Tremor");
        Give(HuntsLocal, "Hunts");
    }

    static readonly ConditionalWeakTable<Creature, State> _states = new();
    static State Of(Creature c) => _states.GetValue(c, _ => new());

    /// <summary>Whether the rules let it dig in now: not within a round of its last swing, or of being driven out.</summary>
    public static bool MayDig(World w, Creature c)
    {
        if (!ForkClassRules.Pnp(w)) return true;
        if (_states.TryGetValue(c, out var s) && w.Time < s.NoDigUntil) return false;
        return w.System<CombatSystem>().TryState(c) is not { } fight || w.Time >= fight.LastSwingAt + Round;
    }

    /// <summary>Whether something is driving it out of the ground, wherever it is.</summary>
    public static bool Forced(Creature c) => _states.TryGetValue(c, out var s) && s.Forced;

    /// <summary>Whether the observer feels where a creature under the ground is: tremorsense (feet on the ground) or blindsight.</summary>
    public static bool Pinpoints(World w, Creature observer, Creature under)
    {
        if (!ForkClassRules.Pnp(w) || observer == under || observer.IsDead || ForkUnaware.Of(observer, under) || observer.Area == null || observer.Area != under.Area) return false;
        int tremor = CreatureRules.IsFlying(observer) ? 0 : observer.Locals.Ints.GetValueOrDefault(TremorLocal);
        int feet = Math.Max(tremor, CreatureRules.BlindsightFeet(w, observer));
        return feet > 0 && Vector3.Distance(observer.Position, under.Position) <= feet * (double)CreatureRules.FeetToMeters;
    }

    /// <summary>How far (m) a grounded observer feels the ground it stands on tremble (<see cref="TremorLocal"/>, request 469; tabletop rules); 0 flying or without it.</summary>
    public static float TremorMetres(World w, Creature observer)
    {
        int feet = observer.Locals.Ints.GetValueOrDefault(TremorLocal);
        if (feet <= 0 || !ForkClassRules.Pnp(w) || CreatureRules.IsFlying(observer)) return 0;
        return feet * CreatureRules.FeetToMeters;
    }

    /// <summary>Whether the observer, by tremorsense, knows where a creature is: it stands on the ground (not flying or hovering) within <paramref name="metres"/>.</summary>
    public static bool Tremors(Creature observer, Creature other, float metres) =>
        metres > 0 && observer != other && !CreatureRules.IsFlying(other) && Vector3.Distance(observer.Position, other.Position) <= metres;

    // ------------------------------------------------------------------ Fighting under the ground
    /// <summary>How close two burrowers bump into each other (m).</summary>
    const float Touch = 2f;

    /// <summary>One is under the ground and the other is not.</summary>
    public static bool Apart(GameObject a, GameObject b) =>
        a is Creature x && b is Creature y && CreatureRules.IsBurrowing(x) != CreatureRules.IsBurrowing(y);

    /// <summary>A burrower at blows with another one under the ground.</summary>
    public static bool FightingBelow(Creature c) =>
        _states.TryGetValue(c, out var s) && s.Below is { } foe && CreatureRules.IsBurrowing(foe) && foe.Area == c.Area && CreatureRules.IsBurrowing(c);

    /// <summary>Whether a creature can tell where another one is under the ground.</summary>
    static bool Feels(World w, Creature c, Creature under)
    {
        if (c.IsDead || c.Area == null || c.Area != under.Area || ForkUnaware.Of(c, under)) return false;   // 接口 287
        float far = Vector3.Distance(c.Position, under.Position);
        int feet = Math.Max(Math.Max(ForkSenses.Named(c, Society.PerceptionSystem.BlindsenseLocal), Combat.ForkRogueClassRules.Blindsense(w, c)), CreatureRules.IsFlying(c) ? 0 : c.Locals.Ints.GetValueOrDefault(TremorLocal));
        return far <= feet * CreatureRules.FeetToMeters || CreatureRules.IsBurrowing(c) && far <= Touch
            || _states.TryGetValue(under, out var s) && s.Below == c || Pinpoints(w, c, under);
    }

    /// <summary>Takes up the fight with a creature under the ground, if this one is down there and knows where it is.</summary>
    public static bool EngageBelow(World w, Creature c, Creature foe)
    {
        if (!CreatureRules.IsBurrowing(c) || c == foe || !Feels(w, c, foe)) return false;
        Of(c).Below = foe;
        return true;
    }

    /// <summary>The nearest foe under the ground that the creature can feel.</summary>
    static Creature? FoeBelow(World w, Creature c)
    {
        Creature? best = null;
        float nearest = float.MaxValue;
        foreach (var o in c.Area!.Objects)
            if (o is Creature f && f != c && CreatureRules.IsBurrowing(f) && w.Factions.IsEnemyOf(c, f) && Feels(w, c, f)
                && Vector3.Distance(c.Position, f.Position) is var d && d < nearest) { best = f; nearest = d; }
        return best;
    }

    /// <summary>A creature under the ground: goes after its prey there, or turns on what bites it. True when it has a foe down there.</summary>
    static bool FightBelow(World w, Creature c, State s)
    {
        if (s.Below is { } old && (old.IsDead || old.IsDestroyed || old.Area != c.Area || !CreatureRules.IsBurrowing(old))) s.Below = null;
        var foe = s.Below ?? (c.Locals.Ints.GetValueOrDefault(HuntsLocal) >= 2 && w.Time >= s.NoHuntUntil ? FoeBelow(w, c) : null);
        if (foe == null)
            foreach (var o in c.Area!.Objects)
                if (o is Creature f && f != c && CreatureRules.IsBurrowing(f) && _states.TryGetValue(f, out var fs) && fs.Below == c
                    && w.System<CombatSystem>().TargetOf(f) == c.Id) { foe = f; break; }
        if (foe == null) return false;
        if (s.Below != foe) s.UnderSince = w.Time;
        s.Below = foe;
        s.Prey = foe.Id;
        if (Vector3.Distance(c.Position, foe.Position) <= w.System<CombatSystem>().MeleeReach(c, foe)) s.UnderSince = w.Time;
        else if (w.Time > s.UnderSince + HuntGivesUp)
        {
            // It can't get at it (deep water between them, or the other is faster).
            s.Below = null;
            s.NoHuntUntil = w.Time + HuntGivesUp;
            c.Actions.Clear();
            c.Locals.Ints.Remove(CreatureRules.BurrowWantLocal);
            return true;
        }
        if (c.Actions.Count > 0 && c.Actions[0] is AttackAction a && a.Target == foe.Id) return true;
        c.Actions.Clear();
        c.Actions.Add(new AttackAction { Target = foe.Id });
        return true;
    }

    /// <summary>It has just dug in.</summary>
    public static void DugIn(World w, Creature c)
    {
        var s = Of(c);
        s.UnderSince = w.Time;
        s.DustAt = c.Position;
    }

    /// <summary>It has just come up.</summary>
    public static void Surfaced(World w, Creature c)
    {
        var s = Of(c);
        bool forced = s.Forced;
        uint prey = s.Prey;
        s.Forced = false;
        s.Prey = GameObject.InvalidId;
        s.Below = null;
        if (c.IsDead) return;
        if (ForkClassRules.Pnp(w))
        {
            if (forced) s.NoDigUntil = w.Time + Round;
            w.System<CombatSystem>().StrikeSurfacing(c);
        }
        if (!c.IsDead && w.Get(prey) is Creature { IsDead: false } t && t.Area == c.Area) c.Actions.Insert(0, new AttackAction { Target = t.Id });
    }

    /// <summary>The ground shakes: an Earthquake spell drives every burrower within its area out of the ground.</summary>
    public static void SpellLanded(World w, GameObject caster, SpellCastInfo info)
    {
        if (!ForkClassRules.Pnp(w) || info.SpellId < 0 || caster.Area is not { } area) return;
        string label = w.Resources.TwoDA("spells").Get(info.SpellId, "Label").Replace("_", "");
        bool flings = label.Contains("moveearth", StringComparison.OrdinalIgnoreCase);
        if (!flings && !label.Contains("earthquake", StringComparison.OrdinalIgnoreCase)) return;
        var at = w.Get(info.Target) is { } target && target.Area == area ? target.Position
            : info.TargetLocation.Area == area.Id ? info.TargetLocation.Position : caster.Position;
        foreach (var o in area.Objects.ToArray())
            if (o is Creature c && CreatureRules.IsBurrowing(c) && Vector3.Distance(c.Position, at) <= EarthquakeRadius)
            {
                if (!flings) DriveOut(c);
                else if (SavantForm.Glides(c)) SavantForm.Fling(w, caster, c, at);
            }
    }

    public static void DriveOut(Creature c)
    {
        Of(c).Forced = true;
        c.Locals.Ints.Remove(CreatureRules.BurrowWantLocal);
    }

    /// <summary>Every step of a creature that can burrow: the hunt, and the dust over it for those who can feel it.</summary>
    public static void Step(World w, Creature c)
    {
        bool under = CreatureRules.IsBurrowing(c), pnp = ForkClassRules.Pnp(w);
        int hunts = c.Locals.Ints.GetValueOrDefault(HuntsLocal);
        if (!c.IsPC && !c.IsDead && c.Area != null)
        {
            bool atBlows = under && FightBelow(w, c, Of(c));
            if (!atBlows && (hunts >= 2 || pnp && hunts != 0)) Hunt(w, c, under, hunts);
        }
        if (!pnp || !under || SavantForm.Glides(c) || c.Area is not { } area) return;      // a glider leaves no ripple
        var s = Of(c);
        if (w.Time < s.NextDust || Vector3.Distance(c.Position, s.DustAt) < DustAfter) return;
        s.NextDust = w.Time + DustEvery;
        s.DustAt = c.Position;
        foreach (var o in area.Objects)
            if (o is Creature { IsPC: true } pc && Pinpoints(w, pc, c))
                w.Output?.Notify("vfx", area, new
                {
                    vfx = DustVfx, miss = false, scale = 0.5f, pos = new[] { c.Position.X, c.Position.Y, c.Position.Z }, facing = 0f,
                    translate = new[] { 0f, 0f, 0f }, rotate = new[] { 0f, 0f, 0f }, duration = 0f, id = 0L,
                }, pc);
    }

    static void Hunt(World w, Creature c, bool under, int hunts)
    {
        var s = Of(c);
        var combat = w.System<CombatSystem>();
        if (!under)
        {
            if (hunts >= 2 && w.Time >= s.NoHuntUntil && MayDig(w, c) && CreatureRules.CanDigHere(w, c) && FoeBelow(w, c) is { } low)
            {
                s.Prey = low.Id;
                c.Locals.Ints[CreatureRules.BurrowWantLocal] = 1;
                return;
            }
            if (w.Time < s.NoHuntUntil || w.Get(combat.TargetOf(c)) is not Creature foe || foe.IsDead || foe.Area != c.Area
                || Vector3.Distance(c.Position, foe.Position) < HuntFrom || !MayDig(w, c) || !CreatureRules.CanDigHere(w, c)) return;
            s.Prey = foe.Id;
            s.NoHuntUntil = w.Time + Round;
            c.Locals.Ints[CreatureRules.BurrowWantLocal] = 1;
            return;
        }
        if (s.Prey == GameObject.InvalidId) return;        // sent down, not hunting
        if (w.Get(s.Prey) is not Creature prey || prey.IsDead || prey.Area != c.Area || w.Time > s.UnderSince + HuntGivesUp
            || Vector3.Distance(c.Position, prey.Position) <= combat.MeleeReach(c, prey))
        {
            c.Locals.Ints.Remove(CreatureRules.BurrowWantLocal);
            return;
        }
        if (c.Actions.Count > 0 && c.Actions[0] is MoveAction) return;
        c.Actions.Clear();
        c.Actions.Add(new MoveAction { TargetObject = prey.Id, Run = true });
    }
}
