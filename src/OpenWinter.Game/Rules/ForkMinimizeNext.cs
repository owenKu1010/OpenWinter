using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 236: the next variable effect on oneself rolls its minimum (CPsi Energy Dampening: until the end
/// of your next turn, the next spell, power, spell-like or psi-like ability that affects you has every die it rolls
/// count as 1; a 5d6 ray deals 5). Both rule sets.
/// OW_EffectMinimizeNext() makes an effect that shows nothing. The first spell or power whose damage or healing lands on
/// the creature it is on uses it up (the effect is removed); every damage and healing effect of that spell that lands
/// on the creature within <see cref="Spells.SpellSystem.ContextSeconds"/> is minimized too. Only that creature: the
/// spell's other targets roll as usual.
/// "Variable" is what the spell's script rolled: each d2–d12 the script rolls adds what it came to above the dice's
/// minimum to a running excess of that script's object (<see cref="NoteRoll"/>); EffectDamage and EffectHeal take the
/// excess with them (<see cref="Effect.DiceExcess"/>) and start it again at 0, and the minimized effect has that much
/// less (not below 0). Damage made without dice is left alone, and the effect stays.
/// Kept in the effect's fourth string: <see cref="Mark"/>.
/// </summary>
public static class ForkMinimizeNext
{
    public const string Mark = "OW_MINIMIZE_NEXT";

    sealed class State
    {
        public readonly Dictionary<uint, int> Excess = new();
        public readonly List<(uint Target, uint Creator, int Spell, double Until)> Using = new();
    }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<World, State> States = new();
    static State Of(World w) => States.GetValue(w, _ => new State());

    public static Effect Make(World w)
    {
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k.Icon, SubType = k.Magical };
        e.Ints[0] = 0;   // no icon
        e.Strings[3] = Mark;
        return e;
    }

    static bool Is(Effect e) => e.Strings.Length >= 4 && e.Strings[3] == Mark;

    /// <summary>A script rolled <paramref name="count"/> dice for <paramref name="total"/>: what it came to above the minimum is kept.</summary>
    public static void NoteRoll(World w, uint self, int count, int total)
    {
        if (self == GameObject.InvalidId) return;
        int over = total - Math.Max(1, count);
        if (over <= 0) return;
        var ex = Of(w).Excess;
        ex[self] = ex.GetValueOrDefault(self) + over;
    }

    /// <summary>EffectDamage and EffectHeal: the excess the script's dice rolled since the last one, started again at 0.</summary>
    public static int Take(World w, uint self) => self != GameObject.InvalidId && Of(w).Excess.Remove(self, out int over) ? over : 0;

    /// <summary>Spell damage or healing landing on <paramref name="target"/>: minimized when the target asked for it, else as it was.</summary>
    public static Effect Adjust(World w, Effect e, GameObject target)
    {
        if (e.DiceExcess <= 0 || e.SpellId < 0 || e.Ints[0] <= 0 || target is not Creature c) return e;
        var st = Of(w);
        double now = w.Time;
        st.Using.RemoveAll(u => u.Until <= now);
        if (!st.Using.Exists(u => u.Target == c.Id && u.Creator == e.Creator && u.Spell == e.SpellId))
        {
            var k = EffectConstants.Of(w);
            double rule = w.RuleTime;
            var carrier = c.Effects.FirstOrDefault(x => Is(x) && !(x.DurationType == k.Temporary && x.ExpiresAt > 0 && x.ExpiresAt <= rule));
            if (carrier == null) return e;
            w.System<EffectSystem>().Remove(c, carrier);
            st.Using.Add((c.Id, e.Creator, e.SpellId, now + Spells.SpellSystem.ContextSeconds));
        }
        var copy = e.Clone();
        copy.Ints[0] = Math.Max(0, copy.Ints[0] - e.DiceExcess);
        copy.DiceExcess = 0;
        return copy;
    }

    /// <summary>EffectMinimizeNext (pops OW_YES, then the effect).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "EffectMinimizeNext")]
    static void EffectCall(Nwnx.NwnxCall n)
    {
        n.Push(new Nwnx.NwnxValue(Nwnx.NwnxType.Effect, Make(n.World)));
        n.Push(1);
    }
}
