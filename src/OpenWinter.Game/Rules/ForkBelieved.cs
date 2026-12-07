using System.Globalization;
using System.Numerics;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 735 item 1 (an illusion a creature believes, e.g. a false wall of fire): a circle the creature takes for dangerous
/// ground. A creature no player drives paths round it and won't step into it; nobody else sees anything. Tabletop rules only.
/// Being fooled about who someone is needs nothing of this: SetIsTemporaryFriend does that, and a false sound is an action to walk there.
/// </summary>
public static class ForkBelieved
{
    /// <summary>Creature local string: "x|y|metres|rule second it ends" circles, ";" apart.</summary>
    public const string Local = "OW_BELIEVED_HAZARD";

    static List<(Vector2 Centre, float Radius, float Until)> Read(Creature c)
    {
        var list = new List<(Vector2, float, float)>();
        foreach (string one in (c.Locals.Strings.GetValueOrDefault(Local) ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = one.Split('|');
            if (p.Length == 4 && float.TryParse(p[0], CultureInfo.InvariantCulture, out float x) && float.TryParse(p[1], CultureInfo.InvariantCulture, out float y)
                && float.TryParse(p[2], CultureInfo.InvariantCulture, out float r) && float.TryParse(p[3], CultureInfo.InvariantCulture, out float until))
                list.Add((new Vector2(x, y), r, until));
        }
        return list;
    }

    static void Write(Creature c, List<(Vector2 Centre, float Radius, float Until)> list)
    {
        if (list.Count == 0) c.Locals.Strings.Remove(Local);
        else c.Locals.Strings[Local] = string.Join(';', list.Select(a => string.Create(CultureInfo.InvariantCulture, $"{a.Centre.X}|{a.Centre.Y}|{a.Radius}|{a.Until}")));
        c.Locals.Touch(Local);
    }

    /// <summary>The creature believes there is danger there for so many seconds; a radius of 0 or less forgets all it believed.</summary>
    public static void Believe(World w, Creature c, Vector3 at, float metres, float seconds)
    {
        var list = metres <= 0 ? new() : Read(c).Where(a => a.Until > w.RuleTime).ToList();
        if (metres > 0 && seconds > 0) list.Add((new Vector2(at.X, at.Y), metres, (float)w.RuleTime + seconds));
        Write(c, list);
    }

    /// <summary>The circles the creature's path goes round now (one it already stands in is left out).</summary>
    public static IEnumerable<(Vector2 Centre, float Radius)> Circles(World w, Creature c)
    {
        if (c.HasPlayer || !c.Locals.Strings.ContainsKey(Local) || !Combat.ForkClassRules.Pnp(w)) yield break;
        var here = new Vector2(c.Position.X, c.Position.Y);
        foreach (var a in Read(c))
            if (a.Until > w.RuleTime && Vector2.Distance(here, a.Centre) > a.Radius)
                yield return (a.Centre, a.Radius);
    }

    /// <summary>Whether that step would take it into danger it believes in.</summary>
    public static bool Blocks(World w, Creature c, Vector3 to) =>
        c.Locals.Strings.Count != 0 && Circles(w, c).Any(a => Vector2.Distance(a.Centre, new Vector2(to.X, to.Y)) <= a.Radius);

    /// <summary>BelieveHazard (push the creature, the position, the radius in metres, the seconds).</summary>
    [NwnxFunc("OpenWinter", "BelieveHazard")]
    static void Call(NwnxCall n)
    {
        float seconds = n.PopFloat(), metres = n.PopFloat();
        var at = n.PopVector();
        if (n.PopObject<Creature>() is { } c) Believe(n.World, c, at, metres, seconds);
    }
}
