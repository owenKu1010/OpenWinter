using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The effect cells of fork_utterance and fork_mystery (A16): a ';'-separated list the native truename and shadow magic apply to
/// a target for the row's rounds (0: at once). <c>L</c> in a number is the caster level ("11+L", "10L" ten times it, "L/2" half).
/// <list type="bullet">
/// <item>Bonuses, a minus sign for a penalty: <c>ac:N</c> (dodge), <c>atk:N</c>, <c>dmg:N</c> (weapon damage, 1–20), <c>skill:N</c>
/// (all skills), <c>save:N</c> (all saves), <c>speed:FEET</c> (against a 30-foot speed), <c>sr:N</c>, <c>dr:N</c> (N/—),
/// <c>conceal:N</c> (percent), <c>regen:N</c> (fast healing), <c>resist:TYPE:N</c>, <c>immune:TYPE</c> (an energy, or <c>fear</c>),
/// <c>acarmor:N</c> <c>acshield:N</c> <c>acnat:N</c> (armor, shield, natural armor), <c>temphp:N[:MAX]</c> (H in it: the target's hit dice),
/// <c>cl:N</c> (caster level up or down, the OW_CL_BONUS tag).</item>
/// <item>Conditions: <c>haste</c> <c>slow</c> <c>stun</c> <c>daze</c> <c>confuse</c> <c>paralyze</c> <c>blind</c> <c>deaf</c>
/// <c>silence</c> <c>frighten</c> <c>dominate</c> <c>invis</c> <c>seeinvis</c> <c>trueseeing</c> <c>freedom</c> (freedom of movement)
/// <c>hold</c> (can't move) <c>sanctuary</c> (Will against the spell's save DC to attack the target).</item>
/// <item>At once: <c>hurt:XdY</c> (magical damage, or <c>hurt:XdY:cold</c> fire acid electrical sonic negative; <c>hurt:XdYx2</c> again a round later), <c>neglevel:N</c> (lasts the rounds, or
/// 24 hours), <c>restoreneg:N</c>, <c>removefear</c>.</item>
/// </list>
/// </summary>
public static class ForkUtterEffects
{
    public sealed record Part(string Kind, string Arg, string Arg2);

    static readonly HashSet<string> Flags = ["haste", "slow", "stun", "daze", "confuse", "paralyze", "blind", "deaf", "silence", "frighten",
        "dominate", "invis", "seeinvis", "trueseeing", "removefear", "freedom", "hold", "sanctuary"];
    static readonly HashSet<string> Valued = ["ac", "acdefl", "atk", "dmg", "skill", "save", "speed", "sr", "dr", "conceal", "regen", "hurt", "neglevel",
        "restoreneg", "immune", "resist", "acarmor", "acshield", "acnat", "temphp", "cl"];

    /// <summary>Reads a cell; false when any part is not one this knows (the row is then left to PRC8).</summary>
    public static bool Parse(string spec, out List<Part> parts)
    {
        parts = [];
        foreach (var raw in spec.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var bits = raw.Split(':');
            string kind = bits[0].ToLowerInvariant();
            if (Flags.Contains(kind) && bits.Length == 1) parts.Add(new(kind, "", ""));
            else if (Valued.Contains(kind) && bits.Length >= 2 && (kind != "resist" || bits.Length == 3)) parts.Add(new(kind, bits[1], bits.Length > 2 ? bits[2] : ""));
            else return false;
        }
        return parts.Count > 0;
    }

    /// <summary>A save cell: fort, reflex, will (anything else: none).</summary>
    public static int SaveOf(string cell) => cell.Trim().ToLowerInvariant() switch
    {
        "fort" => NativeSpell.Fortitude,
        "reflex" => NativeSpell.Reflex,
        "will" => NativeSpell.Will,
        _ => 0,
    };

    /// <summary>The save's type: fear for frightening, mind-affecting for the mind's conditions.</summary>
    public static int SaveTypeOf(IEnumerable<Part> parts)
    {
        var kinds = parts.Select(p => p.Kind).ToHashSet();
        if (kinds.Contains("frighten")) return NwRules.SaveTypeFear;
        if (kinds.Overlaps(["confuse", "dominate", "daze", "stun"])) return NwRules.SaveTypeMind;
        return NwRules.SaveTypeAll;
    }

    /// <summary>A number cell: an integer, L (caster level) or a sum of them ("11+L").</summary>
    public static int Number(string cell, int casterLevel)
    {
        int total = 0, sign = 1;
        foreach (var tok in System.Text.RegularExpressions.Regex.Split(cell.Replace(" ", ""), "(?=[+-])"))
        {
            if (tok.Length == 0) continue;
            var s = tok;
            sign = 1;
            if (s[0] is '+' or '-') { if (s[0] == '-') sign = -1; s = s[1..]; }
            total += sign * Term(s, casterLevel);
        }
        return total;
    }

    // One term: N, L, NL (N times the caster level), L/N (the caster level over N, rounded down).
    static int Term(string s, int casterLevel)
    {
        if (s.Equals("L", StringComparison.OrdinalIgnoreCase)) return casterLevel;
        if (s.Length > 1 && char.ToUpperInvariant(s[^1]) == 'L' && int.TryParse(s[..^1], out int times)) return times * casterLevel;
        if (s.StartsWith("L/", StringComparison.OrdinalIgnoreCase) && int.TryParse(s[2..], out int over) && over > 0) return casterLevel / over;
        return int.TryParse(s, out int v) ? v : 0;
    }

    // "H" in a number is the target's hit dice ("5H" five per die): put in before Number reads the rest.
    static string HitDice(string cell, Creature t) =>
        cell.Contains('H', StringComparison.OrdinalIgnoreCase)
            ? System.Text.RegularExpressions.Regex.Replace(cell, "([0-9]*)[Hh]", m => ((m.Groups[1].Length > 0 ? int.Parse(m.Groups[1].Value) : 1) * Math.Max(1, t.TotalLevel)).ToString())
            : cell;

    /// <summary>Dice "XdY" (or a plain number), with an optional "xK" for how many times.</summary>
    public static (int Count, int Die, int Times) Dice(string cell)
    {
        int times = 1;
        var at = cell.IndexOf('x');
        if (at > 0) { int.TryParse(cell[(at + 1)..], out times); cell = cell[..at]; }
        var d = cell.Split('d');
        if (d.Length == 2 && int.TryParse(d[0], out int n) && int.TryParse(d[1], out int die)) return (n, die, Math.Max(1, times));
        return (int.TryParse(cell, out int flat) ? flat : 0, 1, Math.Max(1, times));
    }

    public static void Apply(NativeSpell n, Creature t, IEnumerable<Part> parts, int rounds, int casterLevel, int saveDc = 0)
    {
        var w = n.World;
        var k = EffectConstants.Of(w);
        var fx = w.System<EffectSystem>();
        float seconds = rounds * 6f;

        Effect Make(string type, params int[] ints)
        {
            var e = new Effect { Type = k["EFFECT_TYPE_" + type], SubType = k.Magical, Creator = n.Caster.Id, SpellId = n.SpellId, CasterLevel = casterLevel };
            for (int i = 0; i < ints.Length && i < e.Ints.Length; i++) e.Ints[i] = ints[i];
            return e;
        }
        void Put(Effect e, float secs = -1)
        {
            float s = secs >= 0 ? secs : seconds;
            fx.Apply(e, s > 0 ? k.Temporary : k.Instant, t, Math.Max(0, s));
        }
        void Signed(int v, string up, string down, Func<int, int[]> ints)
        {
            if (v > 0) Put(Make(up, ints(v)));
            else if (v < 0) Put(Make(down, ints(-v)));
        }

        foreach (var p in parts)
        {
            int v = p.Arg.Length > 0 && p.Kind is not ("hurt" or "immune" or "resist") ? Number(HitDice(p.Arg, t), casterLevel) : 0;
            switch (p.Kind)
            {
                case "ac": Signed(v, "AC_INCREASE", "AC_DECREASE", a => [a, k["AC_DODGE_BONUS"], k["AC_VS_DAMAGE_TYPE_ALL"]]); break;
                case "acdefl": Signed(v, "AC_INCREASE", "AC_DECREASE", a => [a, k["AC_DEFLECTION_BONUS"], k["AC_VS_DAMAGE_TYPE_ALL"]]); break;
                case "atk": Signed(v, "ATTACK_INCREASE", "ATTACK_DECREASE", a => [a, Combat.CombatK.AttackBonusMisc]); break;
                case "dmg": Signed(v, "DAMAGE_INCREASE", "DAMAGE_DECREASE", a => [k["DAMAGE_BONUS_" + Math.Clamp(a, 1, 20)], Combat.CombatK.DamageBaseWeapon]); break;
                case "skill": Signed(v, "SKILL_INCREASE", "SKILL_DECREASE", a => [NwRules.SkillAll, a]); break;
                case "save": Signed(v, "SAVING_THROW_INCREASE", "SAVING_THROW_DECREASE", a => [NwRules.SaveAll, a, NwRules.SaveTypeAll]); break;
                case "speed": Signed(v, "MOVEMENT_SPEED_INCREASE", "MOVEMENT_SPEED_DECREASE", a => [Math.Min(99, a * 100 / 30)]); break;
                case "sr": if (v > 0) Put(Make("SPELL_RESISTANCE_INCREASE", v)); break;
                case "dr": if (v > 0) Put(Make("DAMAGE_REDUCTION", v, k["DAMAGE_POWER_PLUS_TWENTY"], 0)); break;
                case "conceal": if (v > 0) Put(Make("CONCEALMENT", Math.Min(100, v), 0)); break;
                case "regen":
                    if (v > 0) { var e = Make("REGENERATE", v); e.Floats[0] = 6f; Put(e); }
                    break;
                case "resist":
                    Put(Make("DAMAGE_RESISTANCE", k["DAMAGE_TYPE_" + p.Arg.ToUpperInvariant()], Number(p.Arg2, casterLevel), 0));
                    break;
                case "immune":
                    if (p.Arg.Equals("fear", StringComparison.OrdinalIgnoreCase)) Put(Make("IMMUNITY", k["IMMUNITY_TYPE_FEAR"]));
                    else Put(Make("DAMAGE_IMMUNITY_INCREASE", k["DAMAGE_TYPE_" + p.Arg.ToUpperInvariant()], 100));
                    break;
                case "acarmor": if (v > 0) Put(Make("AC_INCREASE", v, k["AC_ARMOUR_ENCHANTMENT_BONUS"], k["AC_VS_DAMAGE_TYPE_ALL"])); break;
                case "acshield": if (v > 0) Put(Make("AC_INCREASE", v, k["AC_SHIELD_ENCHANTMENT_BONUS"], k["AC_VS_DAMAGE_TYPE_ALL"])); break;
                case "acnat": if (v > 0) Put(Make("AC_INCREASE", v, k["AC_NATURAL_BONUS"], k["AC_VS_DAMAGE_TYPE_ALL"])); break;
                case "temphp": if (v > 0) Put(Make("TEMPORARY_HITPOINTS", p.Arg2.Length > 0 ? Math.Min(v, Number(p.Arg2, casterLevel)) : v)); break;
                case "cl":
                    if (v != 0)
                    {
                        var e = Make("VISUALEFFECT", k["VFX_DUR_GLOW_WHITE"]);
                        e.Tag = ForkLevelBoost.CasterTag + ":" + v.ToString(System.Globalization.CultureInfo.InvariantCulture);
                        Put(e);
                    }
                    break;
                case "freedom":
                    foreach (var imm in (string[])["MOVEMENT_SPEED_DECREASE", "PARALYSIS", "ENTANGLE", "SLOW"])
                        Put(Make("IMMUNITY", k["IMMUNITY_TYPE_" + imm]));
                    fx.RemoveWhere(t, e => e.Type == k["EFFECT_TYPE_PARALYZE"] || e.Type == k["EFFECT_TYPE_ENTANGLE"] || e.Type == k["EFFECT_TYPE_SLOW"]
                        || e.Type == k["EFFECT_TYPE_MOVEMENT_SPEED_DECREASE"]);
                    break;
                case "hold": Put(Make("CUTSCENEIMMOBILIZE")); break;
                case "sanctuary": if (saveDc > 0) Put(Make("SANCTUARY", saveDc)); break;
                case "haste": Put(Make("HASTE")); break;
                case "slow": Put(Make("SLOW")); break;
                case "stun": Put(Make("STUNNED", 6)); break;
                case "daze": Put(Make("DAZED", 5)); break;
                case "confuse": Put(Make("CONFUSED", 2)); break;
                case "paralyze": Put(Make("PARALYZE", 8)); break;
                case "frighten": Put(Make("FRIGHTENED", 3)); break;
                case "dominate": Put(Make("DOMINATED", 7)); break;
                case "blind": Put(Make("BLINDNESS", 16)); break;
                case "deaf": Put(Make("DEAF")); break;
                case "silence": Put(Make("SILENCE")); break;
                case "invis": Put(Make("INVISIBILITY", k["INVISIBILITY_TYPE_NORMAL"])); break;
                case "seeinvis": Put(Make("SEEINVISIBLE")); break;
                case "trueseeing": Put(Make("TRUESEEING")); break;
                case "neglevel":
                    if (v > 0) { var e = Make("NEGATIVELEVEL", v, 0); Put(e, seconds > 0 ? seconds : 24 * 3600f); }
                    break;
                case "restoreneg":
                {
                    int left = Math.Max(1, v);
                    fx.RemoveWhere(t, e => e.Type == k["EFFECT_TYPE_NEGATIVELEVEL"] && left-- > 0);
                    break;
                }
                case "removefear":
                    fx.RemoveWhere(t, e => e.Type == k["EFFECT_TYPE_FRIGHTENED"]);
                    break;
                case "hurt":
                {
                    var (count, die, times) = Dice(p.Arg);
                    void Hit()
                    {
                        if (t.IsDestroyed || t.IsDead) return;
                        int amount = 0;
                        for (int i = 0; i < count; i++) amount += die <= 1 ? 1 : Random.Shared.Next(1, die + 1);
                        n.Damage(t, amount, p.Arg2.Length > 0 ? ForkInvocationsCast.DamageType(p.Arg2) : k.DamageMagical);
                    }
                    Hit();
                    for (int i = 1; i < times; i++) w.After(6.0 * i, Hit);
                    break;
                }
            }
        }
    }
}
