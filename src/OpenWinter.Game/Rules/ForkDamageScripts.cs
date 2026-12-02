using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 300: several damage scripts on one object (CPsi Fate Link, Share Pain, Energy Retort, Iron Body of the mind: each
/// steps in when its bearer is hurt). Each is attached under a tag; they are kept in the object's local string
/// <see cref="Local"/> ("tag=script;tag2=script2"), so they are saved with it. They run with NWNX_Damage's damage event
/// (OBJECT_SELF the damaged object, NWNX_Damage_Get/SetDamageEventData), after the object's own or the global
/// NWNX_Damage script, in the order they were first attached, each seeing what the ones before it left. Both rule sets.
/// </summary>
public static class ForkDamageScripts
{
    public const string Local = "OW_DAMAGE_SCRIPTS";

    public static List<(string Tag, string Script)> List(GameObject o)
    {
        var list = new List<(string Tag, string Script)>();
        if (!o.Locals.Strings.TryGetValue(Local, out var text)) return list;
        foreach (var entry in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = entry.IndexOf('=');
            if (eq > 0 && eq < entry.Length - 1) list.Add((entry[..eq], entry[(eq + 1)..]));
        }
        return list;
    }

    static bool Usable(string s) => s.Length > 0 && s.IndexOfAny(new[] { ';', '=' }) < 0;

    /// <summary>Attaches a script under a tag; the same tag again replaces its script and keeps its place.</summary>
    public static bool Add(GameObject o, string tag, string script)
    {
        if (!Usable(tag) || !Usable(script)) return false;
        var list = List(o);
        int at = list.FindIndex(e => e.Tag == tag);
        if (at >= 0) list[at] = (tag, script);
        else list.Add((tag, script));
        Write(o, list);
        return true;
    }

    public static bool Remove(GameObject o, string tag)
    {
        var list = List(o);
        if (list.RemoveAll(e => e.Tag == tag) == 0) return false;
        Write(o, list);
        return true;
    }

    static void Write(GameObject o, List<(string Tag, string Script)> list)
    {
        if (list.Count == 0) o.Locals.Strings.Remove(Local);
        else o.Locals.Strings[Local] = string.Join(";", list.Select(e => e.Tag + "=" + e.Script));
        o.Locals.Touch(Local);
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
