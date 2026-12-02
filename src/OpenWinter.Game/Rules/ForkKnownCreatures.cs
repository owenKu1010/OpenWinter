using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 196: the creatures a character knows of, to pick one for a spell or power that reaches a creature by
/// acquaintance (XPH Remote Viewing, PHB Scrying, Sending). Both rule sets. A player's character notes every creature it
/// sees (through a remote-viewing sensor too), its party members are noted as the list is asked for, and a script can
/// add one (OW_KnownCreatureAdd). The player picks one in the spellbook (request creature-pick: {pick} the index,
/// {forget} the index to drop; the engine answers known-creatures: picked, creatures with index, name, area, here,
/// party) or a script does (OW_KnownCreaturePick); the spell's script reads the pick (OW_KnownCreaturePicked).
/// Kept as creature locals, so saved with it: OW_KNOWN (how many), OW_KNOWN_&lt;n&gt; (object id|tag|name) and
/// OW_KNOWN_PICK (the chosen one + 1). Past <see cref="Most"/> the oldest is dropped. One no longer in the module
/// (or dead and gone) stays on the list but is not found.
/// </summary>
public static class ForkKnownCreatures
{
    public const string LocalCount = "OW_KNOWN", LocalPrefix = "OW_KNOWN_", LocalPick = "OW_KNOWN_PICK";
    public const int Most = 100;

    public readonly record struct Known(uint Id, string Tag, string Name);

    public static List<Known> List(Creature c)
    {
        var list = new List<Known>();
        int count = Math.Clamp(c.Locals.Ints.GetValueOrDefault(LocalCount), 0, Most);
        for (int i = 0; i < count; i++)
        {
            string[] bits = c.Locals.Strings.GetValueOrDefault(LocalPrefix + i, "").Split('|', 3);
            if (bits.Length < 3 || !uint.TryParse(bits[0], out uint id)) continue;
            list.Add(new Known(id, bits[1], bits[2]));
        }
        return list;
    }

    static void Store(Creature c, List<Known> list)
    {
        int old = c.Locals.Ints.GetValueOrDefault(LocalCount);
        for (int i = 0; i < Math.Max(old, list.Count); i++)
        {
            if (i < list.Count) c.Locals.Strings[LocalPrefix + i] = $"{list[i].Id}|{list[i].Tag.Replace('|', '/')}|{list[i].Name}";
            else c.Locals.Strings.Remove(LocalPrefix + i);
            c.Locals.Touch(LocalPrefix + i);
        }
        c.Locals.Ints[LocalCount] = list.Count;
        c.Locals.Touch(LocalCount);
    }

    internal static string NameOf(World w, Creature t) => t.Name.Resolve(w.Resources.Talk).Replace('|', '/').Trim();

    /// <summary>Notes a creature (one already known is brought up to date). Its index, or -1.</summary>
    public static int Add(World w, Creature c, Creature t)
    {
        if (t == c || t.IsDestroyed || ForkRemoteView.IsSensor(t)) return -1;
        var list = List(c);
        var known = new Known(t.Id, t.Tag, NameOf(w, t));
        int i = list.FindIndex(k => k.Id == t.Id);
        if (i >= 0)
        {
            if (list[i] == known) return i;
            list[i] = known;
        }
        else
        {
            if (list.Count >= Most) Remove(c, 0, list);
            list.Add(known);
            i = list.Count - 1;
        }
        Store(c, list);
        return i;
    }

    public static bool Remove(Creature c, int index) => Remove(c, index, null);

    static bool Remove(Creature c, int index, List<Known>? keep)
    {
        var list = keep ?? List(c);
        if (index < 0 || index >= list.Count) return false;
        list.RemoveAt(index);
        if (keep == null) Store(c, list);
        int pick = c.Locals.Ints.GetValueOrDefault(LocalPick) - 1;
        if (pick == index) c.Locals.Ints.Remove(LocalPick);
        else if (pick > index) c.Locals.Ints[LocalPick] = pick;
        c.Locals.Touch(LocalPick);
        return true;
    }

    /// <summary>The creature an entry stands for in the running module: the same object if it is still there, else the first of that tag and name; null when none.</summary>
    public static Creature? Find(World w, Known k)
    {
        if (w.Get(k.Id) is Creature same && !same.IsDestroyed && same.Tag == k.Tag && NameOf(w, same) == k.Name) return same;
        if (k.Tag.Length == 0) return null;
        return w.AllObjects.OfType<Creature>().FirstOrDefault(t => !t.IsDestroyed && t.Area != null && t.Tag == k.Tag && NameOf(w, t) == k.Name);
    }

    public static bool Pick(Creature c, int index)
    {
        if (index < 0 || index >= List(c).Count) return false;
        c.Locals.Ints[LocalPick] = index + 1;
        c.Locals.Touch(LocalPick);
        return true;
    }

    /// <summary>The index of the creature chosen, or -1.</summary>
    public static int Picked(Creature c) => c.Locals.Ints.GetValueOrDefault(LocalPick) - 1 is int i && i >= 0 && i < List(c).Count ? i : -1;

    /// <summary>A player's character (or its sensor) saw a creature: it is noted on the character.</summary>
    public static void Saw(World w, Creature viewer, GameObject seen)
    {
        var c = ForkRemoteView.BodyOf(viewer) ?? viewer;
        if (seen is Creature t && (c.IsPC || c.FamiliarController != null)) Add(w, c, t);
    }

    /// <summary>Notes the character's party members (as its list is asked for).</summary>
    public static void NoteParty(World w, Creature c)
    {
        foreach (var m in Society.PartyService.Of(w).PartyOf(c))
            if (m != c) Add(w, c, m);
    }

    /// <summary>KnownCreature (push the creature, what: 0 count, 1 add, 2 remove, 3 pick, 4 the picked one; the index; the creature to add. Pops 1, the answer, the entry's name, the creature it stands for).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "KnownCreature")]
    static void KnownCall(Nwnx.NwnxCall n)
    {
        var target = n.PopObject<Creature>();
        int index = n.PopInt(), what = n.PopInt();
        if (n.PopObject<Creature>() is not { } c) { n.Push(2); return; }
        int answer = what switch
        {
            1 => index = target != null ? Add(n.World, c, target) : -1,
            2 => Remove(c, index) ? 1 : 0,
            3 => Pick(c, index) ? 1 : 0,
            4 => index = Picked(c),
            _ => List(c).Count,
        };
        var list = List(c);
        bool has = what != 2 && index >= 0 && index < list.Count;
        n.Push(Nwnx.NwnxValue.Object(has && Find(n.World, list[index]) is { } found ? found.Id : GameObject.InvalidId));
        n.Push(has ? list[index].Name : "");
        n.Push(answer);
        n.Push(1);
    }
}
