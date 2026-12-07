using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The native shadow magic's bonus feats (A16; ToM p.111): from 2nd level a shadowcaster has one for every two paths begun (a
/// mystery of it known; fundamentals don't count), picked from the path feats (Path Focus, Favored Mystery …). PRC8 gave one per
/// completed path instead. The feats taken are kept where PRC8 keeps them (persistent PathBonus1–6), so its own count still
/// reads them; the feat itself goes on the character.
/// </summary>
public static class ForkShadowPaths
{
    public const string BonusLocal = "PathBonus";
    public const int MaxBonus = 6;
    /// <summary>feat.2da rows of the path feats PRC8's shd_pathconv offered (Path Focus, Favored Mystery …).</summary>
    public static readonly (int From, int To)[] FeatRanges = [(23673, 23792), (23851, 23868)];

    /// <summary>The paths begun: the paths of the known mysteries (level 1 and up) in fork_mystery.</summary>
    public static int PathsBegun(World w, Creature c)
    {
        int cls = ForkShadowcasting.Shadowcaster;
        var known = PrcKnownLearning.Known(w, c, cls).Select(k => PrcKnownLearning.RealSpell(w, cls, k.Spell)).ToHashSet();
        var t = w.Resources.TwoDA(ForkShadowcasting.MysteryTable);
        var paths = new HashSet<string>(StringComparer.Ordinal);
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Level", 0) > 0 && known.Contains(t.GetInt(r, "Spell", -1))) paths.Add(t.Get(r, "Path"));
        return paths.Count;
    }

    public static int Taken(World w, Creature c)
    {
        int had = 0;
        for (int i = 1; i <= MaxBonus; i++) if (PrcPsionics.Read(w, c, BonusLocal + i) > 0) had++;
        return had;
    }

    /// <summary>Bonus feats still owed by the book (0 while PRC8's version is played or for no shadowcaster).</summary>
    public static int Owed(World w, Creature c)
    {
        if (!ForkShadowcasting.On(w)) return 0;
        int level = PrcKnownLearning.Level(w, c, ForkShadowcasting.Shadowcaster);
        if (level <= 0) return 0;
        return Math.Clamp(ForkShadowcasting.BonusFeats(level, PathsBegun(w, c)) - Taken(w, c), 0, MaxBonus);
    }

    /// <summary>The path feats this character may take now: in the ranges, named, its first prerequisite had, not had yet.</summary>
    public static List<int> Choices(World w, Creature c)
    {
        var feats = w.Resources.TwoDA("feat");
        var list = new List<int>();
        foreach (var (from, to) in FeatRanges)
            for (int f = from; f <= to && f < feats.RowCount; f++)
            {
                if (feats.GetInt(f, "FEAT", 0) <= 0 || c.Feats.Contains(f)) continue;
                int pre = feats.GetInt(f, "PREREQFEAT1", -1);
                if (pre > 0 && !c.Feats.Contains(pre)) continue;
                list.Add(f);
            }
        return list;
    }

    /// <summary>Takes one owed bonus feat (request shadow-path-feat); false when none is owed or the feat isn't one of the choices.</summary>
    public static bool Take(World w, Creature c, int feat)
    {
        if (Owed(w, c) <= 0 || !Choices(w, c).Contains(feat)) return false;
        for (int i = 1; i <= MaxBonus; i++)
        {
            if (PrcPsionics.Read(w, c, BonusLocal + i) > 0) continue;
            PrcPsionics.Write(w, c, BonusLocal + i, feat);
            if (!c.Feats.Contains(feat)) c.Feats.Add(feat);
            return true;
        }
        return false;
    }

    /// <summary>Offers an owed feat in the common choice window (until C's level-up step takes over); true when asked.</summary>
    public static bool Offer(World w, Creature c)
    {
        if (!c.IsPC || Owed(w, c) <= 0) return false;
        var choices = Choices(w, c);
        if (choices.Count == 0) return false;
        var feats = w.Resources.TwoDA("feat");
        var names = choices.Select(f => w.Resources.TlkString(unchecked((uint)feats.GetInt(f, "FEAT", 0)))).ToList();
        return ForkPrompt.Choose(w, c, "Choose a shadowcaster bonus feat.", names, i =>
        {
            if (i >= 0 && i < choices.Count && Take(w, c, choices[i])) Offer(w, c);
        });
    }
}
