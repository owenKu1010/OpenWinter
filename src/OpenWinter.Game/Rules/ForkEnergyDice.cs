using System.Globalization;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 224: more or fewer damage dice on someone's next energy ability (CPsi Energy Manipulation: ±5 dice on one
/// spell, power or breath of cold, electricity, fire or sonic damage). Both rule sets.
/// OW_EffectEnergyDice(dice, range) makes an effect that shows nothing. With range 0 it changes the next such ability
/// of the creature it is on; with a range (metres) the next one of any creature (itself included) that is that close
/// to it when the damage comes. The first ability it meets uses it up (the effect is removed), on every target that
/// ability hits within <see cref="Spells.SpellSystem.ContextSeconds"/>. Against a creature hostile to the effect's
/// bearer that has spell resistance, the effect's caster level is rolled against it first (d20 + level); failed, it
/// is still used up.
/// "Variable damage" is what the ability's script rolled: the engine notes the last dice (d2…d100) the creature's
/// script rolled (<see cref="NoteDice"/>), and damage with no dice rolled for it is left alone. More dice are rolled
/// and added; fewer take that share of the damage off (5 of 10 dice: half), down to no dice at all.
/// Kept in the effect's fourth string: <see cref="Mark"/>dice|range.
/// </summary>
public static class ForkEnergyDice
{
    public const string Mark = "OW_ENERGY_DICE|";
    const int Cold = 32, Fire = 256, Electrical = 128, Sonic = 2048;

    sealed class State
    {
        public readonly Dictionary<uint, (int Sides, int Count, double At)> Rolled = new();
        public readonly List<(uint Creator, int Spell, int Dice, double Until, int Count)> Using = new();
    }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<World, State> States = new();
    static State Of(World w) => States.GetValue(w, _ => new State());

    public static Effect Make(World w, int dice, float range, bool waiting = false)
    {
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k.Icon, SubType = k.Magical };
        e.Ints[0] = 0;   // no icon
        e.Strings[3] = Mark + dice.ToString(CultureInfo.InvariantCulture) + "|" + Math.Max(0f, range).ToString(CultureInfo.InvariantCulture) + (waiting ? "|wait" : "");
        return e;
    }

    static (int Dice, float Range, bool Waiting)? Read(Effect e)
    {
        if (e.Strings.Length < 4 || e.Strings[3] is not { } s || !s.StartsWith(Mark, StringComparison.Ordinal)) return null;
        var p = s[Mark.Length..].Split('|');
        if (p.Length < 2 || !int.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int dice)
            || !float.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float range)) return null;
        return (dice, range, p.Length > 2 && p[2] == "wait");
    }

    /// <summary>A script rolled dice (d6(n) and the like): kept as the dice of what the creature does next.</summary>
    public static void NoteDice(World w, uint self, int sides, int count)
    {
        if (self == GameObject.InvalidId) return;
        Of(w).Rolled[self] = (sides, Math.Max(1, count), w.Time);
    }

    /// <summary>
    /// Request 762: a breath the engine resolves itself has no script that rolled: its dice are noted here and its one roll meets
    /// the energy dice effects as a spell's damage does.
    /// </summary>
    public static int Breath(World w, Creature source, int damageType, int damage, int count, int sides)
    {
        const int Key = int.MaxValue;   // no spell of its own
        if (damage <= 0 || count <= 0 || !IsEnergy(damageType)) return damage;
        NoteDice(w, source.Id, sides, count);
        var e = new Effect { SpellId = Key, Creator = source.Id };
        e.Ints[0] = damage;
        e.Ints[1] = damageType;
        int result = Adjust(w, e, source).Ints[0];
        Of(w).Using.RemoveAll(u => u.Creator == source.Id && u.Spell == Key);
        return result;
    }

    public static bool IsEnergy(int damageType) => damageType is Cold or Fire or Electrical or Sonic;

    /// <summary>EffectSystem, as damage from a spell lands: the damage with its dice changed, or the effect as it was.</summary>
    public static Effect Adjust(World w, Effect e, GameObject target)
    {
        if (e.SpellId < 0 || e.Ints[0] <= 0 || !IsEnergy(e.Ints[1])) return e;
        var st = Of(w);
        double now = w.Time, window = Spells.SpellSystem.ContextSeconds;
        if (!st.Rolled.TryGetValue(e.Creator, out var rolled) || now - rolled.At > window) return e;
        st.Using.RemoveAll(u => u.Until <= now);
        int dice;
        int at = st.Using.FindIndex(u => u.Creator == e.Creator && u.Spell == e.SpellId);
        if (at >= 0) dice = st.Using[at].Dice;
        else
        {
            if (w.Get(e.Creator) is not Creature source || Find(w, source) is not var (bearer, carrier, wanted)) return e;
            w.System<EffectSystem>().Remove(bearer, carrier);
            dice = Resisted(w, bearer, source, carrier.CasterLevel) ? 0 : wanted;
            st.Using.Add((e.Creator, e.SpellId, dice, now + window, rolled.Count));
        }
        if (dice == 0) return e;
        var copy = e.Clone();
        if (dice > 0)
            for (int i = 0; i < dice; i++) copy.Ints[0] += Random.Shared.Next(Math.Max(1, rolled.Sides)) + 1;
        else
        {
            int less = Math.Min(-dice, rolled.Count);
            copy.Ints[0] = copy.Ints[0] * (rolled.Count - less) / rolled.Count;
        }
        return copy;
    }

    /// <summary>
    /// Request 642 item 7: the other variable numbers of an ability that is being weakened (its ability damage) lose the same
    /// share as its dice. Only after the ability's energy damage has met the effect. (Empowered numbers need nothing: the share
    /// is taken as a proportion.)
    /// </summary>
    public static int Lessen(World w, uint creator, int spell, int amount)
    {
        if (spell < 0 || amount <= 0) return amount;
        var st = Of(w);
        int at = st.Using.FindIndex(u => u.Creator == creator && u.Spell == spell && u.Until > w.Time);
        if (at < 0 || st.Using[at].Dice >= 0) return amount;
        var u = st.Using[at];
        return amount * (u.Count - Math.Min(-u.Dice, u.Count)) / u.Count;
    }

    /// <summary>The effect that changes this creature's ability: its own (no range), else the nearest in range.</summary>
    static (GameObject Bearer, Effect Carrier, int Dice)? Find(World w, Creature source)
    {
        var k = EffectConstants.Of(w);
        double now = w.RuleTime;
        bool Live(Effect e) => !(e.DurationType == k.Temporary && e.ExpiresAt > 0 && e.ExpiresAt <= now);
        foreach (var e in source.Effects)
            if (Read(e) is { Range: <= 0, Waiting: false } own && Live(e)) return (source, e, own.Dice);
        if (source.Area == null) return null;
        (GameObject, Effect, int)? best = null;
        float bestDistance = float.MaxValue;
        foreach (var o in source.Area.Objects)
        {
            if (o is not Creature { IsDestroyed: false } bearer) continue;
            float d = System.Numerics.Vector3.Distance(bearer.Position, source.Position);
            foreach (var e in bearer.Effects)
                if (Read(e) is { Range: > 0, Waiting: false } far && d <= far.Range && d < bestDistance && Live(e)) { best = (bearer, e, far.Dice); bestDistance = d; }
        }
        return best;
    }

    static bool Resisted(World w, GameObject bearer, Creature source, int casterLevel)
    {
        if (bearer == source || bearer is not Creature mine || !w.Factions.IsEnemy(mine, source)) return false;
        int sr = CreatureRules.SpellResistance(w, source);
        return sr > 0 && Random.Shared.Next(20) + 1 + Math.Max(0, casterLevel) < sr;
    }

    /// <summary>
    /// Request 597 item 24 (CPsi Energy Manipulation "triggered as an immediate action"): an effect made waiting (OW_EffectEnergyDice with bWaiting) changes nothing until it is armed, so a script
    /// of an immediate-action feat or power (cast Instant) arms it (OW_EnergyDiceArm) the moment the player chooses; from then on it works like any other. Returns how many it armed.
    /// </summary>
    public static int Arm(World w, Creature c)
    {
        int armed = 0;
        foreach (var e in c.Effects)
            if (Read(e) is { Waiting: true } r)
            {
                e.Strings[3] = Mark + r.Dice.ToString(CultureInfo.InvariantCulture) + "|" + r.Range.ToString(CultureInfo.InvariantCulture);
                armed++;
            }
        if (armed > 0) w.MarkChanged(c);
        return armed;
    }

    /// <summary>EnergyDiceArm (push the creature; pops how many waiting effects it armed).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "EnergyDiceArm")]
    static void ArmCall(Nwnx.NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? Arm(n.World, c) : 0);

    /// <summary>EffectEnergyDice (push the dice, the range in metres, then 1 if it waits for arming; pops OW_YES, then the effect).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "EffectEnergyDice")]
    static void EffectCall(Nwnx.NwnxCall n)
    {
        bool waiting = n.PopInt() != 0;
        float range = n.PopFloat();
        int dice = n.PopInt();
        n.Push(new Nwnx.NwnxValue(Nwnx.NwnxType.Effect, Make(n.World, dice, range, waiting)));
        n.Push(1);
    }
}
