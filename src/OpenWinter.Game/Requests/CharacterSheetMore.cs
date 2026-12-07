using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Requests;

/// <summary>Request 772 items 3, 6 and 7: the character sheet's languages, level history and per-day abilities.</summary>
static class CharacterSheetMore
{
    /// <summary>Opens the module's "learn a language" window (what is offered on entering and on a level), when the player asks.</summary>
    [ClientRequest("learn-languages")]
    static void Learn(Request r) => ForkLanguages.Offer(r.World, r.Player);

    /// <summary>
    /// The languages the character speaks, each with where it has it from (race, feat, learned) and whether it reads. Null under
    /// the classic rules, where everyone speaks everything. A tongue taken for an Intelligence bonus and one bought with skill
    /// points are both "learned": the character record does not keep which.
    /// </summary>
    public static object[]? Languages(World w, Creature c)
    {
        if (!w.Pnp(PnpRule.Languages)) return null;
        var race = ForkLanguages.RaceAutoRows(w, c.Race);
        if (race.Count == 0 && c.IsPC) race = ForkLanguages.ForNew(w, c, -1)?.Own ?? [];
        var learnt = ForkLanguages.Learnt(c);
        var feats = ForkLanguages.FeatRows(w, c);
        bool literate = ForkLanguages.Literate(w, c);
        return ForkLanguages.KnownRows(w, c).Select(row => (object)new
        {
            id = row,
            name = ForkLanguages.Name(w, row),
            source = race.Contains(row) ? "race" : !learnt.Contains(row) && feats.Contains(row) ? "feat" : "learned",
            literate,
        }).ToArray();
    }

    /// <summary>The languages still to be chosen: those left from creation and those a class owes.</summary>
    public static int LanguagePicks(World w, Creature c) => !w.Pnp(PnpRule.Languages) ? 0
        : Math.Max(0, c.Locals.Ints.GetValueOrDefault(ForkLanguages.FreeLocal)) + Math.Max(0, ForkClassCounts.LanguagesOwed(w, c));

    /// <summary>
    /// What each level gave, from the level history: class, hit die rolled, feats, skill ranks gained, the ability raised (-1
    /// none). Empty for a creature without a history.
    /// </summary>
    public static object[] Levels(World w, Creature c)
    {
        var feat = w.Resources.TwoDA("feat");
        var classes = w.Resources.TwoDA("classes");
        string Text(int strref) => strref >= 0 ? w.Resources.TlkString(unchecked((uint)strref)) : "";
        return c.Template.GetList("LvlStatList").Select((entry, i) =>
        {
            int cls = (int)entry.GetInt("LvlStatClass");
            return (object)new
            {
                level = i + 1,
                @class = cls,
                className = Text(classes.GetInt(cls, "Name", -1)),
                hp = (int)entry.GetInt("LvlStatHitDie"),
                feats = entry.GetList("FeatList").Select(f => (int)f.GetInt("Feat"))
                    .Select(f => new { id = f, name = Text(feat.GetInt(f, "FEAT", -1)) }).ToArray(),
                skillPoints = entry.GetList("SkillList").Sum(s => Math.Max(0, (int)(sbyte)s.GetInt("Rank"))),
                ability = entry.Has("LvlStatAbility") && entry.GetInt("LvlStatAbility") is >= 0 and < 6 and var a ? (int)a : -1,
            };
        }).ToArray();
    }

    /// <summary>The race's favoured class, -1 when it is whichever class is highest.</summary>
    public static int FavoredClass(World w, Creature c)
    {
        var (set, highest) = CreatureRules.FavoredClasses(w, c);
        return highest || set.Count == 0 ? -1 : set.Min();
    }

    /// <summary>
    /// The abilities with a number of uses a day: one row a pool (every rank of a feat draws on its highest), the ones without a
    /// limit left out. <c>class</c> is the character's class that granted the feat by level, -1 when none did.
    /// </summary>
    public static object[] Resources(World w, Creature c)
    {
        var feat = w.Resources.TwoDA("feat");
        var pools = new Dictionary<int, (int Feat, int Max)>();
        foreach (int f in CreatureRules.AllFeats(w, c).Distinct())
        {
            int rank = CreatureRules.HighestOwnedFeat(w, c, f);
            if (rank < 0 || pools.ContainsKey(rank)) continue;
            int max = CreatureRules.MaxFeatUses(w, c, f);
            if (max > 0) pools[rank] = (f, max);
        }
        var granted = new Dictionary<int, int>();
        var history = c.Template.GetList("LvlStatList");
        foreach (var entry in history)
            foreach (var f in entry.GetList("FeatList"))
                granted.TryAdd((int)f.GetInt("Feat"), (int)entry.GetInt("LvlStatClass"));
        return pools.Select(p =>
        {
            int strref = feat.GetInt(p.Key, "FEAT", -1);
            return new
            {
                key = "feat:" + p.Key,
                feat = p.Key,
                name = strref >= 0 ? w.Resources.TlkString(unchecked((uint)strref)) : "",
                icon = feat.Get(p.Key, "ICON").ToLowerInvariant(),
                left = Math.Min(p.Value.Max, CreatureRules.RemainingFeatUses(w, c, p.Value.Feat)),
                max = p.Value.Max,
                per = ForkClassCounts.Weekly(w, c, p.Key) ? "week" : "day",
                @class = granted.GetValueOrDefault(p.Key, -1),
            };
        }).Where(r => r.name.Length > 0).OrderBy(r => r.name).Cast<object>().ToArray();
    }
}
