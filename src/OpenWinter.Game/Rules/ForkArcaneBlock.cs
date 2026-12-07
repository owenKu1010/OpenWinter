using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 734 item 2 (PHB nightmare: "unable to regain arcane spells for the next 24 hours"): for so many game hours a rest
/// gives back everything it otherwise does except arcane spells. Prepared arcane spells that were used stay used and an arcane
/// spontaneous caster's spent slots stay spent (classes.2da Arcane). Divine spells, spell-like abilities and psionics come back.
/// </summary>
public static class ForkArcaneBlock
{
    /// <summary>Creature local int: the calendar hour (<see cref="GameClock.TotalHours"/>) at which arcane spells can be regained again.</summary>
    public const string Local = "OW_NO_ARCANE_UNTIL";
    public const string Message = "You can't regain arcane spells yet.";

    /// <summary>Game hours left; 0: not blocked.</summary>
    public static int HoursLeft(World w, Creature c) =>
        c.Locals.Ints.TryGetValue(Local, out int until) && until > w.Clock.TotalHours ? (int)(until - w.Clock.TotalHours) : 0;

    /// <summary>Blocks for that many game hours (a longer block already there stays); 0 or less lifts it.</summary>
    public static void Block(World w, Creature c, int hours)
    {
        if (hours <= 0) c.Locals.Ints.Remove(Local);
        else c.Locals.Ints[Local] = (int)(w.Clock.TotalHours + Math.Max(hours, HoursLeft(w, c)));
        c.Locals.Touch(Local);
    }

    /// <summary>Called before a rest readies spells; the returned action puts the arcane ones back as they were. Null: not blocked.</summary>
    internal static Action? Keep(World w, Creature c)
    {
        if (HoursLeft(w, c) <= 0) return null;
        var classes = w.Resources.TwoDA("classes");
        var arcane = Enumerable.Range(0, c.Classes.Count).Where(i => classes.GetInt(c.Classes[i].Class, "Arcane") != 0).ToList();
        if (arcane.Count == 0) return null;
        var spent = new List<(int Class, int Level, int Index)>();
        foreach (int ci in arcane)
            for (int level = 0; level < 10; level++)
            {
                var list = c.Classes[ci].Memorized[level];
                for (int i = 0; i < list.Count; i++)
                    if (!list[i].Ready) spent.Add((ci, level, i));
            }
        var slots = c.SpellSlotsLeft.Where(s => arcane.Contains(s.Key.ClassIndex)).ToList();
        return () =>
        {
            foreach (var (ci, level, i) in spent)
            {
                var list = c.Classes[ci].Memorized[level];
                if (i < list.Count) list[i] = (list[i].Spell, list[i].Meta, false);
            }
            foreach (var (key, left) in slots) c.SpellSlotsLeft[key] = left;
            if (c.HasPlayer) w.Output?.SendMessage(c, Message);
        };
    }

    /// <summary>BlockArcaneRest (push the creature, the game hours or -1 to only ask; pops the hours left).</summary>
    [NwnxFunc("OpenWinter", "BlockArcaneRest")]
    static void Call(NwnxCall n)
    {
        int hours = n.PopInt();
        var c = n.PopObject<Creature>();
        if (c == null) { n.Push(0); return; }
        if (hours >= 0) Block(n.World, c, hours);
        n.Push(HoursLeft(n.World, c));
    }
}
