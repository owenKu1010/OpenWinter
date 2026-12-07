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

    /// <summary>The essentia the feats give: one each for the incarnum feats, Bonus Essentia's one or two, and Psycarnum Crystal's one.</summary>
    static int FeatEssentia(World w, Creature c)
    {
        int n = Owned(w, c, "CONTAINER");
        int bonus = Owned(w, c, "ESSENTIA");
        return n + bonus * (ClassesOf(w, c).Any() ? 2 : 1) + (CrystalNear(w, c) ? 1 : 0);
    }

    /// <summary>
    /// Psycarnum Crystal (Kind CRYSTAL): one essentia more while the creature's psicrystal is alive, in its area and within reach (5 feet).
    /// When the psicrystal moves away, what is invested past the pool is trimmed (ForkIncarnumLinks.Reconcile).
    /// </summary>
    public static bool CrystalNear(World w, Creature c) =>
        Owned(w, c, "CRYSTAL") > 0 && ForkPsicrystal.Of(w, c) is { } crystal && crystal.Area != null && crystal.Area == c.Area
        && System.Numerics.Vector3.Distance(crystal.Position, c.Position) <= ForkCompanion.Touch;

    /// <summary>
    /// What Expanded Soulmeld Capacity adds to a soulmeld of the list (+1, up to the Constitution modifier): on the soulmelds chosen at
    /// the shaping (<see cref="LocalExpandedPrefix"/>), as many as the feat is owned; none chosen, on the first ones.
    /// </summary>
    static int ExpandedOn(World w, Creature c, Shaped m, IReadOnlyList<Shaped> list, int capacity)
    {
        int owned = Owned(w, c, "EXPANDED");
        if (owned <= 0 || capacity >= CreatureRules.AbilityModifier(w, c, NwRules.AbilityCon)) return 0;
        var chosen = list.Where(s => c.Locals.Ints.GetValueOrDefault(LocalExpandedPrefix + s.Meld) != 0).Select(s => s.Meld).Take(owned).ToList();
        if (chosen.Count > 0) return chosen.Contains(m.Meld) ? 1 : 0;
        int index = list.Select(s => s.Meld).ToList().IndexOf(m.Meld);
        return index >= 0 && index < owned ? 1 : 0;
    }

    /// <summary>Whether Expanded Soulmeld Capacity is on this shaped soulmeld now.</summary>
    public static bool IsExpanded(World w, Creature c, Shaped m)
    {
        var list = ShapedMelds(c);
        int n = Capacity(w, c, m.Class, (m.Links & Chakra.Totem) != 0);
        return ExpandedOn(w, c, m, list, n) > 0;
    }

    /// <summary>How many soulmelds Expanded Soulmeld Capacity can be put on (the times the feat is owned).</summary>
    public static int ExpandedCount(World w, Creature c) => Owned(w, c, "EXPANDED");

    // ------------------------------------------------------------------ Shape Soulmeld (A12)

    /// <summary>
    /// Shape Soulmeld (SHAPE): the feat lets the creature shape one soulmeld of any class's list, chosen once for good, at a meldshaper
    /// level of half its character level, its DCs from Constitution. Each such feat is a place of its own to shape for, numbered
    /// <see cref="FeatClassBase"/> plus the feat (where a class number goes: the request, the shaped list). Arg, ';' between, all optional:
    /// Meld:&lt;Label&gt; (the feat gives that soulmeld, no choice), List:&lt;class&gt; (the choice is from that class's list only),
    /// Level:&lt;class&gt; (the meldshaper level is half that class's level, not the character's), Ability:&lt;STR..CHA&gt; (the DCs' ability).
    /// A class is its number or its Label in classes.2da. The choice is kept in <see cref="LocalShapeChoice"/>&lt;feat&gt; as the row plus one
    /// (<see cref="ChooseShapeMeld"/>). The skarn monk's 10th level soulmeld is one: List:soulborn, Level:monk, Ability:WIS.
    /// </summary>
    public const int FeatClassBase = 1_000_000;
    public const string LocalShapeChoice = "OW_INC_SM";

    public static bool IsFeatClass(int cls) => cls >= FeatClassBase;
    public static int FeatClassOf(int feat) => FeatClassBase + feat;

    readonly record struct ShapeArgs(int Meld, int List, int LevelClass, int Ability);

    static ShapeArgs? ShapeArgsOf(World w, Creature c, int cls)
    {
        if (!IsFeatClass(cls)) return null;
        int feat = cls - FeatClassBase;
        foreach (var f in OwnedFeats(w, c))
        {
            if (f.Kind != "SHAPE" || f.Feat != feat) continue;
            int meld = -2, list = -1, level = -1, ability = ConstitutionFor(w, c);
            foreach (var part in f.Arg.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                int colon = part.IndexOf(':');
                if (colon <= 0) continue;
                string key = part[..colon], value = part[(colon + 1)..];
                int ClassArg() => int.TryParse(value, out int n) ? n : ClassNumber(w, value);
                switch (key.ToUpperInvariant())
                {
                    case "MELD": meld = w.Resources.TwoDA(MeldTable).Find("Label", value); break;
                    case "LIST": list = ClassArg(); break;
                    case "LEVEL": level = ClassArg(); break;
                    case "ABILITY": ability = NwRules.AbilityFromLabel(value) is >= 0 and var a ? a : ability; break;
                }
            }
            return new ShapeArgs(meld, list, level, ability);
        }
        return null;
    }

    /// <summary>The Shape Soulmeld places the creature has (one a feat), chosen or not.</summary>
    public static IEnumerable<int> FeatClasses(World w, Creature c) =>
        OwnedFeats(w, c).Where(f => f.Kind == "SHAPE").Select(f => FeatClassOf(f.Feat)).Distinct();

    /// <summary>The soulmeld a Shape Soulmeld place shapes: the row the feat names or the player chose; -1 none (not owned, not chosen yet).</summary>
    public static int ShapeFeatMeld(World w, Creature c, int cls)
    {
        if (ShapeArgsOf(w, c, cls) is not { } a) return -1;
        if (a.Meld != -2) return a.Meld;
        return c.Locals.Ints.GetValueOrDefault(LocalShapeChoice + (cls - FeatClassBase)) - 1;
    }

    /// <summary>A Shape Soulmeld place's meldshaper level before negative levels: half the character's level, or half the class's its Arg names.</summary>
    static int ShapeFeatLevel(World w, Creature c, int cls) =>
        ShapeArgsOf(w, c, cls) is { } a ? (a.LevelClass >= 0 ? CreatureRules.ClassLevel(c, a.LevelClass) : c.TotalLevel) / 2 : 0;

    /// <summary>The ability a Shape Soulmeld place's DCs use (Constitution, or what its Arg names).</summary>
    static int ShapeFeatAbility(World w, Creature c, int cls) => ShapeArgsOf(w, c, cls)?.Ability ?? ConstitutionFor(w, c);

    /// <summary>The Shape Soulmeld feats still waiting for their soulmeld to be chosen.</summary>
    public static IEnumerable<int> ShapeFeatsToChoose(World w, Creature c) =>
        FeatClasses(w, c).Where(k => ShapeArgsOf(w, c, k)?.Meld == -2 && ShapeFeatMeld(w, c, k) < 0).Select(k => k - FeatClassBase).ToList();

    /// <summary>Whether this soulmeld may be chosen for that Shape Soulmeld feat: on a class's list (the one its Arg names, if it does), not shaped by another.</summary>
    public static bool MayChooseForShape(World w, Creature c, int feat, int meld) =>
        ShapeArgsOf(w, c, FeatClassOf(feat)) is { } a && MeldOf(w, meld) is { } m && m.Classes.Length > 0 && (a.List < 0 || m.Classes.Contains(a.List))
        && !FeatClasses(w, c).Any(k => ShapeFeatMeld(w, c, k) == meld);       // each time the feat is taken, a new soulmeld

    /// <summary>Chooses Shape Soulmeld's soulmeld, once: false for a feat not owned or chosen already, or a soulmeld it may not take.</summary>
    public static bool ChooseShapeMeld(World w, Creature c, int feat, int meld)
    {
        if (!ShapeFeatsToChoose(w, c).Contains(feat) || !MayChooseForShape(w, c, feat, meld)) return false;
        c.Locals.Ints[LocalShapeChoice + feat] = meld + 1;
        w.MarkChanged(c);
        return true;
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
        list.AddRange(InvocationContainers(w, c));   // request 677
        if (SoulSpeedMost(c) is > 0 and var soul) list.Add((SoulSpeed, "Soul Speed", soul));   // request 719
        if (SoulDefenseMost(c) is > 0 and var guard) list.Add((SoulDefense, "Incarnum Defense", guard));   // request 780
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
