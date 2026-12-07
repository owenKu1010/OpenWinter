using System.Runtime.CompilerServices;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Skill Mastery that the player picks (request 605; PHB p.51 rogue Skill Mastery, the half-elf ranger's and the delver's the same): a feat that lets its
/// holder choose a number of skills, 3 plus the Intelligence modifier, and take 10 on those even under stress. fork_skillmastery.2da, one row a feat:
/// Feat, Count (default 3), AddInt (1: plus the Intelligence modifier, at least 1 in all), ClassOnly (1: only class skills of one of its classes can be chosen),
/// Prefix (blank: the picks are kept in the creature string <see cref="PicksPrefix"/>+Feat and <see cref="ForkSkillIf.TakesTen"/> reads them; else every pick
/// also sets the int Prefix+skill = 1, as the delver's OW_MASTER_SKILL_ does). Tabletop rules only.
/// <para>The player is asked by itself (every couple of seconds, one skill at a time in the same window as <see cref="ForkPrompt.Choose"/>) while picks are owed;
/// a cancel stops the asking until the next log-in, and a script can ask again with OW_SkillMasteryAsk. Picks stay, as long as the feat does.</para>
/// </summary>
public sealed class ForkSkillMastery : IWorldSystem
{
    public const string Table = "fork_skillmastery", PicksPrefix = "OW_MASTERY_";
    const float Every = 2f;

    readonly World _world;
    float _wait;
    static readonly ConditionalWeakTable<Creature, object> Declined = new();
    static readonly ConditionalWeakTable<Creature, object> Asking = new();

    public ForkSkillMastery(World world) { _world = world; }
    public int Order => 63;

    /// <summary>The skills picked for the feat, skills.2da rows.</summary>
    public static List<int> Picks(Creature c, int feat) =>
        (c.Locals.Strings.GetValueOrDefault(PicksPrefix + feat) ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => int.TryParse(s, out int v) ? v : -1).Where(v => v >= 0).ToList();

    /// <summary>Whether a skill is one of the picks of a feat the creature holds (what ForkSkillIf.TakesTen asks).</summary>
    public static bool Takes(World w, Creature c, int skill)
    {
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Feat", -1) is >= 0 and var feat && Picks(c, feat).Contains(skill) && CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) return true;
        return false;
    }

    /// <summary>How many picks a feat gives the creature (0 when the table has no row for it or the creature does not hold it).</summary>
    public static int Allowed(World w, Creature c, int feat)
    {
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
        {
            if (t.GetInt(r, "Feat", -1) != feat) continue;
            if (!CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) return 0;
            int n = t.GetInt(r, "Count", 3);
            if (t.GetInt(r, "AddInt", 1) != 0) n += CreatureRules.AbilityModifier(w, c, 3);
            return Math.Max(1, n);
        }
        return 0;
    }

    /// <summary>The picks still owed in all: (feat, how many) for each feat the creature holds.</summary>
    public static IEnumerable<(int Feat, int Owed)> Owed(World w, Creature c)
    {
        if (!Combat.ForkClassRules.Pnp(w)) yield break;
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Feat", -1) is >= 0 and var feat && Allowed(w, c, feat) - Picks(c, feat).Count is > 0 and var owed) yield return (feat, owed);
    }

    /// <summary>The skills the creature could still pick for the feat.</summary>
    public static List<int> Choices(World w, Creature c, int feat)
    {
        var t = w.Resources.TwoDA(Table);
        int row = -1;
        for (int r = 0; r < t.RowCount; r++) if (t.GetInt(r, "Feat", -1) == feat) row = r;
        var picked = Picks(c, feat);
        var list = new List<int>();
        var skills = w.Resources.TwoDA("skills");
        for (int s = 0; s < skills.RowCount; s++)
        {
            if (row < 0 || picked.Contains(s) || skills.Get(s, "Label") is "****" or "") continue;
            if (t.GetInt(row, "ClassOnly", 1) != 0 && !ProgressionRules.IsClassSkillForAny(w, c, s)) continue;
            list.Add(s);
        }
        return list;
    }

    /// <summary>Records a pick: false when it is not allowed (no pick owed, already picked, not a choice).</summary>
    public static bool Pick(World w, Creature c, int feat, int skill)
    {
        if (Allowed(w, c, feat) - Picks(c, feat).Count <= 0 || !Choices(w, c, feat).Contains(skill)) return false;
        string key = PicksPrefix + feat;
        c.Locals.Strings[key] = string.Join(';', Picks(c, feat).Append(skill));
        c.Locals.Touch(key);
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Feat", -1) == feat && t.Get(r, "Prefix").Trim() is { Length: > 0 } prefix && prefix != "****")
            {
                c.Locals.Ints[prefix + skill] = 1;
                c.Locals.Touch(prefix + skill);
            }
        return true;
    }

    /// <summary>Opens the window for the first feat with picks owed; false when nothing is owed or the player cannot be asked.</summary>
    public static bool Ask(World w, Creature c)
    {
        if (!c.HasPlayer || Asking.TryGetValue(c, out _)) return false;
        foreach (var (feat, _) in Owed(w, c))
        {
            var choices = Choices(w, c, feat);
            if (choices.Count == 0) continue;
            var names = choices.Select(s => ProgressionRules.SkillName(w, s)).ToList();
            int left = Allowed(w, c, feat) - Picks(c, feat).Count;
            Asking.AddOrUpdate(c, new object());
            bool asked = ForkPrompt.Choose(w, c, $"{ProgressionRules.FeatName(w, feat)}: {left}", names, i =>
            {
                Asking.Remove(c);
                Pick(w, c, feat, choices[i]);
                Ask(w, c);                              // the next one, if more are owed
            }, () => { Asking.Remove(c); Declined.AddOrUpdate(c, new object()); });
            if (!asked) Asking.Remove(c);
            return asked;
        }
        return false;
    }

    public void Step(float dt)
    {
        if ((_wait += dt) < Every) return;
        _wait = 0;
        if (!Combat.ForkClassRules.Pnp(_world)) return;
        foreach (var c in _world.AllObjects.OfType<Creature>().Where(x => x.IsPC && x.HasPlayer && !x.IsDead && x.Area != null).ToList())
            if (!Declined.TryGetValue(c, out _) && !Asking.TryGetValue(c, out _)) Ask(_world, c);
    }

    /// <summary>SkillMasteryAsk (push the player; pops 1 when a window opened; forgets an earlier cancel).</summary>
    [NwnxFunc("OpenWinter", "SkillMasteryAsk")]
    static void AskCall(NwnxCall n)
    {
        var c = n.PopObject<Creature>();
        if (c != null) Declined.Remove(c);
        n.Push(c != null && Ask(n.World, c) ? 1 : 0);
    }

    /// <summary>SkillMasteryOwed (push the creature; pops how many picks it still owes in all).</summary>
    [NwnxFunc("OpenWinter", "SkillMasteryOwed")]
    static void OwedCall(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? Owed(n.World, c).Sum(o => o.Owed) : 0);
}
