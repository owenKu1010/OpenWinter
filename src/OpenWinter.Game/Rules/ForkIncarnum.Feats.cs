using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The feats of Magic of Incarnum that bear on the core rules (the book's chapter 3). fork_inc_feat.2da, a row each: Label,
/// Feat (the feats.2da row), Kind, Arg, Items, Type, Flat, Per. Kind: ESSENTIA (an essentia for the feat, 2 for a meldshaper),
/// CONTAINER (an incarnum feat: 1 essentia, and the essentia invested in it, named F&lt;feat&gt;; its Items/Type/Flat/Per
/// are a bonus kept like a soulmeld's, Per for each essentia in it), OPEN (Arg: a chakra it opens to link; Items/Type/Flat a
/// small bonus), DOUBLE (Arg: a chakra two soulmelds may sit at), SPLIT (Arg: a chakra a linked soulmeld leaves its item
/// place working), EXPANDED (one soulmeld holds 1 more essentia, up to the Constitution modifier), IMPROVED (the other
/// receptacles hold 1 more), ACOLYTE (soulmelds of the evil descriptor, whatever the alignment), HEART (hit points as
/// many as the pool) and FORTIFIED (2 hit points for each container feat).
/// </summary>
public static partial class ForkIncarnum
{
    public const string FeatTable = "fork_inc_feat";
    /// <summary>The name of the receptacle an incarnum feat is (see <see cref="Others"/>).</summary>
    public static string ContainerOf(int feat) => "F" + feat;

    readonly record struct FeatRow(int Row, int Feat, string Kind, string Arg);

    static IEnumerable<FeatRow> OwnedFeats(World w, Creature c)
    {
        if (!Enabled(w)) yield break;
        var t = w.Resources.TwoDA(FeatTable);
        for (int row = 0; row < t.RowCount; row++)
        {
            int feat = t.GetInt(row, "Feat", -1);
            if (feat >= 0 && CreatureRules.HasFeat(w, c, feat, ignoreUses: true))
                yield return new FeatRow(row, feat, t.Get(row, "Kind").ToUpperInvariant(), t.Get(row, "Arg"));
        }
    }

    static Chakra FeatChakras(World w, Creature c, string kind)
    {
        var r = Chakra.None;
        foreach (var f in OwnedFeats(w, c))
            if (f.Kind == kind && Enum.TryParse<Chakra>(f.Arg, true, out var k)) r |= k;
        return r;
    }

    static int Owned(World w, Creature c, string kind) => OwnedFeats(w, c).Count(f => f.Kind == kind);

    /// <summary>The essentia the feats give: one each for the incarnum feats, and Bonus Essentia's one or two.</summary>
    static int FeatEssentia(World w, Creature c)
    {
        int n = Owned(w, c, "CONTAINER");
        int bonus = Owned(w, c, "ESSENTIA");
        return n + bonus * (ClassesOf(w, c).Any() ? 2 : 1);
    }

    /// <summary>What the feats add to the soulmeld at this place of the shaped list: Expanded Soulmeld Capacity, for the first soulmelds.</summary>
    static int ExpandedAt(World w, Creature c, int index, int capacity)
    {
        int mod = CreatureRules.AbilityModifier(w, c, NwRules.AbilityCon);
        return index < Owned(w, c, "EXPANDED") && capacity < mod ? 1 : 0;
    }

    public static Chakra SplitChakras(World w, Creature c) => FeatChakras(w, c, "SPLIT");

    /// <summary>The incarnum feats the creature has, as receptacles: the name they are invested by, the feat's name (a text key) and its capacity.</summary>
    public static List<(string Container, string Name, int Capacity)> FeatContainers(World w, Creature c)
    {
        var t = w.Resources.TwoDA(FeatTable);
        var list = OwnedFeats(w, c).Where(f => f.Kind == "CONTAINER")
            .Select(f => (ContainerOf(f.Feat), t.Get(f.Row, "Name") is { Length: > 0 } n and not "****" ? n : t.Get(f.Row, "Label"), OtherCapacity(w, c))).ToList();
        // The soulborn cleric's soul touch weapon is a receptacle while it is raised (request 428): no fork_inc_feat row, so the panel lists it here.
        if (ForkSoulborn.TouchOn(w, c)) list.Add((ForkSoulborn.TouchReceptacle, "Soultouched Weapon", OtherCapacity(w, c)));
        return list;
    }

    /// <summary>The hit points the feats give (Heart of Incarnum, Incarnum-Fortified Body).</summary>
    public static int FeatHitPoints(World w, Creature c)
    {
        if (!Enabled(w)) return 0;
        int hp = 0;
        foreach (var f in OwnedFeats(w, c))
        {
            if (f.Kind == "HEART") hp += Pool(w, c);
        }
        if (Owned(w, c, "FORTIFIED") > 0) hp += 2 * Owned(w, c, "CONTAINER");
        return hp;
    }

    /// <summary>The bonuses the feats give: an opened chakra's small one, and an incarnum feat's for the essentia in it.</summary>
    static IEnumerable<Given> FeatBonuses(World w, Creature c)
    {
        var t = w.Resources.TwoDA(FeatTable);
        var others = Others(c);
        foreach (var f in OwnedFeats(w, c))
        {
            if (f.Kind is not ("OPEN" or "CONTAINER")) continue;
            int value = t.GetInt(f.Row, "Flat") + t.GetInt(f.Row, "Per") * (f.Kind == "CONTAINER" ? others.GetValueOrDefault(ContainerOf(f.Feat)) : 0);
            if (value == 0) continue;
            int n = 0;
            foreach (var name in t.Get(f.Row, "Items").Split('|', StringSplitOptions.RemoveEmptyEntries))
                if (SkillItem(w, name) is { } item) yield return new Given($"{BonusSource}F{f.Feat}/{n++}", item, t.Get(f.Row, "Type"), value);
        }
    }
}
