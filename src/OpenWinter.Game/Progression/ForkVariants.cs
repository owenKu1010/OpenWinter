using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Progression;

/// <summary>One feature of a class that a variant can take the place of (fork_vslot.2da).</summary>
public sealed record VariantSlot(int Class, string Slot, string Kind, IReadOnlyList<int> Feats, IReadOnlyList<int> Levels)
{
    /// <summary>The first class level the feature is gained at (1 when the table gives none).</summary>
    public int FirstLevel => Levels.Count > 0 ? Levels.Min() : 1;
}

/// <summary>A class variant or alternate class feature (fork_variant.2da).</summary>
public sealed record ClassVariant(string Label, string Name, IReadOnlyList<int> Classes, string Kind,
    IReadOnlyList<string> Replaces, IReadOnlyList<(int Feat, int Level)> Gives, IReadOnlyList<int> Races,
    IReadOnlyList<string> Excludes, string System, int Level = 0, int Hd = 0, int Bab = 0, int Fort = 0, int Ref = 0, int Will = 0,
    IReadOnlyList<string>? Align = null, int Max = 0, IReadOnlyList<int>? Domains = null, string BabProg = "",
    string SlotLoss = "", string KnownLoss = "", string UsesAdj = "", string Pick = "")
{
    /// <summary>A substitution level: it takes the place of one class level, which it is chosen at.</summary>
    public bool IsSubLevel => Kind == "SUBLEVEL";

    /// <summary>Request 604, specialist wizards: more specialist slots per spell level, more schools to give up, extra slots of any school at the highest level.</summary>
    public int SpecialistSlots { get; init; }
    public int ExtraOpposed { get; init; }
    public int TopSlots { get; init; }
    /// <summary>The specialty is not a school but spells with one of these descriptor or subschool bits (spells.2da / prc_spells.2da).</summary>
    public int SpecialtyDescriptor { get; init; }
    public int SpecialtySubschool { get; init; }
    public bool NoSpecialist { get; init; }
    public bool SunMoon { get; init; }
    public bool TransmuteMemory { get; init; }
}

/// <summary>
/// Class variants and alternate class features (a fork addition; Unearthed Arcana, the Complete series, Dungeonscape and the
/// like; request 2026-12-04 in G, the tabletop rules only). Every class's features are named slots (fork_vslot.2da: Class,
/// Slot, Kind FEAT/BONUSFEAT/CASTING/SKILL/HD/PROF/SCRIPT, Feats ";" feat rows, Levels ";" class levels it is gained at). A
/// variant (fork_variant.2da: Label, Name, Class ";", Kind VARIANT/ALT/SUBLEVEL/RACIAL, Replaces ";" slots, Gives "feat@level;…",
/// Races ";" racialtypes rows or ****, Excludes ";" labels, System ****/PSIONICS/INCARNUM…) takes the place of some slots and
/// gives others. Variants stack as long as the slots they replace don't overlap; two that replace the same slot, or one that
/// names the other in Excludes, can't be taken together. The choice is made before the first of the replaced slots is
/// reached (before the class level it is gained at), and is the creature's local string <see cref="Local"/> plus the class row
/// (labels, ";"). The whole thing is the system <see cref="Rules.ForkSystems.Variants"/>: off, or under the classic rules, a
/// class has just its standard features.
/// </summary>
public static class ForkVariants
{
    public const string SlotTable = "fork_vslot", VariantTable = "fork_variant";
    /// <summary>Creature local string: OW_VARIANT_ plus the class row; the variants taken, ";".</summary>
    public const string Local = "OW_VARIANT_";
    /// <summary>What <see cref="Choose"/> answers.</summary>
    public const int Done = 1, NoSuchVariant = -1, WrongClass = -2, WrongRace = -3, AlreadyHas = -4, Conflict = -5, TooLate = -6, Off = -7, WrongAlign = -8, TooMany = -9, WrongDomain = -10;

    static readonly char[] Sep = [';'];

    /// <summary>Internal: the legality replay sets it for a level taken before the creature's variants (or without them).</summary>
    internal const string OffLocal = "OW_VARIANT_OFF";
    /// <summary>Level history entry: taken with variants of the class.</summary>
    public const string MarkField = "OW_Variants";

    public static bool Active(World w, Creature c) => Active(w) && c.Locals.Ints.GetValueOrDefault(OffLocal) == 0;

    public static bool Active(World w) => Rules.ForkRaceGaps.Tabletop(w) && Rules.ForkSystems.On(w, Rules.ForkSystems.Variants);

    static List<int> Ints(string cell) => cell.Split(Sep, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(s => int.TryParse(s, out int v) ? v : -1).Where(v => v >= 0).ToList();

    static List<string> Words(string cell) => cell.Split(Sep, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Where(s => s != "****").ToList();

    /// <summary>The class's slots, in the table's order.</summary>
    public static List<VariantSlot> Slots(World w, int cls)
    {
        var t = w.Resources.TwoDA(SlotTable);
        var list = new List<VariantSlot>();
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Class", -1) == cls && t.Get(r, "Slot").Trim() is { Length: > 0 } slot)
                list.Add(new VariantSlot(cls, slot, t.Get(r, "Kind").Trim().ToUpperInvariant(), Ints(t.Get(r, "Feats")), Ints(t.Get(r, "Levels"))));
        return list;
    }

    /// <summary>Every variant of the table.</summary>
    public static List<ClassVariant> All(World w)
    {
        var t = w.Resources.TwoDA(VariantTable);
        var list = new List<ClassVariant>();
        for (int r = 0; r < t.RowCount; r++)
        {
            string label = t.Get(r, "Label").Trim();
            if (label.Length == 0) continue;
            var gives = new List<(int, int)>();
            foreach (var g in Words(t.Get(r, "Gives")))
            {
                var p = g.Split('@');
                if (int.TryParse(p[0], out int feat)) gives.Add((feat, p.Length > 1 && int.TryParse(p[1], out int lv) ? lv : 1));
            }
            list.Add(new ClassVariant(label, t.Get(r, "Name").Trim(), Ints(t.Get(r, "Class")), t.Get(r, "Kind").Trim().ToUpperInvariant(),
                Words(t.Get(r, "Replaces")), gives, Ints(t.Get(r, "Races")), Words(t.Get(r, "Excludes")), t.Get(r, "System").Trim().ToUpperInvariant(),
                t.GetInt(r, "Level", 0), t.GetInt(r, "Hd", 0), t.GetInt(r, "Bab", 0), t.GetInt(r, "Fort", 0), t.GetInt(r, "Ref", 0), t.GetInt(r, "Will", 0), Words(t.Get(r, "Align")), t.GetInt(r, "Max", 0), Ints(t.Get(r, "Domain")), t.Get(r, "BabProg").Trim().ToUpperInvariant(),
                CellOrEmpty(t.Get(r, "SlotLoss")), CellOrEmpty(t.Get(r, "KnownLoss")), CellOrEmpty(t.Get(r, "UsesAdj")), CellOrEmpty(t.Get(r, "Pick")))
            {
                SpecialistSlots = t.GetInt(r, "SpecialistSlots", 0), ExtraOpposed = t.GetInt(r, "ExtraOpposed", 0), TopSlots = t.GetInt(r, "TopSlots", 0),
                SpecialtyDescriptor = Rules.CreatureRules.Hex(CellOrEmpty(t.Get(r, "SpecialtyDescriptor"))), SpecialtySubschool = Rules.CreatureRules.Hex(CellOrEmpty(t.Get(r, "SpecialtySubschool"))),
                NoSpecialist = t.GetInt(r, "NoSpecialist", 0) != 0, SunMoon = t.GetInt(r, "SunMoon", 0) != 0, TransmuteMemory = t.GetInt(r, "TransmuteMemory", 0) != 0,
            });
        }
        return list;
    }

    static string CellOrEmpty(string cell) => cell.Trim() is var c && c != "****" ? c : "";

    /// <summary>
    /// Request 453: what the taken variants take off (SlotLoss: spells a day of a spell level; KnownLoss: spells known of a spell
    /// level), at a class level. The cells are "spellLevel:count@classLevel;…" (spellLevel <c>H</c>: the highest one the class casts at that level, request 604) (count 1 when left out): a loss counts from its
    /// class level on, for good.
    /// </summary>
    public static int Loss(World w, Creature c, int cls, int classLevel, int spellLevel, bool known)
    {
        if (!c.Locals.Strings.ContainsKey(Local + cls) || !Active(w, c)) return 0;
        int sum = 0;
        foreach (var label in Taken(c, cls))
            if (Find(w, label) is { } v)
                foreach (var part in Words(known ? v.KnownLoss : v.SlotLoss))
                {
                    int at = part.IndexOf('@'), colon = part.IndexOf(':');
                    if (colon <= 0) continue;
                    // Request 604: "H" is the highest spell level the class casts at this class level (a Stalwart Sorcerer knows one fewer of it).
                    int level = part[..colon].Trim().Equals("H", StringComparison.OrdinalIgnoreCase) ? ProgressionRules.MaxSpellLevel(w, cls, classLevel, c)
                        : int.TryParse(part[..colon], out int stated) ? stated : -1;
                    if (level != spellLevel) continue;
                    string count = at > colon ? part[(colon + 1)..at] : part[(colon + 1)..];
                    if (!int.TryParse(count, out int n)) n = 1;
                    if (at > colon && int.TryParse(part[(at + 1)..], out int from) && classLevel < from) continue;
                    sum += Math.Max(0, n);
                }
        return sum + ForkVariantPick.Loss(w, c, cls, spellLevel, known);   // request 453: what a picked spell takes off
    }

    /// <summary>Whether two feats are ranks of one feat (feat.2da SUCCESSOR: Wild Shape 305 &gt; 335 ... 339), so a row naming the first counts for a question about the last.</summary>
    static bool SameRanks(World w, int a, int b)
    {
        if (a == b) return true;
        var t = w.Resources.TwoDA("feat");
        bool Reaches(int from, int to)
        {
            for (int i = 0, f = from; i < 12 && f >= 0; i++, f = t.GetInt(f, "SUCCESSOR", -1))
                if (f == to) return true;
            return false;
        }
        return Reaches(a, b) || Reaches(b, a);
    }

    /// <summary>Request 453: the uses a day (or a week) of a feat the taken variants add or take off (UsesAdj "feat:±N;…").</summary>
    public static int UsesAdjustment(World w, Creature c, int feat)
    {
        if (c.Classes.Count == 0 || !Active(w, c)) return 0;
        int sum = 0;
        foreach (var k in c.Classes)
        {
            if (!c.Locals.Strings.ContainsKey(Local + k.Class)) continue;
            foreach (var label in Taken(c, k.Class))
                if (Find(w, label) is { } v)
                    foreach (var part in Words(v.UsesAdj))
                    {
                        int colon = part.IndexOf(':');
                        if (colon > 0 && int.TryParse(part[..colon], out int f) && SameRanks(w, f, feat) && int.TryParse(part[(colon + 1)..], out int n)) sum += n;
                    }
        }
        return sum;
    }

    /// <summary>The variants the creature has for a class that count now.</summary>
    public static IEnumerable<ClassVariant> Mine(World w, Creature c, int cls) =>
        !c.Locals.Strings.ContainsKey(Local + cls) || !Active(w, c) ? [] : Taken(c, cls).Select(l => Find(w, l)).OfType<ClassVariant>();

    public static ClassVariant? Find(World w, string label) =>
        All(w).FirstOrDefault(v => v.Label.Equals(label.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether the creature took the variant (any class) and the variants system is on for it.</summary>
    public static bool Has(World w, Creature c, string label) =>
        label.Trim().Length > 0 && Active(w, c) && c.Classes.Any(k => Taken(c, k.Class).Contains(label.Trim(), StringComparer.OrdinalIgnoreCase));

    /// <summary>The labels of the variants the creature took for the class.</summary>
    public static List<string> Taken(Creature c, int cls) =>
        Words(c.Locals.Strings.GetValueOrDefault(Local + cls) ?? "");

    /// <summary>The creature's alignment as two letters: L/N/C then G/N/E (TN for true neutral).</summary>
    internal static string AlignmentCode(Creature c)
    {
        char law = c.LawfulChaotic >= 70 ? 'L' : c.LawfulChaotic <= 30 ? 'C' : 'N', good = c.GoodEvil >= 70 ? 'G' : c.GoodEvil <= 30 ? 'E' : 'N';
        return law == 'N' && good == 'N' ? "TN" : $"{law}{good}";
    }

    /// <summary>The slot two variants both replace (or the label of an Excludes that binds them), null if they stack.</summary>
    public static string? Clash(ClassVariant a, ClassVariant b)
    {
        if (a.Replaces.FirstOrDefault(s => b.Replaces.Contains(s, StringComparer.OrdinalIgnoreCase)) is { } slot) return slot;
        if (a.Excludes.Contains(b.Label, StringComparer.OrdinalIgnoreCase)) return b.Label;
        if (b.Excludes.Contains(a.Label, StringComparer.OrdinalIgnoreCase)) return a.Label;
        return null;
    }

    /// <summary>Why the variant can't be taken now for the class (<see cref="Done"/>: it can), and the slot or label it clashes on.</summary>
    public static (int Result, string? On) Check(World w, Creature c, int cls, string label, int domain1 = -1, int domain2 = -1)
    {
        if (!Active(w)) return (Off, null);
        if (Find(w, label) is not { } v) return (NoSuchVariant, null);
        if (!v.Classes.Contains(cls)) return (WrongClass, null);
        if (v.System.Length > 0 && !Rules.ForkSystems.On(w, v.System)) return (Off, v.System);
        // a race, or a subrace of it (the row laid over the creature descends from the one asked for)
        if (v.Races.Count > 0 && !v.Races.Contains(Rules.ForkRaceOverlay.TraitRace(c)) && !v.Races.Any(r => Rules.ForkRaceOverlay.Is(c, r))) return (WrongRace, null);
        // alignment ("LG;NG": the nine codes, TN = true neutral); Max = how many substitution levels of the class may be taken in all
        if (v.Align is { Count: > 0 } al && !al.Contains(AlignmentCode(c), StringComparer.OrdinalIgnoreCase)) return (WrongAlign, null);
        int have = c.Classes.FirstOrDefault(k => k.Class == cls)?.Level ?? 0;
        // a domain: the class's own once it has levels, else the ones the first level is being taken with
        if (v.Domains is { Count: > 0 } doms)
        {
            var cc = c.Classes.FirstOrDefault(k => k.Class == cls);
            int d1 = have > 0 && cc != null ? cc.Domain1 : domain1, d2 = have > 0 && cc != null ? cc.Domain2 : domain2;
            if (!doms.Contains(d1) && !doms.Contains(d2)) return (WrongDomain, null);
        }
        var taken = Taken(c, cls);
        if (v.IsSubLevel && v.Max > 0 && taken.Count(t => Find(w, t)?.IsSubLevel == true) >= v.Max) return (TooMany, null);
        if (taken.Contains(v.Label, StringComparer.OrdinalIgnoreCase)) return (AlreadyHas, null);
        foreach (var t in taken)
            if (Find(w, t) is { } other && Clash(v, other) is { } on) return (Conflict, on);
        int level = c.Classes.FirstOrDefault(k => k.Class == cls)?.Level ?? 0;
        // a substitution level is chosen as the level it replaces is taken
        if (v.IsSubLevel) return level + 1 == v.Level ? (Done, null) : (TooLate, null);
        // before the first of the slots it replaces is reached
        var slots = Slots(w, cls);
        int first = v.Replaces.Select(s => slots.FirstOrDefault(x => x.Slot.Equals(s, StringComparison.OrdinalIgnoreCase))?.FirstLevel ?? 1)
            .DefaultIfEmpty(1).Min();
        if (level >= first) return (TooLate, null);
        return (Done, null);
    }

    /// <summary>The variants that can be taken now for the class, each with what stops it (Done: nothing); for the choice screen.</summary>
    public static List<(ClassVariant Variant, int Result, string? On)> Offered(World w, Creature c, int cls, int domain1 = -1, int domain2 = -1) =>
        All(w).Where(v => v.Classes.Contains(cls)).Select(v => { var (r, on) = Check(w, c, cls, v.Label, domain1, domain2); return (v, r, on); }).ToList();

    /// <summary>Takes a variant for the class (see <see cref="Check"/>).</summary>
    public static int Choose(World w, Creature c, int cls, string label, int domain1 = -1, int domain2 = -1)
    {
        var (result, _) = Check(w, c, cls, label, domain1, domain2);
        if (result != Done) return result;
        var v = Find(w, label)!;
        string name = Local + cls;
        c.Locals.Strings[name] = string.Join(';', Taken(c, cls).Append(v.Label));
        c.Locals.Touch(name);
        ForkVariantEffects.SetLocals(w, c, v.Label);   // fork_variant SetLocal (request 418)
        return Done;
    }

    /// <summary>Request 447: whether a variant of this class replaces the named slot (a totem barbarian gives up trap sense).</summary>
    public static bool ReplacesSlot(World w, Creature c, int cls, string slot) => c.Locals.Strings.ContainsKey(Local + cls) && Active(w, c) && ReplacedSlots(w, c, cls).Contains(slot);

    /// <summary>The slots the creature's variants take the place of, for the class.</summary>
    public static HashSet<string> ReplacedSlots(World w, Creature c, int cls)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!Active(w, c)) return set;
        foreach (var label in Taken(c, cls))
            if (Find(w, label) is { } v) set.UnionWith(v.Replaces);
        return set;
    }

    /// <summary>
    /// Request 416 (6): whether the creature's variants replace a slot of this Kind of the class (SPEED: the class's fixed speed bonus, a barbarian's fast movement;
    /// fork_vslot Kind SPEED, no Feats needed). The speed code asks it; it works for any Kind.
    /// </summary>
    public static bool ReplacesKind(World w, Creature c, int cls, string kind)
    {
        if (!c.Locals.Strings.ContainsKey(Local + cls) || !Active(w, c)) return false;
        var replaced = ReplacedSlots(w, c, cls);
        return replaced.Count > 0 && Slots(w, cls).Any(s => s.Kind.Equals(kind, StringComparison.OrdinalIgnoreCase) && replaced.Contains(s.Slot));
    }

    /// <summary>The feats of the class the variants replace: a level doesn't give them.</summary>
    public static HashSet<int> SuppressedFeats(World w, Creature c, int cls)
    {
        var feats = new HashSet<int>();
        var replaced = ReplacedSlots(w, c, cls);
        if (replaced.Count == 0) return feats;
        foreach (var s in Slots(w, cls))
            if (s.Kind is "FEAT" or "PROF" && replaced.Contains(s.Slot)) feats.UnionWith(s.Feats);
        // F8-74: a variant that names the companions it allows (CompanionList / CompanionRow: a druid's elementals) changes which
        // companion the class has, not whether it has one, so the companion feat that summons it stays
        if (feats.Contains(Rules.NwRules.FeatAnimalCompanion) && ForkVariantEffects.NamesCompanions(w, c, cls)) feats.Remove(Rules.NwRules.FeatAnimalCompanion);
        return feats;
    }

    /// <summary>The feats the variants give at a class level.</summary>
    public static List<int> GrantedFeats(World w, Creature c, int cls, int classLevel)
    {
        var list = new List<int>();
        if (!Active(w, c)) return list;
        foreach (var label in Taken(c, cls))
            if (Find(w, label) is { } v)
                list.AddRange(v.Gives.Where(g => g.Level == classLevel).Select(g => g.Feat));
        return list.Distinct().OrderBy(f => f).ToList();
    }

    /// <summary>The class's bonus feats the variants take away at a class level (a replaced BONUSFEAT slot gained at it).</summary>
    public static int BonusFeatsLost(World w, Creature c, int cls, int classLevel)
    {
        var replaced = ReplacedSlots(w, c, cls);
        return replaced.Count == 0 ? 0 : Slots(w, cls).Count(s => s.Kind == "BONUSFEAT" && replaced.Contains(s.Slot) && s.Levels.Contains(classLevel));
    }

    /// <summary>Called as a level of the class is taken: marks the level history entry when variants played a part in it.</summary>
    public static void Levelled(World w, Creature c, int cls, GffStruct? entry)
    {
        if (entry != null && Active(w, c) && Taken(c, cls).Count > 0) entry.SetByte(MarkField, 1);
    }

    /// <summary>The Hit Die a substitution level taken at this class level gives, or 0 for the class's own.</summary>
    public static int HitDieAt(World w, Creature c, int cls, int classLevel)
    {
        if (!Active(w, c)) return 0;
        foreach (var label in Taken(c, cls))
            if (Find(w, label) is { Hd: > 0 } v && (v.IsSubLevel ? v.Level == classLevel : classLevel >= Math.Max(1, v.Level))) return v.Hd;   // request 401: ALT variants from their Level (empty = 1)
        return 0;
    }

    /// <summary>What substitution levels add to the class's base attack bonus (Bab) or save (Fort, Ref, Will) at its level.</summary>
    public static int Bonus(World w, Creature c, int cls, int classLevel, string what)
    {
        if (!c.Locals.Strings.ContainsKey(Local + cls) || !Active(w, c)) return 0;
        int sum = 0;
        foreach (var label in Taken(c, cls))
            if (Find(w, label) is { } v && classLevel >= (v.IsSubLevel ? v.Level : Math.Max(1, v.Level)))
            {
                sum += what switch { "Bab" => v.Bab, "Fort" => v.Fort, "Ref" => v.Ref, "Will" => v.Will, _ => 0 };
                // request 401: BabProg HIGH/MEDIUM/LOW (1, 3/4, 1/2 a level) replaces the class's own attack table from the variant's level on
                if (what == "Bab" && BabRate(v.BabProg) is { } rate)
                    sum += (int)(classLevel * rate) - Rules.CreatureRules.ClassTable(w, cls, "AttackBonusTable").GetInt(classLevel - 1, "BAB");
            }
        return sum;
    }

    static double? BabRate(string prog) => prog switch { "HIGH" => 1.0, "MEDIUM" => 0.75, "LOW" => 0.5, _ => null };

    /// <summary>The substitution level the creature's history took at a class level (its label), or "".</summary>
    public static string SubLevelAt(World w, Creature c, int cls, int classLevel) =>
        Active(w, c) ? Taken(c, cls).FirstOrDefault(l => Find(w, l) is { IsSubLevel: true } v && v.Level == classLevel) ?? "" : "";

    /// <summary>A name or description cell: a strref, the text itself, or **** (then the fallback).</summary>
    public static string Text(World w, string cell, string fallback)
    {
        cell = cell.Trim();
        if (cell.Length == 0 || cell == "****") return fallback;
        return int.TryParse(cell, out int strref) ? ProgressionRules.StripColors(w.Resources.TlkString(unchecked((uint)strref))) : cell.Replace('_', ' ');
    }

    /// <summary>One variant as the choice screen shows it (<see cref="Offer"/>).</summary>
    /// <remarks>Restore: fork_variant's optional Restore column (FULL, PART, NONE; "" when blank), how much of the book's
    /// variant is played (request 417): shown on the card, the rules never read it. Source: the optional Source column, the
    /// book it comes from as a short code (UA, PHB2, RotW...; "" when blank), for the screen's grouping only.</remarks>
    public sealed record VariantOffer(string Label, string Name, string Desc, string Kind, int Level, int Result, string? On,
        IReadOnlyList<(string Slot, string Name)> Replaces, IReadOnlyList<string> Excludes, string Restore = "", string Source = "");

    /// <summary>
    /// The variants the choice screen offers for a level of the class: those that can be taken now and those only held back by
    /// what the creature took before (Result <see cref="Done"/> or <see cref="Conflict"/>); empty when the system is off.
    /// </summary>
    public static List<VariantOffer> Offer(World w, Creature c, int cls, int domain1 = -1, int domain2 = -1)
    {
        var list = new List<VariantOffer>();
        if (!Active(w, c)) return list;
        var slots = Slots(w, cls);
        var t = w.Resources.TwoDA(VariantTable);
        foreach (var (v, result, on) in Offered(w, c, cls, domain1, domain2))
        {
            if (result is not (Done or Conflict)) continue;
            int row = Enumerable.Range(0, t.RowCount).FirstOrDefault(r => t.Get(r, "Label").Trim().Equals(v.Label, StringComparison.OrdinalIgnoreCase));
            var replaces = v.Replaces.Select(r => (r, Text(w, slots.FirstOrDefault(x => x.Slot.Equals(r, StringComparison.OrdinalIgnoreCase)) is { } sl
                ? SlotName(w, sl) : "", r.Replace('_', ' ')))).ToList();
            string restore = t.Get(row, "Restore").Trim().ToUpperInvariant() is var r and not "****" ? r : "";
            string source = t.Get(row, "Source").Trim() is var b and not "****" ? b : "";
            list.Add(new VariantOffer(v.Label, Text(w, v.Name, v.Label), Text(w, t.Get(row, "Desc"), ""), v.Kind, v.Level, result, on, replaces, v.Excludes, restore, source));
        }
        return list;
    }

    static string SlotName(World w, VariantSlot s)
    {
        var t = w.Resources.TwoDA(SlotTable);
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Class", -1) == s.Class && t.Get(r, "Slot").Trim().Equals(s.Slot, StringComparison.OrdinalIgnoreCase)) return t.Get(r, "Name");
        return "";
    }

    /// <summary>Takes the variants a level's choice names on a creature about to take a level of the class (SubLevel last); the first failure's text, or null.</summary>
    public static string? TakeChosen(World w, Creature c, int cls, LevelChoice ch)
    {
        foreach (var label in ch.Variants.Concat(ch.SubLevel.Length > 0 ? [ch.SubLevel] : []))
        {
            int result = Choose(w, c, cls, label, ch.Domain1, ch.Domain2);
            if (result != Done) return $"The class variant {label} can't be taken here ({result}).";
        }
        return null;
    }
}
