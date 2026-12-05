using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 300: several damage scripts on one object (CPsi Fate Link, Share Pain, Energy Retort, Iron Body of the mind: each
/// steps in when its bearer is hurt). Each is attached under a tag; they are kept in the object's local string
/// <see cref="Local"/> ("tag=script;tag2=script2"), so they are saved with it. They run with NWNX_Damage's damage event
/// (OBJECT_SELF the damaged object, NWNX_Damage_Get/SetDamageEventData), after the object's own or the global
/// NWNX_Damage script, in the order they were first attached, each seeing what the ones before it left. Both rule sets.
/// <para>Request 345 (psionic disciplines: Consumption, Guardian, Judgment): a creature may also attach scripts under
/// <see cref="NearLocal"/> ("tag=script;..."), run when someone else within <see cref="RangeLocal"/> (a float in metres,
/// 3.0 by default, about 10 feet) is about to be hurt. They run after the victim's own scripts, with the creature as
/// OBJECT_SELF and the victim's damage event (NWNX_Damage_Get/SetDamageEventData: what they leave is what the victim
/// takes); while they run its local objects <see cref="VictimLocal"/> and <see cref="DamagerLocal"/> tell who is hurt and
/// by whom, and the script judges alliance itself (GetIsFriend) and spends the immediate action itself (OpenWinter.SpendAction).
/// Not for the victim's own damage twice, nor for a dead creature.</para>
/// </summary>
public static class ForkDamageScripts
{
    public const string Local = "OW_DAMAGE_SCRIPTS";
    public const string NearLocal = "OW_NEAR_DAMAGE_SCRIPTS", RangeLocal = "OW_NEAR_DAMAGE_RANGE", VictimLocal = "OW_NEAR_VICTIM", DamagerLocal = "OW_NEAR_DAMAGER";
    public const float DefaultRange = 3f;

    public static List<(string Tag, string Script)> List(GameObject o, string local = Local)
    {
        var list = new List<(string Tag, string Script)>();
        if (!o.Locals.Strings.TryGetValue(local, out var text)) return list;
        foreach (var entry in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = entry.IndexOf('=');
            if (eq > 0 && eq < entry.Length - 1) list.Add((entry[..eq], entry[(eq + 1)..]));
        }
        return list;
    }

    static bool Usable(string s) => s.Length > 0 && s.IndexOfAny(new[] { ';', '=' }) < 0;

    /// <summary>Attaches a script under a tag; the same tag again replaces its script and keeps its place.</summary>
    public static bool Add(GameObject o, string tag, string script, string local = Local)
    {
        if (!Usable(tag) || !Usable(script)) return false;
        var list = List(o, local);
        int at = list.FindIndex(e => e.Tag == tag);
        if (at >= 0) list[at] = (tag, script);
        else list.Add((tag, script));
        Write(o, list, local);
        return true;
    }

    public static bool Remove(GameObject o, string tag, string local = Local)
    {
        var list = List(o, local);
        if (list.RemoveAll(e => e.Tag == tag) == 0) return false;
        Write(o, list, local);
        return true;
    }

    static void Write(GameObject o, List<(string Tag, string Script)> list, string local = Local)
    {
        if (list.Count == 0) o.Locals.Strings.Remove(local);
        else o.Locals.Strings[local] = string.Join(";", list.Select(e => e.Tag + "=" + e.Script));
        o.Locals.Touch(local);
    }

    /// <summary>The creatures near the victim whose near-damage scripts should run, with their scripts (request 345).</summary>
    public static List<(Creature Who, List<(string Tag, string Script)> Scripts)> Bystanders(GameObject victim)
    {
        var found = new List<(Creature, List<(string, string)>)>();
        if (victim.Area == null) return found;
        foreach (var o in victim.Area.Objects)
        {
            if (o is not Creature b || b == victim || b.IsDead || !b.Locals.Strings.ContainsKey(NearLocal)) continue;
            float range = b.Locals.Floats.TryGetValue(RangeLocal, out var r) && r > 0 ? r : DefaultRange;
            if (System.Numerics.Vector3.Distance(b.Position, victim.Position) > range) continue;
            if (List(b, NearLocal) is { Count: > 0 } scripts) found.Add((b, scripts));
        }
        return found;
    }

    /// <summary>AddNearDamageScript (push the creature, the tag, the script; pops OW_YES or OW_NO).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "AddNearDamageScript")]
    static void AddNearCall(Nwnx.NwnxCall n)
    {
        var script = n.PopString();
        var tag = n.PopString();
        n.Push(n.PopObject() is { } o && Add(o, tag, script, NearLocal) ? 1 : 0);
    }

    /// <summary>RemoveNearDamageScript (push the creature, the tag; pops OW_YES or OW_NO).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "RemoveNearDamageScript")]
    static void RemoveNearCall(Nwnx.NwnxCall n)
    {
        var tag = n.PopString();
        n.Push(n.PopObject() is { } o && Remove(o, tag, NearLocal) ? 1 : 0);
    }

    /// <summary>AddDamageScript (push the object, the tag, the script; pops OW_YES or OW_NO).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "AddDamageScript")]
    static void AddCall(Nwnx.NwnxCall n)
    {
        var script = n.PopString();
        var tag = n.PopString();
        n.Push(n.PopObject() is { } o && Add(o, tag, script) ? 1 : 0);
    }

    /// <summary>RemoveDamageScript (push the object, the tag; pops OW_YES or OW_NO).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "RemoveDamageScript")]
    static void RemoveCall(Nwnx.NwnxCall n)
    {
        var tag = n.PopString();
        n.Push(n.PopObject() is { } o && Remove(o, tag) ? 1 : 0);
    }
}
