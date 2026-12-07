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
/// Request 735 item 2: an Empower the script multiplies in itself takes the excess up by half with it (the empowered minimum), and
/// ability decreases, negative levels and temporary hit points made from dice are minimized the same way (down to 1).
/// Request 565 item 8 (the augment of Energy Dampening): OW_EffectMinimizeNext(feet) with feet above 0 minimizes the dice of that spell for every
/// creature within that many feet of the bearer as it landed on the bearer, not only the bearer; the bearer's own still uses the effect up.
/// Kept in the effect's fourth string: <see cref="Mark"/>, or <see cref="Mark"/>|feet.
/// </summary>
public static class ForkMinimizeNext
{
    public const string Mark = "OW_MINIMIZE_NEXT";

    sealed class State
    {
        public readonly Dictionary<uint, int> Excess = new();
        public readonly List<(uint Target, uint Creator, int Spell, double Until, System.Numerics.Vector3 Centre, float Reach)> Using = new();
    }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<World, State> States = new();
    static State Of(World w) => States.GetValue(w, _ => new State());

    const float FeetToMetres = 0.3048f;

    public static Effect Make(World w, int feet = 0)
    {
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k.Icon, SubType = k.Magical };
        e.Ints[0] = 0;   // no icon
        e.Strings[3] = feet > 0 ? Mark + "|" + feet : Mark;
        return e;
    }

    static bool Is(Effect e) => e.Strings.Length >= 4 && e.Strings[3] is { } m && m.StartsWith(Mark, StringComparison.Ordinal);

    static float ReachOf(Effect e) => e.Strings[3].Split('|') is { Length: > 1 } p && int.TryParse(p[1], out int feet) && feet > 0 ? feet * FeetToMetres : 0f;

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
    public static int Take(World w, uint self) => self != GameObject.InvalidId && Of(w).Excess.Remove(self, out int over) ? Empowered(w, over) : 0;

    /// <summary>
    /// The same for an effect that is often not made from dice: only an excess its value can hold is taken (the value is then what
    /// those dice came to); anything bigger stays for the damage it belongs to.
    /// </summary>
    public static int TakeWithin(World w, uint self, int value)
    {
        if (self == GameObject.InvalidId || !Of(w).Excess.TryGetValue(self, out int over) || Empowered(w, over) > value - 1) return 0;
        Of(w).Excess.Remove(self);
        return Empowered(w, over);
    }

    // request 735: a script shown Empower adds half to what it rolled, so what the dice stood above their minimum grows by half too
    static int Empowered(World w, int over) =>
        (ForkMetaMagic.ScriptMeta(w.System<Spells.SpellSystem>().ImpactMeta) & 1) != 0 ? over + over / 2 : over;

    /// <summary>Spell damage or healing landing on <paramref name="target"/>: minimized when the target asked for it, else as it was.</summary>
    public static Effect Adjust(World w, Effect e, GameObject target)
    {
        if (e.DiceExcess <= 0 || e.SpellId < 0 || e.Ints[0] <= 0 || target is not Creature c || !Minimizes(w, e, c)) return e;
        var copy = e.Clone();
        copy.Ints[0] = Math.Max(0, copy.Ints[0] - e.DiceExcess);
        copy.DiceExcess = 0;
        return copy;
    }

    /// <summary>Request 735 item 2: an ability decrease, negative level or temporary hit points about to be applied, changed in place.</summary>
    public static void AdjustValue(World w, Effect e, GameObject target)
    {
        if (e.DiceExcess <= 0 || e.SpellId < 0 || target is not Creature c) return;
        var k = EffectConstants.Of(w);
        int at;
        if (e.Type == k["EFFECT_TYPE_ABILITY_DECREASE"]) at = 1;
        else if (e.Type == NwRules.EffectNegativeLevel || e.Type == k["EFFECT_TYPE_TEMPORARY_HITPOINTS"]) at = 0;
        else return;
        if (e.Ints[at] <= 0 || !Minimizes(w, e, c)) return;
        e.Ints[at] = Math.Max(1, e.Ints[at] - e.DiceExcess);
        e.DiceExcess = 0;
    }

    // whether this spell's variable values on this creature count at their minimum (the first one that asks uses the effect up)
    static bool Minimizes(World w, Effect e, Creature c)
    {
        var st = Of(w);
        double now = w.Time;
        st.Using.RemoveAll(u => u.Until <= now);
        bool inArea = st.Using.Exists(u => u.Reach > 0 && u.Creator == e.Creator && u.Spell == e.SpellId && c.Area != null && System.Numerics.Vector3.Distance(u.Centre, c.Position) <= u.Reach);
        if (!inArea && !st.Using.Exists(u => u.Target == c.Id && u.Creator == e.Creator && u.Spell == e.SpellId))
        {
            var k = EffectConstants.Of(w);
            double rule = w.RuleTime;
            var carrier = c.Effects.FirstOrDefault(x => Is(x) && !(x.DurationType == k.Temporary && x.ExpiresAt > 0 && x.ExpiresAt <= rule));
            if (carrier == null) return false;
            w.System<EffectSystem>().Remove(c, carrier);
            st.Using.Add((c.Id, e.Creator, e.SpellId, now + Spells.SpellSystem.ContextSeconds, c.Position, ReachOf(carrier)));
        }
        return true;
    }

    /// <summary>EffectMinimizeNext (push the feet, 0 for the bearer only; pops OW_YES, then the effect).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "EffectMinimizeNext")]
    static void EffectCall(Nwnx.NwnxCall n)
    {
        int feet = n.PopInt();
        n.Push(new Nwnx.NwnxValue(Nwnx.NwnxType.Effect, Make(n.World, feet)));
        n.Push(1);
    }
}
