using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Attach and Blood Drain (request 342; MM dire weasel, vampire bat, leech), tabletop rules only. The creature local string
/// OW_ATTACH names the ability and dice it drains each round, such as "CON:1d4" (STR DEX CON INT WIS CHA). When one of its
/// natural weapons hurts a creature it latches on: it keeps pace with the victim, loses its Dexterity bonus to AC, and
/// every round drains that ability (a lasting decrease the victim recovers from as from any ability damage). It lets go
/// when it is pinned by a grapple, when it or the victim dies or leaves, and at a saved game (not kept). The victim is hurt
/// by weapons as ever; the latched creature can be struck at its lowered AC. A rake claw doesn't latch.
/// </summary>
public static class ForkAttach
{
    public const string Local = "OW_ATTACH";
    const float FollowSeconds = 0.5f, RoundSeconds = 6f;
    static readonly string[] Names = { "STR", "DEX", "CON", "INT", "WIS", "CHA" };

    sealed class Latch
    {
        public uint Victim;
        public int Ability, Count, Faces;
        public float Until = RoundSeconds;
        public int Id;
    }

    static readonly ConditionalWeakTable<Creature, Latch> All = new();

    /// <summary>"CON:1d4" as (ability index, dice, faces), or null.</summary>
    public static (int Ability, int Count, int Faces)? Parse(string spec)
    {
        var p = spec.Split(':', 2);
        if (p.Length != 2) return null;
        int ability = Array.FindIndex(Names, n => n.Equals(p[0].Trim(), StringComparison.OrdinalIgnoreCase));
        return ability >= 0 && ForkAging.Dice(p[1].Trim()) is { } d ? (NwRules.AbilityStr + ability, d.Count, d.Faces) : null;
    }

    public static bool Attached(Creature c) => All.TryGetValue(c, out var l) && l.Victim != GameObject.InvalidId;

    /// <summary>Who the creature is latched onto, or null.</summary>
    public static Creature? Victim(World w, Creature c) => All.TryGetValue(c, out var l) ? w.Get<Creature>(l.Victim) : null;

    /// <summary>A blow of <paramref name="attacker"/> hurt <paramref name="victim"/>: latch on if it can. True when it did now.</summary>
    public static bool OnHurt(World w, Creature attacker, Creature victim, Item? weapon, bool natural)
    {
        if (!natural || !ForkClassRules.Pnp(w) || attacker == victim || attacker.IsDead || victim.IsDead || Attached(attacker)) return false;
        if (weapon != null && weapon.Locals.Ints.ContainsKey(NaturalWeapons.RakeMark)) return false;
        if (attacker.Locals.Strings.GetValueOrDefault(Local) is not { Length: > 0 } spec || Parse(spec) is not var (ability, count, faces)) return false;
        var latch = All.GetOrCreateValue(attacker);
        latch.Victim = victim.Id;
        (latch.Ability, latch.Count, latch.Faces) = (ability, count, faces);
        latch.Until = RoundSeconds;
        int id = ++latch.Id;
        Movement.Stop(attacker);
        Follow(w, attacker, victim);
        Tick(w, attacker.Id, id);
        return true;
    }

    /// <summary>Lets go (false when it wasn't latched).</summary>
    public static bool Release(Creature c)
    {
        if (!All.TryGetValue(c, out var l) || l.Victim == GameObject.InvalidId) return false;
        l.Victim = GameObject.InvalidId;
        l.Id++;
        return true;
    }

    static void Follow(World w, Creature c, Creature victim)
    {
        if (victim.Area == null) return;
        if (c.Area != victim.Area) { Release(c); return; }
        if (c.Position != victim.Position) { c.Position = victim.Position; w.MarkChanged(c); }
    }

    static void Tick(World w, uint id, int generation) => w.After(FollowSeconds, () =>
    {
        if (w.Get<Creature>(id) is not { } c || !All.TryGetValue(c, out var l) || l.Id != generation || l.Victim == GameObject.InvalidId) return;
        var victim = w.Get<Creature>(l.Victim);
        if (c.IsDead || c.IsDestroyed || victim == null || victim.IsDead || victim.IsDestroyed || victim.Area != c.Area
            || w.System<CombatSystem>().IsPinned(c)) { Release(c); return; }
        Follow(w, c, victim);
        if (l.Victim == GameObject.InvalidId) return;
        l.Until -= FollowSeconds;
        if (l.Until <= 0)
        {
            l.Until += RoundSeconds;
            Drain(w, c, victim, l);
        }
        Tick(w, id, generation);
    }, persist: false);

    static void Drain(World w, Creature c, Creature victim, Latch l)
    {
        int amount = 0;
        for (int i = 0; i < Math.Min(l.Count, 100); i++) amount += Rolls.Next(1, l.Faces + 1);
        if (amount <= 0) return;
        var fx = w.System<EffectSystem>();
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k["EFFECT_TYPE_ABILITY_DECREASE"], SubType = k.Extraordinary, Creator = c.Id, Tag = "OW_BLOOD_DRAIN" };
        e.Ints[0] = l.Ability;
        e.Ints[1] = amount;
        fx.Apply(e, k.Permanent, victim, 0);
        if (c.HasPlayer || victim.HasPlayer) w.Output?.SendMessage(victim.HasPlayer ? victim : c, "Blood drain.");
    }

    static readonly Random Rolls = new();
}
