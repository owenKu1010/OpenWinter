using System.Numerics;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 669, the rune circles that do something when whoever stands in them asks (Races of Stone p.168-170): the gnome
/// circle of charm (<see cref="Charm"/>: a gnome bard spends a use of bardic music to cast charm monster at its bard level)
/// and the goliath circle of words (<see cref="Word"/>: a full-round action sends a short message, as sending, to a creature
/// standing in another circle of words, which may answer once). Client requests runecircle-list and runecircle-use
/// {id, target, text}, answered by the notice <see cref="Notice"/>; scripts use OW_RuneCircleUse.
/// </summary>
public static class ForkRuneCircleUse
{
    public const string Charm = "gnomecharm", Word = "goliathword", Reply = "reply";
    public const string Notice = "runecircle-state", ReplyLocal = "OW_RUNEWORD_REPLY", Event = "OW_ON_RUNEWORD";
    public const int CharmMonster = 15, BardClass = 1, Gnome = 2;
    /// <summary>Sending's twenty-five words, as characters.</summary>
    public const int MaxLength = 100;

    public static bool HasUse(string label) => label.Equals(Charm, StringComparison.OrdinalIgnoreCase) || label.Equals(Word, StringComparison.OrdinalIgnoreCase);

    static int BardLevel(Creature c) => c.Classes.Where(k => k.Class == BardClass).Sum(k => k.Level);

    static Placeable? CircleOf(World w, Creature c, string label) =>
        c.Area == null || !ForkRuneCircle.Inside(w, c).Contains(label) ? null
        : ForkRuneCircle.Circles(c.Area)
            .Where(p => p.Locals.Strings[ForkRuneCircle.LabelLocal].Equals(label, StringComparison.OrdinalIgnoreCase))
            .OrderBy(p => Vector3.Distance(p.Position, c.Position)).FirstOrDefault();

    /// <summary>The creatures standing in another circle of words than the sender's.</summary>
    public static List<Creature> Listeners(World w, Creature c)
    {
        var mine = CircleOf(w, c, Word);
        if (mine == null) return new();
        return w.Areas.Where(a => ForkRuneCircle.Circles(a).Any())
            .SelectMany(a => a.Objects.OfType<Creature>())
            .Where(other => other != c && CircleOf(w, other, Word) is { } theirs && theirs != mine)
            .ToList();
    }

    static string Name(World w, Creature c) => c.DisplayName(w.Resources.Talk) is { Length: > 0 } name ? name : c.Tag;

    static void Deliver(World w, Creature from, Creature to, string text)
    {
        if (Players.FamiliarPossession.Told(to)?.Creature is { } player) w.Output?.SendMessage(player, $"{Name(w, from)}：{text}");
        Nwnx.NwnxEvent.Begin(w, Event, from)?.AddObject("TARGET", to.Id).Add("TEXT", text).Fire();
    }

    /// <summary>Uses a circle's ability. Null when done, else why not (player text).</summary>
    public static string? Use(World w, Creature c, string ability, Creature? target, string text)
    {
        if (w.ClassicRules || c.IsDead) return "现在无法使用。";
        text = text.Trim();
        if (text.Length > MaxLength) text = text[..MaxLength];
        switch (ability.ToLowerInvariant())
        {
            case Charm:
            {
                if (CircleOf(w, c, Charm) == null) return "你不在魅惑之环里。";
                int level = BardLevel(c);
                if (!c.IsRace(Gnome) || level <= 0) return "只有侏儒吟游诗人能用这个环。";
                if (target == null || target == c || target.IsDead || target.Area != c.Area) return "请选择一个目标。";
                float reach = (25 + 5 * (level / 2)) * 0.3048f;
                if (Vector3.Distance(c.Position, target.Position) > reach) return "目标太远了。";
                if (CreatureRules.RemainingFeatUses(w, c, NwRules.FeatBardSongs) <= 0) return "吟游诗人音乐的次数用完了。";
                if (!TurnEconomy.Spend(w, c, TurnEconomy.Standard)) return "这一轮没有可用的动作了。";
                if (!ForkCastAs.Cast(w, c, CharmMonster, target, c.Location, level, BardClass, spellLevel: 3)) return "现在无法使用。";
                CreatureRules.AdjustFeatUses(w, c, NwRules.FeatBardSongs, -1);
                return null;
            }
            case Word:
            {
                if (CircleOf(w, c, Word) == null) return "你不在话语之环里。";
                if (text.Length == 0) return "请输入要传的话。";
                if (target == null || !Listeners(w, c).Contains(target)) return "对方不在另一个话语之环里。";
                if (!TurnEconomy.Spend(w, c, TurnEconomy.FullRound)) return "这一轮没有可用的动作了。";
                Deliver(w, c, target, text);
                target.Locals.Ints[ReplyLocal] = unchecked((int)c.Id);
                if (Players.FamiliarPossession.Told(target)?.Creature is { } hears) Send(w, hears);
                return null;
            }
            case Reply:
            {
                // PHB sending: the one reached may answer at once, with no action of its own.
                if (!c.Locals.Ints.TryGetValue(ReplyLocal, out int id) || w.Get(unchecked((uint)id)) is not Creature sender) return "没有可回复的话。";
                if (text.Length == 0) return "请输入要传的话。";
                c.Locals.Ints.Remove(ReplyLocal);
                Deliver(w, c, sender, text);
                return null;
            }
            default:
                return "这个环没有这种能力。";
        }
    }

    public static object State(World w, Creature c)
    {
        var inside = c.Area == null ? new HashSet<string>() : ForkRuneCircle.Inside(w, c);
        var abilities = new List<object>();
        if (inside.Contains(Charm) && c.IsRace(Gnome) && BardLevel(c) > 0)
            abilities.Add(new { id = Charm, name = "魅惑之环", target = "creature", usesLeft = Math.Min(100, CreatureRules.RemainingFeatUses(w, c, NwRules.FeatBardSongs)) });
        bool word = inside.Contains(Word);
        if (word) abilities.Add(new { id = Word, name = "话语之环", target = "message", usesLeft = -1 });
        return new
        {
            abilities,
            targets = word ? Listeners(w, c).Select(x => new { id = x.Id, name = Name(w, x) }).ToArray() : [],
            reply = c.Locals.Ints.TryGetValue(ReplyLocal, out int id) && w.Get(unchecked((uint)id)) is Creature sender ? Name(w, sender) : "",
        };
    }

    public static void Send(World w, Creature c) => w.Output?.Notify(Notice, c, State(w, c), c);

    [ClientRequest("runecircle-list")]
    static void List(Request r) => Send(r.World, r.Player);

    [ClientRequest("runecircle-use")]
    static void UseRequest(Request r)
    {
        if (Use(r.World, r.Player, r.Str("id"), r.Obj<Creature>("target"), r.Str("text")) is { } why) r.World.Output?.SendMessage(r.Player, why);
        Send(r.World, r.Player);
    }
}
