using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// The Thrall of Grazzt (a prestige class of the old class pack, restored): Spell Betrayal (a harmful spell's extra
/// damage, d6 for every two class levels, when the target has lost its Dexterity bonus to AC) and Spell Strike (half of
/// that, from level 6, when the target is busy fighting someone within reach). Both follow the class the two marker
/// feats are listed for in fork_classfeat.2da (<see cref="DervishRules.Level"/>). Once on each target of a spell.
/// </summary>
public static class ThrallGrazztRules
{
    public const int FeatBetrayal = 28370, FeatStrike = 28371;
    const double MeleeReach = 3.5;

    sealed class Seen { public uint Caster; public int Spell; public double Until; public readonly HashSet<uint> Targets = new(); }
    static readonly ConditionalWeakTable<World, List<Seen>> Live = new();

    /// <summary>The d6s of Spell Betrayal: one for every two class levels.</summary>
    public static int BetrayalDice(World w, Creature c) => DervishRules.Level(w, c, FeatBetrayal) / 2;

    /// <summary>The d6s of Spell Strike: half those of Spell Betrayal, from level 6 (3d6 betrayal is 1d6, 5d6 is 2d6, 6d6 is 3d6).</summary>
    public static int StrikeDice(World w, Creature c) =>
        DervishRules.Level(w, c, FeatStrike) is >= 6 and var level ? level / 2 / 2 : 0;

    /// <summary>The target has lost its Dexterity bonus: nothing it is fighting, or an effect, feint or helplessness that denies it.</summary>
    public static bool Unready(World w, Creature t) =>
        w.System<CombatSystem>().IsFlatFooted(t) || ForkRaceFeats.FlatFooted(w, t) || ForkDeniedDex.Denied(w, t);

    /// <summary>The target is fighting an enemy within reach.</summary>
    public static bool Busy(World w, Creature t) =>
        w.System<CombatSystem>().TargetOf(t) is var id && id != GameObject.InvalidId && w.Get(id) is Creature other
        && System.Numerics.Vector2.Distance(new(t.Position.X, t.Position.Y), new(other.Position.X, other.Position.Y)) <= MeleeReach;

    /// <summary>The damage to add to one piece of the spell's damage on the target (0 none); counted once on each target of the spell.</summary>
    public static int Extra(World w, uint creator, int spell, GameObject target, double window, Func<int, int>? d6 = null)
    {
        if (spell < 0 || target is not Creature t || w.Get(creator) is not Creature c || c == t) return 0;
        int betrayal = BetrayalDice(w, c);
        if (betrayal <= 0 || !w.Factions.IsEnemy(c, t)) return 0;
        var list = Live.GetOrCreateValue(w);
        list.RemoveAll(s => s.Until <= w.RuleTime);
        var seen = list.Find(s => s.Caster == creator && s.Spell == spell);
        if (seen == null) list.Add(seen = new Seen { Caster = creator, Spell = spell, Until = w.RuleTime + window });
        if (!seen.Targets.Add(t.Id)) return 0;
        int dice = (Unready(w, t) ? betrayal : 0) + (Busy(w, t) ? StrikeDice(w, c) : 0);
        int total = 0;
        for (int i = 0; i < dice; i++) total += d6?.Invoke(6) ?? Random.Shared.Next(6) + 1;
        return total;
    }
}
