using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The class abilities of the three meldshaping classes that are not soulmelds themselves. fork_inc_ability.2da, a row each:
/// Class, Level (from this level), Kind, Value, Align (DEFENSE only: the descriptors the shaper must have, LG CG LE CE),
/// Items, Type, Flat. Kind: RAPID (an incarnate's Rapid Meldshaping, Value uses a day), REBIND (a totemist's Rebind Totem
/// Soulmeld, Value uses a day) and DEFENSE (a soulborn's Incarnum Defense: the Items are given as <see cref="BonusTable"/>'s
/// are). The rows of one Kind and Class: the last whose Level the class level has reached counts.
/// </summary>
public static partial class ForkIncarnum
{
    public const string AbilityTable = "fork_inc_ability";
    public const string LocalRapid = "OW_INC_RAPID", LocalRebind = "OW_INC_REBIND";

    public enum AbilityError { None, Off, NoUses, NoSoulmeld, Wrong, Alignment, Duplicate, BadChakra, Occupied, LinkCount, NoAction, DeadMagic }

    static int Ability(World w, Creature c, int cls, string kind)
    {
        int level = CreatureRules.ClassLevel(c, cls), best = -1, value = 0;
        var t = w.Resources.TwoDA(AbilityTable);
        for (int row = 0; row < t.RowCount; row++)
        {
            int at = t.GetInt(row, "Level", 0);
            if (t.GetInt(row, "Class", -1) == cls && string.Equals(t.Get(row, "Kind"), kind, StringComparison.OrdinalIgnoreCase) && at <= level && at > best && FeatFits(w, c, t, row))
                (best, value) = (at, t.GetInt(row, "Value", 0));
        }
        return value;
    }

    /// <summary>A row's optional Feat column (a substitution level's feat, request 616): the row counts only for a creature with that feat.</summary>
    static bool FeatFits(World w, Creature c, OpenWinter.Aurora.Formats.TwoDA t, int row) => t.GetInt(row, "Feat", -1) is var f && (f < 0 || CreatureRules.HasFeat(w, c, f, ignoreUses: true));

    static int Total(World w, Creature c, string kind) => ClassesOf(w, c).Sum(k => Ability(w, c, k, kind));

    /// <summary>Whether the creature has Detect Opposition (an incarnate's).</summary>
    public static bool CanDetect(World w, Creature c) => Total(w, c, "DETECT") > 0;
    public static int RapidUses(World w, Creature c) => Total(w, c, "RAPID");
    public static int RebindUses(World w, Creature c) => Total(w, c, "REBIND");
    public static int RapidLeft(World w, Creature c) => Math.Max(0, RapidUses(w, c) - c.Locals.Ints.GetValueOrDefault(LocalRapid));
    public static int RebindLeft(World w, Creature c) => Math.Max(0, RebindUses(w, c) - c.Locals.Ints.GetValueOrDefault(LocalRebind));

    /// <summary>A rest has finished: the daily abilities are back (<see cref="Rested"/> calls it).</summary>
    static void AbilitiesRested(Creature c)
    {
        c.Locals.Ints.Remove(LocalRapid);
        c.Locals.Ints.Remove(LocalRebind);
        ActivatedRested(c);
    }

    /// <summary>
    /// Rapid Meldshaping: unmeld the soulmeld at <paramref name="index"/> of <see cref="ShapedMelds"/> and shape another at once,
    /// at a chakra of its own with no link (a full-round action). The essentia stays in the place, as far as it holds.
    /// </summary>
    public static AbilityError Rapid(World w, Creature c, int index, int newMeld, Chakra chakra)
    {
        if (!Enabled(w)) return AbilityError.Off;
        var have = ShapedMelds(c);
        if (index < 0 || index >= have.Count) return AbilityError.NoSoulmeld;
        if (RapidLeft(w, c) <= 0 || Ability(w, c, have[index].Class, "RAPID") <= 0) return AbilityError.NoUses;
        if (InDeadMagic(w, c)) return AbilityError.DeadMagic;
        var old = have[index];
        if (MeldOf(w, newMeld) is not { } m || !m.Classes.Contains(old.Class)) return AbilityError.Wrong;
        if (!MayShape(w, c, old.Class, m)) return AbilityError.Alignment;
        if (have.Any(h => h.Meld == newMeld)) return AbilityError.Duplicate;
        if (Count(chakra) != 1 || (chakra & Chakra.Totem) != 0 || (m.Chakras & chakra) == 0) return AbilityError.BadChakra;
        Chakra doubled = (Chakra)c.Locals.Ints.GetValueOrDefault(LocalDouble) | FeatChakras(w, c, "DOUBLE");
        int seats = have.Where((h, i) => i != index && h.Chakra == chakra).Count();
        if (seats >= ((doubled & chakra) != 0 ? 2 : 1)) return AbilityError.Occupied;
        if (!TurnEconomy.Spend(w, c, TurnEconomy.FullRound)) return AbilityError.NoAction;
        var now = new Shaped(newMeld, old.Class, chakra, Chakra.None, 0);
        // Expanded Soulmeld Capacity stays with the place: the soulmeld swapped in takes it from the one swapped out.
        if (c.Locals.Ints.Remove(LocalExpandedPrefix + old.Meld)) c.Locals.Ints[LocalExpandedPrefix + newMeld] = 1;
        have[index] = now;
        now = now with { Essentia = Math.Min(old.Essentia, CapacityIn(w, c, now, have)) };
        have[index] = now;
        Store(c, have);
        c.Locals.Ints[LocalRapid] = c.Locals.Ints.GetValueOrDefault(LocalRapid) + 1;
        w.System<ForkIncarnumLinks>().Reconcile(c);
        w.MarkChanged(c);
        return AbilityError.None;
    }

    /// <summary>
    /// Rebind Totem Soulmeld: take the link to the totem chakra off the soulmeld at <paramref name="from"/> and put it on the one at
    /// <paramref name="to"/> (a full-round action). The soulmeld that takes it must be one that can be linked to the totem chakra, and
    /// keeps only that link unless the class lets it hold two.
    /// </summary>
    public static AbilityError Rebind(World w, Creature c, int from, int to)
    {
        if (!Enabled(w)) return AbilityError.Off;
        var have = ShapedMelds(c);
        if (from < 0 || to < 0 || from >= have.Count || to >= have.Count || from == to) return AbilityError.NoSoulmeld;
        if ((have[from].Links & Chakra.Totem) == 0) return AbilityError.NoSoulmeld;
        if (RebindLeft(w, c) <= 0 || Ability(w, c, have[to].Class, "REBIND") <= 0) return AbilityError.NoUses;
        if (InDeadMagic(w, c)) return AbilityError.DeadMagic;
        if (MeldOf(w, have[to].Meld) is not { } m || !w.Resources.TwoDA(MeldTable).GetInt(m.Row, "Totem", 0).Equals(1)) return AbilityError.Wrong;
        if (!TurnEconomy.Spend(w, c, TurnEconomy.FullRound)) return AbilityError.NoAction;
        have[from] = have[from] with { Links = have[from].Links & ~Chakra.Totem, Essentia = Math.Min(have[from].Essentia, Capacity(w, c, have[from].Class)) };
        // The soulmeld that takes the link: the totem link only, or with its own chakra's where the class allows the two.
        var keep = Cell(w, c, have[to].Class, "Dual") != 0 ? have[to].Links : Chakra.None;
        have[to] = have[to] with { Links = keep | Chakra.Totem };
        Store(c, have);
        c.Locals.Ints[LocalRebind] = c.Locals.Ints.GetValueOrDefault(LocalRebind) + 1;
        w.System<ForkIncarnumLinks>().Reconcile(c);
        w.MarkChanged(c);
        return AbilityError.None;
    }

    static string AlignLetters(Creature c)
    {
        var d = AlignmentOf(c);
        return (d.HasFlag(Descriptor.Lawful) ? "L" : d.HasFlag(Descriptor.Chaotic) ? "C" : "") + (d.HasFlag(Descriptor.Good) ? "G" : d.HasFlag(Descriptor.Evil) ? "E" : "");
    }

    /// <summary>
    /// What a class gives its levels: rows of kind DEFENSE (Incarnum Defense, for the alignment in Align) and PASSIVE (always: Totem's
    /// Protection, True Incarnation) as bonuses. The item "CountsAs:Mine" is the incarnate's one alignment part (True Incarnation).
    /// </summary>
    static IEnumerable<Given> AbilityBonuses(World w, Creature c)
    {
        var t = w.Resources.TwoDA(AbilityTable);
        string align = AlignLetters(c);
        for (int row = 0; row < t.RowCount; row++)
        {
            string kind = t.Get(row, "Kind");
            bool defense = string.Equals(kind, "DEFENSE", StringComparison.OrdinalIgnoreCase);
            if (!defense && !string.Equals(kind, "PASSIVE", StringComparison.OrdinalIgnoreCase)) continue;
            int cls = t.GetInt(row, "Class", -1);
            if (CreatureRules.ClassLevel(c, cls) < t.GetInt(row, "Level", 0) || BookOf(w, cls) == null || !FeatFits(w, c, t, row)) continue;
            string want = t.Get(row, "Align");
            if (defense && want != align && !(want.Length == 1 && align.Contains(want))) continue;
            int n = 0;
            foreach (var raw in Items(t.Get(row, "Items")))
            {
                string name = raw.Equals(CountsAsPrefix + "Mine", StringComparison.OrdinalIgnoreCase)
                    ? RadiancePart(c) switch { "G" => "CountsAs:Good", "E" => "CountsAs:Evil", "L" => "CountsAs:Lawful", "C" => "CountsAs:Chaotic", _ => "" } : raw;
                if (name.Length > 0 && SkillItem(w, name) is { } item) yield return new Given($"{BonusSource}A{row}/{n++}", item, t.Get(row, "Type"), t.GetInt(row, "Flat", 1));
            }
        }
    }

    /// <summary>
    /// Detect Opposition (an incarnate's, at will; fork_inc_ability Kind DETECT): the creatures within 60 feet in front (a quarter
    /// circle) whose alignment has the part opposed to the incarnate's, with the strength of their aura as detect evil reads it
    /// (an incarnate's or soulborn's aura counts its class level as a cleric's). Told to the creature by message.
    /// </summary>
    public static AbilityError DetectOpposition(World w, Creature c, out List<(Creature Who, string Aura)> found)
    {
        found = [];
        if (!Enabled(w)) return AbilityError.Off;
        if (Total(w, c, "DETECT") <= 0) return AbilityError.NoUses;
        if (InDeadMagic(w, c)) return AbilityError.DeadMagic;
        Descriptor seek = RadiancePart(c) switch { "G" => Descriptor.Evil, "E" => Descriptor.Good, "L" => Descriptor.Chaotic, "C" => Descriptor.Lawful, _ => Descriptor.None };
        if (seek == Descriptor.None) return AbilityError.Alignment;
        const float Metres = 60 * 0.3048f;
        var ahead = new System.Numerics.Vector2(MathF.Cos(c.Facing), MathF.Sin(c.Facing));
        foreach (var o in w.AllObjects)
        {
            if (o is not Creature t || t == c || t.IsDestroyed || HitPoints.IsDead(t) || t.Area != c.Area) continue;
            var d = new System.Numerics.Vector2(t.Position.X - c.Position.X, t.Position.Y - c.Position.Y);
            if (d.Length() > Metres || d.Length() > 0.01f && System.Numerics.Vector2.Dot(System.Numerics.Vector2.Normalize(d), ahead) < MathF.Cos(MathF.PI / 4)) continue;
            if (!AlignmentOf(t).HasFlag(seek)) continue;
            found.Add((t, AuraOf(w, t)));
        }
        string what = seek switch { Descriptor.Evil => "邪恶", Descriptor.Good => "善良", Descriptor.Chaotic => "混乱", _ => "守序" };
        w.Output?.SendMessage(c, found.Count == 0 ? $"侦测对立：前方 60 尺内没有{what}灵光。"
            : $"侦测对立：前方 60 尺内有 {found.Count} 个{what}灵光：" + string.Join("、", found.Take(8).Select(f => $"{f.Who.DisplayName(w.Resources.Talk)}（{f.Aura}）")) + (found.Count > 8 ? "……" : ""));
        return AbilityError.None;
    }

    /// <summary>The strength of a creature's alignment aura (detect evil's table): by Hit Dice, undead and outsiders stronger; a cleric's, an incarnate's or a soulborn's by that class level.</summary>
    static string AuraOf(World w, Creature t)
    {
        int hd = ForkMonsterClass.HitDice(w, t);
        int priest = Math.Max(CreatureRules.ClassLevel(t, NwRules.ClassCleric), ClassesOf(w, t).Where(k => Ability(w, t, k, "AURA") > 0).Select(k => CreatureRules.ClassLevel(t, k)).DefaultIfEmpty(0).Max());
        int step(int x, int a, int b, int d) => x >= d ? 3 : x >= b ? 2 : x >= a ? 1 : 0;
        int s = Math.Max(priest > 0 ? step(priest, 2, 5, 11) : 0, t.Race switch
        {
            Combat.CombatK.RaceUndead => step(hd, 3, 9, 21),
            20 => step(hd, 2, 5, 11),   // outsider
            _ => step(hd, 11, 26, 51),
        });
        return s switch { 0 => "微弱", 1 => "中等", 2 => "强烈", _ => "压倒性" };
    }
}
