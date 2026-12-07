using System.Globalization;
using System.Runtime.CompilerServices;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

public static partial class CreatureRules
{
    /// <summary>Whether <paramref name="raiser"/>'s levels add to <paramref name="cls"/>'s spell progression on this creature.</summary>
    internal static bool RaisedBy(World w, Creature c, int raiser, int cls)
    {
        var other = c.Classes.FirstOrDefault(k => k.Class == raiser);
        if (other == null || other.Level <= 0 || raiser == cls || !IsSpellCaster(w, cls)) return false;
        bool arcane = w.Resources.TwoDA("classes").GetInt(cls, "Arcane") != 0;
        return LevelsFrom(w, c, other, cls, arcane, IsFirstCasterOfKind(w, c, cls)) > 0;
    }
}

/// <summary>
/// Spell lists beyond a class's own column (fork additions, 接口 102):
/// <list type="bullet">
/// <item>fork_spelllist.2da (Feat, Class, MinLevel, Spell, SpellLevel, ToClass): a spell put on a casting class's list
/// while the creature has the feat and/or that many levels of the class (Exalted Arcanist, Apostle of Peace's own
/// list). ToClass: a class row, ARCANE, DIVINE, ADVANCED (the classes the row's Class raises), or empty (any).</item>
/// <item>classes.2da ForkDomainList 1 or 2: the class's list is the spells of its chosen domains, at the domain level,
/// and PickDomains asks for that many domains (Divine Crusader).</item>
/// <item>Spells learnt off the list through fork_spellpick: the creature's string local OW_SPELLPICK_&lt;class&gt;
/// ("spell:level …") keeps them on that class's list (Hellbred).</item>
/// <item>Extra slots chosen through fork_extraslot: string local OW_EXTRASLOT_&lt;class&gt; ("level level …"), the
/// target fixed in int local OW_EXTRASLOT_FOR_&lt;raising class&gt; (Wonderworker).</item>
/// </list>
/// </summary>
public static class ForkSpellLists
{
    public const string PickedLocal = "OW_SPELLPICK_", SlotLocal = "OW_EXTRASLOT_", SlotForLocal = "OW_EXTRASLOT_FOR_";

    sealed record ListRow(int Feat, int Class, int MinLevel, int Spell, int Level, string To, bool Known = false);

    static readonly ConditionalWeakTable<TwoDA, ListRow[]> Rows = new();
    static readonly ConditionalWeakTable<string, Dictionary<int, int>> ParsedPicks = new();
    static readonly ConditionalWeakTable<string, int[]> ParsedSlots = new();
    static readonly Dictionary<int, int> NoPicks = new();

    static ListRow[] ListRows(World w)
    {
        var t = w.Resources.TwoDA("fork_spelllist");
        if (t.RowCount == 0) return Array.Empty<ListRow>();
        return Rows.GetValue(t, t =>
        {
            var list = new List<ListRow>();
            for (int r = 0; r < t.RowCount; r++)
            {
                int spell = t.GetInt(r, "Spell", -1), level = t.GetInt(r, "SpellLevel", -1);
                if (spell < 0 || level is < 0 or > 9) continue;
                list.Add(new ListRow(t.GetInt(r, "Feat", -1), t.GetInt(r, "Class", -1), t.GetInt(r, "MinLevel", 1), spell, level, t.Get(r, "ToClass").Trim(), t.GetInt(r, "Known", 0) != 0));
            }
            return list.ToArray();
        });
    }

    static bool RowOpen(World w, Creature c, ListRow r) =>
        (r.Feat >= 0 || r.Class >= 0 || r.To.Length > 0)
        && (r.Feat < 0 || CreatureRules.HasFeat(w, c, r.Feat, ignoreUses: true))
        && (r.Class < 0 || CreatureRules.ClassLevel(c, r.Class) >= Math.Max(1, r.MinLevel));

    /// <summary>Whether a ToClass value names <paramref name="cls"/> (a row, ARCANE, DIVINE, ADVANCED, or empty for any casting class).</summary>
    public static bool ToMatches(World w, Creature c, string to, int raiser, int cls)
    {
        if (cls < 0 || !CreatureRules.IsSpellCaster(w, cls) || ForkPsionics.IsManifester(w, cls)) return false;
        to = to.Trim();
        if (to.Length == 0) return true;
        if (int.TryParse(to, out int n)) return n == cls;
        bool arcane = w.Resources.TwoDA("classes").GetInt(cls, "Arcane") != 0;
        return to.ToUpperInvariant() switch
        {
            "ARCANE" => arcane,
            "DIVINE" => !arcane,
            "ADVANCED" => raiser >= 0 && CreatureRules.RaisedBy(w, c, raiser, cls),
            _ => false,
        };
    }

    /// <summary>The level fork_spelllist puts the spell on this class's list for this creature, or -1.</summary>
    public static int ListLevel(World w, Creature c, int cls, int spell)
    {
        int best = -1;
        foreach (var r in ListRows(w))
            if (r.Spell == spell && (best < 0 || r.Level < best) && RowOpen(w, c, r) && ToMatches(w, c, r.To, r.Class, cls)) best = r.Level;
        return best;
    }

    /// <summary>
    /// fork_spelllist rows with Known 1 (request 380's E43): the spell is known as well as on the list. Puts into the creature's known
    /// spells, for every class that keeps a list of them (a known-spells table, or a spellbook), each such spell its open rows put on
    /// the class's list, at the level of the row; it takes no place of the table's. Done as a level is taken and whenever a script
    /// asks (<see cref="GrantKnown"/>); a spell already known is left. Returns how many were added.
    /// </summary>
    public static int GrantKnown(World w, Creature c)
    {
        int added = 0;
        var rows = ListRows(w).Where(r => r.Known && RowOpen(w, c, r)).ToList();
        if (rows.Count == 0) return 0;
        foreach (var cc in c.Classes)
        {
            if (cc.Level <= 0 || !Progression.ProgressionRules.HasKnownTable(w, cc.Class) && !Progression.ProgressionRules.HasSpellbook(w, cc.Class)) continue;
            foreach (var r in rows.Where(r => ToMatches(w, c, r.To, r.Class, cc.Class)).GroupBy(r => r.Spell))
            {
                int level = r.Min(x => x.Level);
                if (cc.KnownSpells.Any(l => l.Contains(r.Key))) continue;
                cc.KnownSpells[level].Add(r.Key);
                added++;
            }
        }
        return added;
    }

    /// <summary>classes.2da ForkDomainList: how many domains make up the class's spell list (0: none, it has its own list).</summary>
    public static int DomainCount(World w, int cls) =>
        cls >= 0 ? Math.Clamp(w.Resources.TwoDA("classes").GetInt(cls, "ForkDomainList"), 0, 2) : 0;

    /// <summary>
    /// Request 717, classes.2da ForkKnownDomain 1 (a spontaneous caster, the Dragonlance mystic): the class picks one domain at its
    /// first level, gets the domain's granted feat, and knows the domain's spell of each level as it comes to cast that level,
    /// over what its known-spells table gives. No domain slot comes with it.
    /// </summary>
    public static bool KnowsDomain(World w, int cls) => cls >= 0 && w.Resources.TwoDA("classes").GetInt(cls, "ForkKnownDomain") == 1;

    /// <summary>The spell the creature's known domain gives that class at a level, or -1.</summary>
    public static int KnownDomainSpell(World w, Creature c, int cls, int level) =>
        level is >= 1 and <= 9 && KnowsDomain(w, cls) && c.Classes.FirstOrDefault(k => k.Class == cls) is { Domain1: >= 0 } cc
            ? w.Resources.TwoDA("domains").GetInt(cc.Domain1, $"Level_{level}", -1) : -1;

    /// <summary>The level the known domain gives this spell at, or -1.</summary>
    public static int KnownDomainLevel(World w, Creature c, int cls, int spell)
    {
        if (spell < 0 || !KnowsDomain(w, cls)) return -1;
        for (int level = 1; level <= 9; level++)
            if (KnownDomainSpell(w, c, cls, level) == spell) return level;
        return -1;
    }

    static IEnumerable<(int Spell, int Level)> DomainSpells(World w, Creature c, int cls)
    {
        if (DomainCount(w, cls) == 0) yield break;
        var cc = c.Classes.FirstOrDefault(k => k.Class == cls);
        if (cc == null) yield break;
        var d = w.Resources.TwoDA("domains");
        foreach (var dom in new[] { cc.Domain1, cc.Domain2 }.Concat(Progression.ForkVariantEffects.ExtraDomains(w, c, cls)))   // request 416 (9): + the variant's DomainGive
            if (dom >= 0)
                for (int l = 1; l <= 9; l++)
                    if (d.GetInt(dom, $"Level_{l}", -1) is int s and >= 0) yield return (s, l);
    }

    static Dictionary<int, int> Picked(Creature c, int cls)
    {
        if (!c.Locals.Strings.TryGetValue(PickedLocal + cls, out var s) || s.Length == 0) return NoPicks;
        return ParsedPicks.GetValue(s, s =>
        {
            var map = new Dictionary<int, int>();
            foreach (var part in s.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (part.Split(':') is [var a, var b] && int.TryParse(a, out int spell) && int.TryParse(b, out int lvl) && lvl is >= 0 and <= 9)
                    map.TryAdd(spell, lvl);
            return map;
        });
    }

    /// <summary>The level a spell learnt off the list (fork_spellpick) has for this class, or -1.</summary>
    public static int PickedLevel(Creature c, int cls, int spell) => Picked(c, cls).TryGetValue(spell, out int l) ? l : -1;

    /// <summary>Keeps a spell learnt off the list on the class's list at that level.</summary>
    public static void RecordPicked(Creature c, int cls, int spell, int level)
    {
        if (PickedLevel(c, cls, spell) >= 0) return;
        string key = PickedLocal + cls;
        string old = c.Locals.Strings.GetValueOrDefault(key) ?? "";
        c.Locals.Strings[key] = (old.Length > 0 ? old + " " : "") + spell.ToString(CultureInfo.InvariantCulture) + ":" + level.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The level of a spell on the class's list beyond its own column: chosen domains, fork_spelllist, spells picked off the list. -1: none.</summary>
    public static int ExtraLevel(World w, Creature c, int cls, int spell)
    {
        int best = -1;
        foreach (var (s, l) in DomainSpells(w, c, cls))
            if (s == spell && (best < 0 || l < best)) best = l;
        if (best >= 0) return best;
        best = ListLevel(w, c, cls, spell);
        return best >= 0 ? best : PickedLevel(c, cls, spell);
    }

    /// <summary>The spells of a level that <see cref="ExtraLevel"/> puts on the class's list.</summary>
    public static List<int> ExtraSpells(World w, Creature c, int cls, int level)
    {
        var list = new List<int>();
        foreach (var (s, l) in DomainSpells(w, c, cls))
            if (l == level && !list.Contains(s)) list.Add(s);
        foreach (var r in ListRows(w))
            if (r.Level == level && !list.Contains(r.Spell) && ListLevel(w, c, cls, r.Spell) == level) list.Add(r.Spell);
        foreach (var (s, l) in Picked(c, cls))
            if (l == level && !list.Contains(s)) list.Add(s);
        return list;
    }

    // ------------------------------------------------------------------ extra slots

    /// <summary>String local OW_EXTRASLOTF_&lt;class&gt; (request 402): "level:feat …", one per extra slot that holds only that feat's fork_spelllist spells (also counted in OW_EXTRASLOT_).</summary>
    public const string FeatSlotLocal = "OW_EXTRASLOTF_";

    /// <summary>The feats of the feat-only extra slots a class has at a spell level, one per slot.</summary>
    public static List<int> FeatSlotFeats(Creature c, int cls, int level)
    {
        var list = new List<int>();
        if (!c.Locals.Strings.TryGetValue(FeatSlotLocal + cls, out var s)) return list;
        foreach (var part in s.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            if (part.Split(':') is [var l, var f] && int.TryParse(l, out int lv) && lv == level && int.TryParse(f, out int feat)) list.Add(feat);
        return list;
    }

    /// <summary>Adds one feat-only slot at a spell level (it counts as an extra slot of that level too).</summary>
    public static void RecordFeatSlot(Creature c, int cls, int level, int feat)
    {
        RecordSlots(c, -1, cls, new[] { level }, keepTarget: true);
        string key = FeatSlotLocal + cls, old = c.Locals.Strings.GetValueOrDefault(key) ?? "";
        c.Locals.Strings[key] = (old.Length > 0 ? old + " " : "") + $"{level}:{feat}";
    }

    /// <summary>Whether a spell is on the fork_spelllist rows of the feat.</summary>
    public static bool IsFeatSpell(World w, int feat, int spell)
    {
        foreach (var r in ListRows(w)) if (r.Feat == feat && r.Spell == spell) return true;
        return false;
    }

    /// <summary>Whether preparing the spell in that slot still leaves the level's feat-only slots to the feats' own spells.</summary>
    public static bool FitsFeatSlots(World w, Creature c, int classIndex, int level, int slot, int spell)
    {
        var cc = c.Classes[classIndex];
        var feats = FeatSlotFeats(c, cc.Class, level);
        if (feats.Count == 0 || feats.Any(f => IsFeatSpell(w, f, spell))) return true;
        int others = 0;
        var list = cc.Memorized[level];
        for (int i = 0; i < list.Count; i++)
            if (i != slot && list[i].Item1 >= 0 && !c.DomainSlots.Contains((classIndex, level, i)) && !feats.Any(f => IsFeatSpell(w, f, list[i].Item1))) others++;
        return others < CreatureRules.SpellSlots(w, c, cc.Class, level) - feats.Count;
    }

    /// <summary>The spell levels of the extra slots chosen for a class (fork_extraslot), one entry per slot.</summary>
    public static int[] ChosenSlotLevels(Creature c, int cls)
    {
        if (!c.Locals.Strings.TryGetValue(SlotLocal + cls, out var s) || s.Length == 0) return Array.Empty<int>();
        return ParsedSlots.GetValue(s, s => s.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => int.TryParse(p, out int l) ? l : -1).Where(l => l is >= 0 and <= 9).ToArray());
    }

    /// <summary>Extra slots chosen for a class at one spell level.</summary>
    public static int ChosenSlots(Creature c, int cls, int level)
    {
        int n = 0;
        foreach (var l in ChosenSlotLevels(c, cls)) if (l == level) n++;
        return n;
    }

    /// <summary>Adds chosen extra slots to a class, and fixes the class a raising class gives them to.</summary>
    public static void RecordSlots(Creature c, int raiser, int cls, IEnumerable<int> levels, bool keepTarget = false)
    {
        if (!keepTarget) c.Locals.Ints[SlotForLocal + raiser] = cls;
        var add = levels.Where(l => l is >= 0 and <= 9).Select(l => l.ToString(CultureInfo.InvariantCulture)).ToList();
        if (add.Count == 0) return;
        string key = SlotLocal + cls;
        string old = c.Locals.Strings.GetValueOrDefault(key) ?? "";
        c.Locals.Strings[key] = (old.Length > 0 ? old + " " : "") + string.Join(" ", add);
    }

    /// <summary>
    /// Gives back what a level took by fork_spellpick and fork_extraslot (request 102): the spells learnt off the list
    /// leave the class's known spells and its list, the extra slots go, and the class a first level fixed the slots to
    /// is free again once none are left. Reads what <see cref="Progression.ProgressionRules.ExtrasTaken.Write"/> put on the level's history entry.
    /// </summary>
    public static void TakeBack(Creature c, Aurora.Formats.GffStruct entry)
    {
        if (entry.Has(Progression.ProgressionRules.ExtrasTaken.SpellsField))
            foreach (var part in entry.GetString(Progression.ProgressionRules.ExtrasTaken.SpellsField).Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (part.Split(':') is [var a, var b, var l, var off] && int.TryParse(a, out int cls) && int.TryParse(b, out int spell) && int.TryParse(l, out int level) && level is >= 0 and <= 9)
                {
                    c.Classes.FirstOrDefault(k => k.Class == cls)?.KnownSpells[level].Remove(spell);
                    if (off == "1") Unpick(c, cls, spell);
                }
        if (entry.Has(Progression.ProgressionRules.ExtrasTaken.SchoolsField))
            foreach (var part in entry.GetString(Progression.ProgressionRules.ExtrasTaken.SchoolsField).Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (part.Split(':') is [var a, var before] && int.TryParse(a, out int spell))
                {
                    if (before == "-") Spells.SpellTable.ClearSchool(c, spell); else Spells.SpellTable.SetSchool(c, spell, before);
                }
        if (entry.Has(Progression.ProgressionRules.ExtrasTaken.FeatSlotsField))
            foreach (var part in entry.GetString(Progression.ProgressionRules.ExtrasTaken.FeatSlotsField).Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (part.Split(':') is [var a, var b, var d] && int.TryParse(a, out int fcls) && int.TryParse(b, out int flevel) && int.TryParse(d, out int ffeat))
                {
                    var left = ChosenSlotLevels(c, fcls).ToList(); left.Remove(flevel);
                    if (left.Count > 0) c.Locals.Strings[SlotLocal + fcls] = string.Join(" ", left.Select(l => l.ToString(CultureInfo.InvariantCulture)));
                    else c.Locals.Strings.Remove(SlotLocal + fcls);
                    var feats = (c.Locals.Strings.GetValueOrDefault(FeatSlotLocal + fcls) ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
                    feats.Remove($"{flevel}:{ffeat}");
                    if (feats.Count > 0) c.Locals.Strings[FeatSlotLocal + fcls] = string.Join(" ", feats); else c.Locals.Strings.Remove(FeatSlotLocal + fcls);
                }
        if (!entry.Has(Progression.ProgressionRules.ExtrasTaken.SlotsField)) return;
        int target = (int)entry.GetInt(Progression.ProgressionRules.ExtrasTaken.SlotClassField, -1);
        var remaining = ChosenSlotLevels(c, target).ToList();
        foreach (var part in entry.GetString(Progression.ProgressionRules.ExtrasTaken.SlotsField).Split(' ', StringSplitOptions.RemoveEmptyEntries))
            if (int.TryParse(part, out int lvl)) remaining.Remove(lvl);
        string key = SlotLocal + target;
        if (remaining.Count > 0) c.Locals.Strings[key] = string.Join(" ", remaining.Select(l => l.ToString(CultureInfo.InvariantCulture)));
        else c.Locals.Strings.Remove(key);
        if (entry.GetInt(Progression.ProgressionRules.ExtrasTaken.SlotFirstField) != 0)
            c.Locals.Ints.Remove(SlotForLocal + (int)entry.GetInt(Progression.ProgressionRules.ExtrasTaken.SlotRaiserField, -1));
    }

    static void Unpick(Creature c, int cls, int spell)
    {
        string key = PickedLocal + cls;
        if (!c.Locals.Strings.TryGetValue(key, out var old)) return;
        var kept = old.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(p => !p.StartsWith(spell.ToString(CultureInfo.InvariantCulture) + ":", StringComparison.Ordinal)).ToList();
        if (kept.Count > 0) c.Locals.Strings[key] = string.Join(" ", kept); else c.Locals.Strings.Remove(key);
    }

    /// <summary>The class a raising class's extra slots were fixed to, or -1.</summary>
    public static int SlotTarget(Creature c, int raiser) =>
        c.Locals.Ints.TryGetValue(SlotForLocal + raiser, out int t) ? t : -1;

    internal static int Hex(string value)
    {
        var s = value.AsSpan().Trim();
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s[2..];
        return int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int n) ? n : 0;
    }
}
