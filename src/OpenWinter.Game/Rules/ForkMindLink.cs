using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 421 (communion aura, Expanded Psionics Handbook p.120): a psionic mind link between creatures. Unlike
/// <see cref="ForkTelepathyLink"/> a creature may be linked to any number of others and the link has no time limit;
/// scripts make and break it as creatures enter and leave an aura. It is kept in both creatures' local string
/// <see cref="Local"/> (object ids, comma separated), so a save keeps it. What a linked creature says aloud (talk, whisper)
/// reaches the players of all its living linked partners, marked as a telepathic message.
/// </summary>
public static class ForkMindLink
{
    public const string Local = "OW_MINDLINK";

    static List<uint> Ids(GameObject c) =>
        c.Locals.Strings.GetValueOrDefault(Local, "").Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(s => uint.TryParse(s, out uint id) ? id : GameObject.InvalidId).Where(i => i != GameObject.InvalidId).ToList();

    static void Store(GameObject c, List<uint> ids)
    {
        if (ids.Count == 0) c.Locals.Strings.Remove(Local); else c.Locals.Strings[Local] = string.Join(',', ids);
        c.Locals.Touch(Local);
    }

    /// <summary>Links (<paramref name="on"/>) or unlinks the two creatures. False: the same creature, or one is missing.</summary>
    public static bool Set(Creature? a, Creature? b, bool on)
    {
        if (a == null || b == null || a == b) return false;
        foreach (var (x, y) in new[] { (a, b), (b, a) })
        {
            var ids = Ids(x);
            if (on) { if (!ids.Contains(y.Id)) ids.Add(y.Id); }
            else ids.Remove(y.Id);
            Store(x, ids);
        }
        return true;
    }

    /// <summary>Whether the two are linked (both ends agree).</summary>
    public static bool Linked(Creature a, Creature b) => Ids(a).Contains(b.Id) && Ids(b).Contains(a.Id);

    /// <summary>The living, present creatures the speaker is linked to.</summary>
    public static List<Creature> Partners(World w, GameObject speaker)
    {
        var list = new List<Creature>();
        if (speaker is not Creature c) return list;
        foreach (uint id in Ids(c))
            if (w.Get(id) is Creature { IsDestroyed: false, IsDead: false } o && Ids(o).Contains(c.Id)) list.Add(o);
        return list;
    }
}
