using System.Globalization;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The whisper link of the Message spell (request 457; PHB p.253, tabletop rules only). The caster points at up to one creature
/// for each caster level, one cast each; for ten minutes a level the caster and those pointed at can whisper to each other and
/// nobody else hears it. In the game a line of the Whisper channel (the one a player says in a whisper) goes to every creature
/// linked to the speaker instead of to the people near, and what the pointed-at ones whisper goes back to the caster alone.
/// A link is kept on both sides as the creature string local OW_MSG_LINK ("hexid:untilSeconds;..." game seconds), so it is saved.
/// </summary>
public static class ForkMessageLink
{
    public const string Local = "OW_MSG_LINK";
    /// <summary><see cref="Link"/> answers.</summary>
    public const int Added = 1, Full = 2, Bad = 3, Renewed = 4, NotApplicable = 5;

    static List<(uint Id, long Until)> Read(Creature c)
    {
        var list = new List<(uint, long)>();
        if (!c.Locals.Strings.TryGetValue(Local, out var s) || s.Length == 0) return list;
        foreach (var part in s.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            int colon = part.IndexOf(':');
            if (colon > 0 && uint.TryParse(part[..colon], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint id)
                && long.TryParse(part[(colon + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out long until)) list.Add((id, until));
        }
        return list;
    }

    static void Write(Creature c, List<(uint Id, long Until)> list)
    {
        if (list.Count == 0) c.Locals.Strings.Remove(Local);
        else c.Locals.Strings[Local] = string.Join(';', list.Select(x => $"{x.Id:X}:{x.Until}"));
        c.Locals.Touch(Local);
    }

    /// <summary>The creatures still linked to this one (those whose time is up or who are gone are let go).</summary>
    public static List<Creature> Linked(World w, Creature c)
    {
        var all = Read(c);
        if (all.Count == 0) return [];
        var live = all.Where(x => x.Until > w.GameTime && w.Get(x.Id) is Creature { IsDestroyed: false }).ToList();
        if (live.Count != all.Count) Write(c, live);
        return live.Select(x => (Creature)w.Get(x.Id)!).ToList();
    }

    /// <summary>
    /// Points the caster's message at a creature for this many seconds; <paramref name="max"/> the most it may have linked (its caster
    /// level). <see cref="Added"/>, <see cref="Renewed"/> (it was linked already, the time starts over), <see cref="Full"/>, <see cref="Bad"/>,
    /// <see cref="NotApplicable"/> (classic rules).
    /// </summary>
    public static int Link(World w, Creature caster, Creature target, double seconds, int max)
    {
        if (!ForkRaceGaps.Tabletop(w)) return NotApplicable;
        if (caster == target || caster.IsDestroyed || target.IsDestroyed || seconds <= 0) return Bad;
        var mine = Linked(w, caster);
        bool known = mine.Contains(target);
        if (!known && mine.Count >= Math.Max(1, max)) return Full;
        long until = (long)(w.GameTime + seconds);
        Put(caster, target.Id, until);
        Put(target, caster.Id, until);
        w.Output?.SendMessage(caster, $"〔传讯术〕你的悄悄话现在只有{Name(w, target)}听得见；用悄悄话频道说话即可，对方也能这样回你。");
        if (Told(target) is { } pc) w.Output?.SendMessage(pc, $"〔传讯术〕{Name(w, caster)}对你施了传讯术：你可以用悄悄话频道回复，只有对方听得见。");
        return known ? Renewed : Added;
    }

    static void Put(Creature c, uint other, long until)
    {
        var list = Read(c).Where(x => x.Id != other).ToList();
        list.Add((other, until));
        Write(c, list);
    }

    /// <summary>
    /// A line whispered by the speaker: when it has a link, it goes to those linked to it and to nobody else, and this answers true.
    /// </summary>
    public static bool Relay(World w, Creature speaker, string text, string prefix = "传讯术", Func<Creature, bool>? accepts = null)
    {
        if (!ForkRaceGaps.Tabletop(w) || !speaker.Locals.Strings.ContainsKey(Local)) return false;
        var to = Linked(w, speaker);
        if (to.Count == 0) return false;
        string line = $"〔{prefix}〕{Name(w, speaker)}：{text}";
        foreach (var member in to)
        {
            if (accepts != null && !accepts(member)) continue;   // 677 G: refused; the callback does the rebound
            if (Told(member) is { } pc) w.Output?.SendMessage(pc, line);
            else Society.SocietyService.Hear(w, speaker, member, text);
        }
        if (Told(speaker) is { } own) w.Output?.SendMessage(own, $"〔{prefix}〕你：{text}");
        return true;
    }

    static Creature? Told(Creature c) => Players.FamiliarPossession.Told(c)?.Creature;

    static string Name(World w, Creature c) => c.DisplayName(w.Resources.Talk) is { Length: > 0 } n ? n : c.Tag;
}
