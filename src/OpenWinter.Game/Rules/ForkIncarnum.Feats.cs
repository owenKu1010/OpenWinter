using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The feats of Magic of Incarnum that bear on the core rules (the book's chapter 3). fork_inc_feat.2da, a row each: Label,
/// Feat (the feats.2da row), Kind, Arg, Items, Type, Flat, Per. Kind: ESSENTIA (an essentia for the feat, 2 for a meldshaper),
/// CONTAINER (an incarnum feat: 1 essentia, and the essentia invested in it, named F&lt;feat&gt;; its Items/Type/Flat/Per
/// are a bonus kept like a soulmeld's, Per for each essentia in it), OPEN (Arg: a chakra it opens to link; Items/Type/Flat a
/// small bonus), DOUBLE (Arg: a chakra two soulmelds may sit at), SPLIT (Arg: a chakra a linked soulmeld leaves its item
/// place working), EXPANDED (one soulmeld holds 1 more essentia, up to the Constitution modifier), IMPROVED (the other
/// receptacles hold 1 more), ACOLYTE (soulmelds of the evil descriptor, whatever the alignment), HEART (hit points as
/// many as the pool) and FORTIFIED (2 hit points for each container feat). A12: a CONTAINER row's Arg TEMPHP:&lt;n&gt; gives n temporary
/// hit points for each essentia when it is invested, lost or not they last to the next rest (Azure Toughness); RESIST (+2 on the saves
/// against what soulmelds do, while the creature has no essentia pool: Incarnum Resistance); UNDEAD (an undead creature counts its
/// Wisdom for the number of soulmelds and for the DCs that use Constitution: Undead Meldshaper). An incarnum feat takes its essentia
/// once a day (<see cref="FeatLockPrefix"/>; a rest frees it).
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

    public const string TempHpTag = "OW_INC_TEMPHP";

    /// <summary>What the Arg cell says after "NAME:": its parts are split by ';' (request 630).</summary>
    static string? ArgValue(string arg, string name) =>
        arg.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault(p => p.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase)) is { } part ? part[(name.Length + 1)..] : null;

    /// <summary>Request 630: the feats an incarnum feat counts as for prerequisites (Arg "AS:row": Azure Toughness as Toughness).</summary>
    public static IEnumerable<int> CountsAsFeats(World w, Creature c)
    {
        foreach (var f in OwnedFeats(w, c))
            if (ArgValue(f.Arg, "AS") is { } row && int.TryParse(row, out int feat)) yield return feat;
    }

    /// <summary>The chakra can be linked by some class of the creature, or a feat opened it.</summary>
    static bool CanLink(World w, Creature c, Chakra k) =>
        (FeatChakras(w, c, "OPEN") & k) != 0 || ClassesOf(w, c).Any(cls => (LinkableChakras(w, c, cls) & k) != 0);

    /// <summary>An incarnum feat took its essentia: what that does at once (Azure Toughness's temporary hit points).</summary>
    static void FeatInvested(World w, Creature c, string container, int essentia)
    {
        var t = w.Resources.TwoDA(FeatTable);
        foreach (var f in OwnedFeats(w, c))
        {
            if (ContainerOf(f.Feat) != container || ArgValue(f.Arg, "TEMPHP") is not { } amount || !int.TryParse(amount, out int per)) continue;
            string tag = TempHpTag + f.Feat;
            var system = w.System<EffectSystem>();
            system.RemoveWhere(c, e => e.Tag == tag, includeHidden: true);
            if (essentia <= 0) continue;
            var k = Scripting.EffectConstants.Of(w);
            var e = new Effect { Type = k["EFFECT_TYPE_TEMPORARY_HITPOINTS"], SubType = k.Extraordinary, Creator = c.Id, Tag = tag };
            e.Ints[0] = per * essentia;
            system.Apply(e, k.Permanent, c, 0);
        }
    }

    /// <summary>Receptacles a class feature gives (RECEPTACLE): invested like a soulmeld, no essentia of their own, not locked for the day.</summary>
    static bool IsReceptacle(World w, Creature c, string container) => OwnedFeats(w, c).Any(f => f.Kind == "RECEPTACLE" && ContainerOf(f.Feat) == container);

    /// <summary>Incarnum Resistance: +2 on saves against soulmelds while the creature has no essentia pool.</summary>
    public static int ResistanceToMelds(World w, Creature c) => Owned(w, c, "RESIST") > 0 && EssentiaPool(w, c) <= 0 ? 2 : 0;

    /// <summary>Undead Meldshaper: the ability an undead creature counts in place of Constitution.</summary>
    static int ConstitutionFor(World w, Creature c) =>
        c.Race == Combat.CombatK.RaceUndead && Owned(w, c, "UNDEAD") > 0 ? NwRules.AbilityWis : NwRules.AbilityCon;

    public static Chakra SplitChakras(World w, Creature c) => FeatChakras(w, c, "SPLIT");

    /// <summary>The incarnum feats the creature has, as receptacles: the name they are invested by, the feat's name (a text key) and its capacity.</summary>
    public static List<(string Container, string Name, int Capacity)> FeatContainers(World w, Creature c)
    {
        var t = w.Resources.TwoDA(FeatTable);
        var list = OwnedFeats(w, c).Where(f => f.Kind is "CONTAINER" or "RECEPTACLE")
            .Select(f => (ContainerOf(f.Feat), t.Get(f.Row, "Name") is { Length: > 0 } n and not "****" ? n : t.Get(f.Row, "Label"), OtherCapacity(w, c)))
            .DistinctBy(x => x.Item1).ToList();   // a feat with several rows (616) is one receptacle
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
        return hp + MeldHitPoints(w, c);
    }

    /// <summary>The bonuses the feats give: an opened chakra's small one, and an incarnum feat's for the essentia in it.</summary>
    static IEnumerable<Given> FeatBonuses(World w, Creature c)
    {
        var t = w.Resources.TwoDA(FeatTable);
        foreach (var f in OwnedFeats(w, c))
        {
            if (f.Kind is not ("OPEN" or "CONTAINER" or "RECEPTACLE" or "PERMELD")) continue;
            int invested = f.Kind is "CONTAINER" or "RECEPTACLE" ? Held(w, c, ContainerOf(f.Feat)) : 0;
            // Request 630: "IF:chakra:item:flat" — a plain item more while essentia is in it, for one who could link that chakra.
            if (invested > 0)
                foreach (var part in f.Arg.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    if (part.Split(':') is { Length: 4 } p && p[0].Equals("IF", StringComparison.OrdinalIgnoreCase) && Enum.TryParse<Chakra>(p[1], true, out var k)
                        && int.TryParse(p[3], out int flat) && flat != 0 && CanLink(w, c, k) && SkillItem(w, p[2]) is { } also)
                        yield return new Given($"{BonusSource}F{f.Feat}r{f.Row}/IF{p[1]}/{p[2]}", also, "untyped", flat);
            string cond = t.Get(f.Row, "Cond") is { Length: > 0 } text and not "****" ? text : "";
            int value = t.GetInt(f.Row, "Flat") + t.GetInt(f.Row, "Per") * (f.Kind == "PERMELD" ? ShapedMelds(c).Count : invested);
            if (value == 0) continue;
            int n = 0;
            foreach (var name in Items(t.Get(f.Row, "Items")))
                if (SkillItem(w, name) is { } item) yield return new Given($"{BonusSource}F{f.Feat}r{f.Row}/{n++}", item, t.Get(f.Row, "Type"), value, cond);
        }
    }
}
