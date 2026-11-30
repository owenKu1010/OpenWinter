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
/// </summary>
public static class ForkBurrow
{
    /// <summary>On an observer: its tremorsense, in feet.</summary>
    public const string TremorLocal = "OW_TREMOR";
    /// <summary>On a monster with a burrow speed: 1 = it burrows up to foes that are out of reach.</summary>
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
        if (!ForkClassRules.Pnp(w) || observer == under || observer.IsDead || observer.Area == null || observer.Area != under.Area) return false;
        int tremor = CreatureRules.IsFlying(observer) ? 0 : observer.Locals.Ints.GetValueOrDefault(TremorLocal);
        int feet = Math.Max(tremor, CreatureRules.BlindsightFeet(w, observer));
        return feet > 0 && Vector3.Distance(observer.Position, under.Position) <= feet * (double)CreatureRules.FeetToMeters;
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
        if (!ForkClassRules.Pnp(w) || c.IsDead) return;
        if (forced) s.NoDigUntil = w.Time + Round;
        w.System<CombatSystem>().StrikeSurfacing(c);
        if (!c.IsDead && w.Get(prey) is Creature { IsDead: false } t && t.Area == c.Area) c.Actions.Insert(0, new AttackAction { Target = t.Id });
    }

    /// <summary>The ground shakes: an Earthquake spell drives every burrower within its area out of the ground.</summary>
    public static void SpellLanded(World w, GameObject caster, SpellCastInfo info)
    {
        if (!ForkClassRules.Pnp(w) || info.SpellId < 0 || caster.Area is not { } area
            || !w.Resources.TwoDA("spells").Get(info.SpellId, "Label").Contains("earthquake", StringComparison.OrdinalIgnoreCase)) return;
        var at = w.Get(info.Target) is { } target && target.Area == area ? target.Position
            : info.TargetLocation.Area == area.Id ? info.TargetLocation.Position : caster.Position;
        foreach (var o in area.Objects.ToArray())
            if (o is Creature c && CreatureRules.IsBurrowing(c) && Vector3.Distance(c.Position, at) <= EarthquakeRadius) DriveOut(c);
    }

    public static void DriveOut(Creature c)
    {
        Of(c).Forced = true;
        c.Locals.Ints.Remove(CreatureRules.BurrowWantLocal);
    }

    /// <summary>Every step of a creature that can burrow: the hunt, and the dust over it for those who can feel it.</summary>
    public static void Step(World w, Creature c)
    {
        if (!ForkClassRules.Pnp(w)) return;
        bool under = CreatureRules.IsBurrowing(c);
        if (!c.IsPC && !c.IsDead && c.Locals.Ints.GetValueOrDefault(HuntsLocal) != 0) Hunt(w, c, under);
        if (!under || c.Area is not { } area) return;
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

    static void Hunt(World w, Creature c, bool under)
    {
        var s = Of(c);
        var combat = w.System<CombatSystem>();
        if (!under)
        {
            if (w.Time < s.NoHuntUntil || w.Get(combat.TargetOf(c)) is not Creature foe || foe.IsDead || foe.Area != c.Area
                || Vector3.Distance(c.Position, foe.Position) < HuntFrom || !MayDig(w, c) || !CreatureRules.CanDigHere(w, c)) return;
            s.Prey = foe.Id;
            s.NoHuntUntil = w.Time + Round;
            c.Locals.Ints[CreatureRules.BurrowWantLocal] = 1;
            return;
        }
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
