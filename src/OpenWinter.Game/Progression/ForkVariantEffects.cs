using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Progression;

/// <summary>
/// What a class variant does beyond the feats it takes and gives (request 367; tabletop rules with the Variants system on,
/// see <see cref="ForkVariants"/>). Three kinds of slot (fork_vslot Kind) get an effect, once a taken variant replaces one:
/// <list type="bullet">
/// <item>SKILL: the class's skill table (cls_skill_*) changes. fork_variant optional columns: SkillTable (a table with
/// SkillIndex and ClassSkill like cls_skill_*, which takes the place of the class's whole table), SkillAdd (";" skill rows
/// that become class skills), SkillDrop (";" skill rows that stop being class skills; still bought at the cross-class price
/// when the table lists them). The creation and level-up screens ask <see cref="ProgressionRules.IsClassSkill(World, Creature, int, int)"/>.</item>
/// <item>CASTING: the spell progression changes. GainTable and KnownTable (columns; a table in the format of the class's
/// SpellGainTable and SpellKnownTable) replace those for the class: slots a day, the highest spell level, spells known.</item>
/// <item>SCRIPT: when the variant is taken, the script named by the module string OW_ON_VARIANT_ plus the variant's label (upper
/// case) runs with the creature as OBJECT_SELF, once, as the level that takes it is applied (<see cref="Taken"/>).</item>
/// </list>
/// Variants that do not replace such a slot change nothing here, and nothing happens off the tabletop rules or with the system off.
/// </summary>
public static class ForkVariantEffects
{
    public const string ScriptPrefix = "OW_ON_VARIANT_";

    /// <summary>The taken variants of the class that replace a slot of the kind (SKILL, CASTING, SCRIPT), with their fork_variant row.</summary>
    static List<(ClassVariant Variant, int Row)> Of(World w, Creature c, int cls, string kind)
    {
        var list = new List<(ClassVariant, int)>();
        if (!c.Locals.Strings.ContainsKey(ForkVariants.Local + cls)) return list;
        var replaced = ForkVariants.ReplacedSlots(w, c, cls);
        if (replaced.Count == 0) return list;
        var kinds = ForkVariants.Slots(w, cls).Where(s => s.Kind == kind).Select(s => s.Slot).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (kinds.Count == 0) return list;
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        foreach (var label in ForkVariants.Taken(c, cls))
            if (ForkVariants.Find(w, label) is { } v && v.Replaces.Any(kinds.Contains))
                for (int r = 0; r < t.RowCount; r++)
                    if (t.Get(r, "Label").Trim().Equals(v.Label, StringComparison.OrdinalIgnoreCase)) { list.Add((v, r)); break; }
        return list;
    }

    static List<int> Skills(TwoDA t, int row, string column) =>
        t.Get(row, column).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => int.TryParse(s, out int v) ? v : -1).Where(v => v >= 0).ToList();

    /// <summary>Whether the variants make a skill a class skill (true), take that away (false), or say nothing (null).</summary>
    public static bool? ClassSkill(World w, Creature c, int cls, int skill)
    {
        var taken = Of(w, c, cls, "SKILL");
        if (taken.Count == 0) return null;
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        bool? answer = null;
        foreach (var (_, row) in taken)
            if (t.Get(row, "SkillTable").Trim() is { Length: > 0 } name && name != "****")
            {
                var table = w.Resources.TwoDA(name.ToLowerInvariant());
                answer = false;
                for (int r = 0; r < table.RowCount; r++)
                    if (table.GetInt(r, "SkillIndex", -1) == skill && table.GetInt(r, "ClassSkill") == 1) answer = true;
            }
        foreach (var (_, row) in taken)
        {
            if (Skills(t, row, "SkillAdd").Contains(skill)) answer = true;
            if (Skills(t, row, "SkillDrop").Contains(skill)) answer = false;
        }
        return answer;
    }

    /// <summary>
    /// Whether ranks can be bought in the skill, when the variants' own skill table decides (null: the class's table does):
    /// the replacement table lists it (class or cross-class), or a variant adds it, or any class can use it.
    /// </summary>
    public static bool? Buyable(World w, Creature c, int cls, int skill)
    {
        var taken = Of(w, c, cls, "SKILL");
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        bool? answer = null;
        foreach (var (_, row) in taken)
            if (t.Get(row, "SkillTable").Trim() is { Length: > 0 } name && name != "****")
            {
                var table = w.Resources.TwoDA(name.ToLowerInvariant());
                answer = false;
                for (int r = 0; r < table.RowCount; r++)
                    if (table.GetInt(r, "SkillIndex", -1) == skill) answer = true;
            }
        return answer;
    }

    /// <summary>
    /// The class's SpellGainTable or SpellKnownTable for this creature: a taken variant that replaces a CASTING slot and gives
    /// GainTable or KnownTable takes its place; otherwise the class's own.
    /// </summary>
    public static TwoDA CastTable(World w, Creature? c, int cls, string classColumn)
    {
        if (c != null)
        {
            string column = classColumn == "SpellKnownTable" ? "KnownTable" : "GainTable";
            var t = w.Resources.TwoDA(ForkVariants.VariantTable);
            foreach (var (_, row) in Of(w, c, cls, "CASTING"))
                if (t.Get(row, column).Trim() is { Length: > 0 } name && name != "****")
                    return w.Resources.TwoDA(name.ToLowerInvariant());
        }
        return Rules.CreatureRules.ClassTable(w, cls, classColumn);
    }

    /// <summary>Runs the variants' scripts for the labels a level took (see the class summary).</summary>
    public static void Taken(World w, Creature c, int cls, IEnumerable<string> labels)
    {
        if (w.Scripts == null) return;
        foreach (var label in labels)
            if (!c.IsDestroyed && w.Module.Locals.Strings.GetValueOrDefault(ScriptPrefix + label.Trim().ToUpperInvariant()) is { Length: > 0 } script
                && ForkVariants.Taken(c, cls).Contains(label, StringComparer.OrdinalIgnoreCase))
                w.Scripts.Run(script, c.Id);
    }

    // ---------------------------------------------------------------------------------------------- request 418 (SetLocal)

    /// <summary>Creature local string (engine, internal): the variables fork_variant SetLocal wrote, so they can be cleared.</summary>
    public const string SetLocalList = "OW_VARIANT_SETLOCALS";

    static IEnumerable<(string Type, string Name, string Value)> ParseSetLocal(string cell)
    {
        foreach (var part in cell.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int colon = part.IndexOf(':'), eq = part.IndexOf('=');
            if (colon <= 0 || eq <= colon + 1) continue;
            string type = part[..colon].Trim().ToLowerInvariant();
            if (type is "string" or "int") yield return (type, part[(colon + 1)..eq].Trim(), part[(eq + 1)..].Trim());
        }
    }

    /// <summary>
    /// fork_variant optional column SetLocal (string:name=value;int:name=value): a taken variant sets these creature
    /// variables, and they are cleared when it is lost. Brings the creature's variables in line with the variants it holds:
    /// writes those of every taken variant in effect (a substitution level once the class has reached its Level, any other
    /// once the class has a level), and clears those an earlier call wrote that no variant gives now (a level taken back, a
    /// changed variant). The variant a choice has just taken (justTaken, before the level that makes it count is applied) is
    /// written at once. Only with the Variants system on under the tabletop rules.
    /// </summary>
    public static void SetLocals(World w, Creature c, string? justTaken = null)
    {
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        string previous = c.Locals.Strings.GetValueOrDefault(SetLocalList) ?? "";
        if (previous.Length == 0 && t.ColumnIndex("SetLocal") < 0) return;
        var want = new Dictionary<string, (string Type, string Value)>(StringComparer.Ordinal);
        if (ForkVariants.Active(w, c))
            foreach (var key in c.Locals.Strings.Keys.Where(k => k.StartsWith(ForkVariants.Local, StringComparison.Ordinal)).ToList())
            {
                if (!int.TryParse(key.AsSpan(ForkVariants.Local.Length), out int cls)) continue;
                int level = c.Classes.FirstOrDefault(k => k.Class == cls)?.Level ?? 0;
                foreach (var label in ForkVariants.Taken(c, cls))
                {
                    if (ForkVariants.Find(w, label) is not { } v) continue;
                    if (v.IsSubLevel ? level < v.Level : level < 1 && !label.Equals(justTaken, StringComparison.OrdinalIgnoreCase)) continue;
                    for (int r = 0; r < t.RowCount; r++)
                        if (t.Get(r, "Label").Trim().Equals(v.Label, StringComparison.OrdinalIgnoreCase))
                        {
                            foreach (var (type, name, value) in ParseSetLocal(t.Get(r, "SetLocal"))) want[name] = (type, value);
                            break;
                        }
                }
            }
        foreach (var (type, name, _) in ParseSetLocal(previous))
            if (!want.ContainsKey(name))
            {
                if (type == "int") c.Locals.Ints.Remove(name); else c.Locals.Strings.Remove(name);
                c.Locals.Touch(name);
            }
        foreach (var (name, (type, value)) in want)
        {
            if (type == "int") c.Locals.Ints[name] = int.TryParse(value, out int n) ? n : 0; else c.Locals.Strings[name] = value;
            c.Locals.Touch(name);
        }
        string now = string.Join(';', want.Select(kv => $"{kv.Value.Type}:{kv.Key}=0"));
        if (now.Length == 0) c.Locals.Strings.Remove(SetLocalList); else c.Locals.Strings[SetLocalList] = now;
        c.Locals.Touch(SetLocalList);
    }

    // ---------------------------------------------------------------------------------------------- request 378 (3, 5, 6)

    /// <summary>The fork_variant rows of every variant the creature took, whatever the class and whatever slot it replaces (tabletop rules, Variants on).</summary>
    static List<int> TakenRows(World w, Creature c)
    {
        var rows = new List<int>();
        if (!ForkVariants.Active(w, c)) return rows;
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        foreach (var cc in c.Classes)
            foreach (var label in ForkVariants.Taken(c, cc.Class))
                for (int r = 0; r < t.RowCount; r++)
                    if (t.Get(r, "Label").Trim().Equals(label, StringComparison.OrdinalIgnoreCase)) { if (!rows.Contains(r)) rows.Add(r); break; }
        return rows;
    }

    /// <summary>The fork_variant rows of the variants the creature took of this class (tabletop rules, Variants on).</summary>
    static List<int> TakenRows(World w, Creature c, int cls)
    {
        var rows = new List<int>();
        if (!ForkVariants.Active(w, c)) return rows;
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        foreach (var label in ForkVariants.Taken(c, cls))
            for (int r = 0; r < t.RowCount; r++)
                if (t.Get(r, "Label").Trim().Equals(label, StringComparison.OrdinalIgnoreCase)) { rows.Add(r); break; }
        return rows;
    }

    /// <summary>
    /// fork_variant column CastAbility (STR, DEX, CON, INT, WIS or CHA; E12): the ability a taken variant makes the class cast with,
    /// in place of the class's own (the spells' DC, the 10 + spell level to cast and the bonus slots). -1 when no variant says.
    /// </summary>
    public static int CastAbility(World w, Creature c, int cls)
    {
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        foreach (var r in TakenRows(w, c, cls))
            if (Rules.NwRules.AbilityFromLabel(t.Get(r, "CastAbility").Trim()) is >= 0 and var ability) return ability;
        return -1;
    }

    /// <summary>
    /// fork_variant column CastType (ARCANE or DIVINE; request 401): a taken variant makes the class's spells arcane or divine whatever
    /// classes.2da says (no arcane spell failure, divine feats, focus and pouch rules). 1 arcane, 0 divine, -1 when no variant says.
    /// </summary>
    public static int CastType(World w, Creature c, int cls)
    {
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        foreach (var r in TakenRows(w, c, cls))
            switch (t.Get(r, "CastType").Trim().ToUpperInvariant())
            {
                case "DIVINE": return 0;
                case "ARCANE": return 1;
            }
        return -1;
    }

    /// <summary>Whether the creature's casting as this class is arcane: classes.2da's Arcane unless a variant's CastType says otherwise.</summary>
    public static bool IsArcane(World w, Creature c, int cls) =>
        CastType(w, c, cls) is >= 0 and var k ? k == 1 : w.Resources.TwoDA("classes").GetInt(cls, "Arcane", 1) != 0;

    /// <summary>
    /// fork_variant column BonusAbility (E56): a second ability whose modifier gives the class's casting extra bonus spell slots, the
    /// same way as the casting ability does, on top of those. -1 when no variant says.
    /// </summary>
    public static int BonusAbility(World w, Creature c, int cls)
    {
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        foreach (var r in TakenRows(w, c, cls))
            if (Rules.NwRules.AbilityFromLabel(t.Get(r, "BonusAbility").Trim()) is >= 0 and var ability) return ability;
        return -1;
    }

    /// <summary>prc_spells.2da Descriptor bits of the four alignment descriptors.</summary>
    const int DescChaotic = 0x4, DescEvil = 0x100, DescGood = 0x1000, DescLawful = 0x4000;

    /// <summary>
    /// fork_variant column SpellAlign (request 416, 7): 1 = a creature that took the variant for the class it casts in can't cast a spell whose alignment descriptor
    /// (prc_spells.2da Descriptor: chaotic, evil, good, lawful) is opposed to its own alignment (a lawful caster no chaotic spell, a good one no evil spell;
    /// the Divine Bard's rule); 2 = also none whose descriptor it does not share. True when this cast is refused. Tabletop rules, Variants system on.
    /// </summary>
    public static bool SpellAlignRefuses(World w, Creature c, int spellClass, int spell)
    {
        if (spellClass < 0 || spell < 0 || !c.Locals.Strings.ContainsKey(ForkVariants.Local + spellClass)) return false;
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        int mode = 0;
        foreach (var r in TakenRows(w, c, spellClass)) mode = Math.Max(mode, t.GetInt(r, "SpellAlign", 0));
        if (mode <= 0) return false;
        var p = w.Resources.TwoDA("prc_spells");
        if (spell >= p.RowCount) return false;
        int bits = Rules.CreatureRules.Hex(p.Get(spell, "Descriptor"));
        string code = ForkVariants.AlignmentCode(c);
        bool lawful = code.StartsWith('L'), chaotic = code.StartsWith('C'), good = code.EndsWith('G'), evil = code.EndsWith('E');
        if ((bits & DescLawful) != 0 && (chaotic || mode > 1 && !lawful)) return true;
        if ((bits & DescChaotic) != 0 && (lawful || mode > 1 && !chaotic)) return true;
        if ((bits & DescGood) != 0 && (evil || mode > 1 && !good)) return true;
        return (bits & DescEvil) != 0 && (good || mode > 1 && !evil);
    }

    /// <summary>
    /// fork_variant column DomainGive (request 416, 9): domains.2da rows (";") a taken variant gives the class as extra domains, over the two it chose: their spells are
    /// on the class's domain spell list (the class's ForkDomainList) and count as domain spells for slots and casting, as the chosen ones' do. Empty when no variant says.
    /// </summary>
    public static List<int> ExtraDomains(World w, Creature c, int cls)
    {
        var list = new List<int>();
        if (!c.Locals.Strings.ContainsKey(ForkVariants.Local + cls)) return list;
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        foreach (var r in TakenRows(w, c, cls))
            foreach (var part in t.Get(r, "DomainGive").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                // "*": the domain the player picked for this variant (request 463; ForkVariantPick)
                int d = part == "*" ? ForkVariantPick.Chosen(c, cls, t.Get(r, "Label").Trim()) : int.TryParse(part, out int n) ? n : -1;
                if (d >= 0 && !list.Contains(d)) list.Add(d);
            }
        return list;
    }

    /// <summary>
    /// fork_variant column SkillPoints (request 416, 8): the skill points a level of the class gives before the ability modifier, in place of the class's SkillPointBase,
    /// for a creature that took the variant (the best of its variants), from class level Level of the variant on (0 = from the first). 0 when none says.
    /// </summary>
    public static int SkillPointBase(World w, Creature c, int cls, int classLevel)
    {
        if (!c.Locals.Strings.ContainsKey(ForkVariants.Local + cls)) return 0;
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        int best = 0;
        foreach (var r in TakenRows(w, c, cls))
            if (t.GetInt(r, "SkillPoints", 0) is > 0 and var points && classLevel >= t.GetInt(r, "Level", 0)) best = Math.Max(best, points);
        return best;
    }

    /// <summary>
    /// fork_variant column Counts (request 428, 不照书清单·追加五): the feats ("28626;..." or a single one) the creature still counts as having for other feats' prerequisites after its
    /// variant replaced the slot that gave them (the Soulborn cleric gives up Turn Undead and still counts as having it). Tabletop rules, Variants on; it adds no feat and no uses.
    /// </summary>
    public static HashSet<int> CountsAs(World w, Creature c)
    {
        var feats = new HashSet<int>();
        var rows = TakenRows(w, c);
        if (rows.Count == 0) return feats;
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        foreach (var r in rows)
            foreach (var part in t.Get(r, "Counts").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (int.TryParse(part, out int feat) && feat >= 0) feats.Add(feat);
        return feats;
    }

    /// <summary>
    /// fork_variant column MonkAcLoss (request 453 (2b), 不照书清单·追加五): 1 = the creature's variant takes away the part of the monk's AC bonus that grows with the monk's levels
    /// (one more per five levels), keeping the Wisdom part (the scaled kobold monk of 5th level). Tabletop rules, Variants on.
    /// </summary>
    public static bool MonkAcScaleLost(World w, Creature c) => AnyColumn(w, c, "MonkAcLoss", v => v != 0);

    /// <summary>fork_variant column WildSize (453 (2b)): the whole number the creature's variants add to the size limit of its wild shape, in size classes (−1: one class smaller than the druid's level allows, the halfling druid of 5th level). The engine holds no size limit of its own; the wild shape script asks.</summary>
    public static int WildShapeSizeAdjust(World w, Creature c)
    {
        int n = 0;
        var rows = TakenRows(w, c);
        if (rows.Count == 0) return 0;
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        foreach (var r in rows) n += t.GetInt(r, "WildSize", 0);
        return n;
    }

    /// <summary>fork_variant column SpontCureLevel (453 (2b)): the lowest spell level whose spells the creature may no longer give up for a cure spell (the Soulborn cleric of 9th level: 5), the lowest of its variants'; 0 when none says. The engine has no spontaneous cure of its own; the casting script asks.</summary>
    public static int SpontaneousCureLimit(World w, Creature c)
    {
        int low = 0;
        var rows = TakenRows(w, c);
        if (rows.Count == 0) return 0;
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        foreach (var r in rows)
            if (t.GetInt(r, "SpontCureLevel", 0) is > 0 and var lv) low = low == 0 ? lv : Math.Min(low, lv);
        return low;
    }

    static bool AnyColumn(World w, Creature c, string column, Func<int, bool> test)
    {
        var rows = TakenRows(w, c);
        if (rows.Count == 0) return false;
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        return rows.Any(r => test(t.GetInt(r, column, 0)));
    }

    /// <summary>fork_variant column TrapSense: the whole number the creature's variants add to its trap sense (on top of the classes').</summary>
    public static int TrapSense(World w, Creature c)
    {
        int n = 0;
        var rows = TakenRows(w, c);
        if (rows.Count == 0) return 0;
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        foreach (var r in rows) n += t.GetInt(r, "TrapSense", 0);
        return n;
    }

    /// <summary>
    /// fork_variant column BookFree (E13): "schoolLetter:count;…" ("I:2" an illusionist's mastery): each time the class opens a new spell level, that many
    /// spells of the school at that level are added to the spellbook with no pick (those the caster may learn, the lowest spell rows first).
    /// </summary>
    public static List<(string School, int Count)> BookFree(World w, Creature c, int cls)
    {
        var list = new List<(string, int)>();
        var rows = TakenRows(w, c, cls);
        if (rows.Count == 0) return list;
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        foreach (var r in rows)
            foreach (var part in t.Get(r, "BookFree").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var kv = part.Split(':');
                if (kv[0].Length > 0 && kv[0] != "****") list.Add((kv[0], kv.Length > 1 && int.TryParse(kv[1], out int n) ? Math.Max(1, n) : 1));
            }
        return list;
    }

    /// <summary>
    /// fork_variant column DomainSlot (E37): a class that takes the variant gets this many extra spell slots at every spell level it can cast (1 on the
    /// tabletop: the Domain Wizard's), kept for domain spells when the class has a domain (the cleric's domain slot rules), and picks one domain at its first level.
    /// </summary>
    public static int DomainSlot(World w, Creature c, int cls)
    {
        var rows = TakenRows(w, c, cls);
        if (rows.Count == 0) return 0;
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        return rows.Sum(r => (int)Math.Max(0, t.GetInt(r, "DomainSlot", 0)));
    }

    /// <summary>
    /// The cell of a leveled column of the taken variants, "level:value;level:value" (DS-06): the value of the highest level that the creature's levels
    /// in the class that took the variant have reached; the best over the variants. <paramref name="text"/> turns a cell part into a number.
    /// </summary>
    static int Tiered(World w, Creature c, string column, Func<string, int> number, out string part)
    {
        part = "";
        int best = int.MinValue;
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        foreach (var cc in c.Classes)
            foreach (int r in TakenRows(w, c, cc.Class))
            {
                int atLevel = -1;
                foreach (string p in t.Get(r, column).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    int colon = p.IndexOf(':');
                    if (colon <= 0 || !int.TryParse(p[..colon], out int level) || level > cc.Level || level < atLevel) continue;
                    atLevel = level;
                    int v = number(p[(colon + 1)..]);
                    if (v > best) { best = v; part = p[(colon + 1)..]; }
                }
            }
        return best == int.MinValue ? 0 : best;
    }

    /// <summary>fork_variant column TrapGuard ("2:2;6:4", DS-06 Dungeon Crasher): the bonus to every saving throw against a trap (the engine adds it) and to armour class against a trap's attack (a trap script that rolls one adds OpenWinter.TrapGuard).</summary>
    public static int TrapGuard(World w, Creature c) => Tiered(w, c, "TrapGuard", s => int.TryParse(s, out int n) ? n : 0, out _);

    /// <summary>fork_variant column BreakStr ("2:5;6:10", DS-06): the bonus to Strength checks to break doors, walls and the like (a script's break check adds OpenWinter.BreakBonus; the engine has no such check itself).</summary>
    public static int BreakStr(World w, Creature c) => Tiered(w, c, "BreakStr", s => int.TryParse(s, out int n) ? n : 0, out _);

    /// <summary>
    /// fork_variant column WallSlam ("2:4d6x2;6:8d6x3", DS-06): a bull rush that wins but is stopped by a wall or something solid does this damage,
    /// the dice plus the factor times the Strength modifier (when it is positive). Null when no variant gives it.
    /// </summary>
    public static (int Dice, int Sides, int Factor)? WallSlam(World w, Creature c)
    {
        int score = Tiered(w, c, "WallSlam", s => { var (d, n, f) = ParseSlam(s); return d * n + f * 10; }, out string part);
        if (part.Length == 0) return null;
        var (dice, sides, factor) = ParseSlam(part);
        return dice > 0 ? (dice, sides, factor) : null;
    }

    static (int Dice, int Sides, int Factor) ParseSlam(string s)
    {
        var m = System.Text.RegularExpressions.Regex.Match(s.Trim().ToLowerInvariant(), @"^(\d+)d(\d+)(?:x(\d+))?$");
        return m.Success ? (int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0) : (0, 0, 0);
    }

    /// <summary>Creature int: 1 lets it break traps with a melee attack as the variant does (for a script or content without the variant).</summary>
    public const string TrapBreakLocal = "OW_TRAP_BREAK";

    /// <summary>fork_variant column TrapBreak (1, DS-01 Trap Breaker): the creature may disarm a trap with a melee attack (<see cref="Combat.CombatSystem.BreakTrap"/>).</summary>
    public static bool TrapBreak(World w, Creature c)
    {
        if (c.Locals.Ints.GetValueOrDefault(TrapBreakLocal) != 0 && !w.ClassicRules) return true;
        var rows = TakenRows(w, c);
        if (rows.Count == 0) return false;
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        return rows.Any(r => t.GetInt(r, "TrapBreak", 0) != 0);
    }

    /// <summary>fork_variant column DisarmMagic (1, E28): the variant lets the creature disarm magical traps (traps.2da ForkMagic 1) the way a rogue does.</summary>
    public static bool DisarmMagic(World w, Creature c)
    {
        var rows = TakenRows(w, c);
        if (rows.Count == 0) return false;
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        return rows.Any(r => t.GetInt(r, "DisarmMagic", 0) != 0);
    }

    /// <summary>fork_variant column TrapFind (1, E28): the variant lets the creature find and disarm traps past the rogue-only DC the way a rogue does.</summary>
    public static bool TrapFind(World w, Creature c)
    {
        var rows = TakenRows(w, c);
        if (rows.Count == 0) return false;
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        return rows.Any(r => t.GetInt(r, "TrapFind", 0) != 0);
    }

    /// <summary>
    /// fork_variant column SearchSkill (E28): "skillRow:penalty;…" (skills.2da row, "Survival -5" is <c>24:-5</c>): the Search check may use that skill's
    /// modifier plus the penalty instead of the Search skill when it is better. Empty when no variant says.
    /// </summary>
    public static List<(int Skill, int Penalty)> SearchSkills(World w, Creature c)
    {
        var list = new List<(int, int)>();
        var rows = TakenRows(w, c);
        if (rows.Count == 0) return list;
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        foreach (var r in rows)
            foreach (var part in t.Get(r, "SearchSkill").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var kv = part.Split(':');
                if (int.TryParse(kv[0], out int skill) && skill >= 0) list.Add((skill, kv.Length > 1 && int.TryParse(kv[1], out int pen) ? pen : 0));
            }
        return list;
    }

    /// <summary>fork_variant column DisarmSeconds (E28): how long one Disable Trap attempt takes instead of the ruleset's (the shortest of the taken variants'); 0 when none says.</summary>
    public static float DisarmSeconds(World w, Creature c)
    {
        var rows = TakenRows(w, c);
        if (rows.Count == 0) return 0;
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        float best = 0;
        foreach (var r in rows)
            if (float.TryParse(t.Get(r, "DisarmSeconds"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float f) && f > 0 && (best == 0 || f < best)) best = f;
        return best;
    }

    /// <summary>
    /// fork_variant column Companion: what the creature's variants add to its animal companion's effective druid level, ";" between
    /// entries of the form class:divisor or class:divisor+bonus (7:2+3: half the class's levels, and 3). The druid and the ranger
    /// (a half) count already, so their entries add only what is more than that.
    /// </summary>
    public static int CompanionLevels(World w, Creature c)
    {
        int total = 0;
        var rows = TakenRows(w, c);
        if (rows.Count == 0) return 0;
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        foreach (var r in rows)
            foreach (var entry in t.Get(r, "Companion").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                int colon = entry.IndexOf(':');
                if (colon <= 0 || !int.TryParse(entry.AsSpan(0, colon), out int cls)) continue;
                string rest = entry[(colon + 1)..];
                int plus = rest.IndexOf('+'), bonus = 0;
                if (plus >= 0) { int.TryParse(rest.AsSpan(plus + 1), out bonus); rest = rest[..plus]; }
                if (!int.TryParse(rest, out int div) || div <= 0) continue;
                int level = Rules.CreatureRules.ClassLevel(c, cls);
                if (level <= 0) continue;
                int already = cls == Rules.NwRules.ClassDruid ? level : cls == Rules.NwRules.ClassRanger ? level / 2 : 0;
                total += Math.Max(0, level / div + bonus - already);
            }
        return total;
    }

    /// <summary>
    /// fork_variant column LeaveOnSave (1): the creature may leave the area of an effect it passed its Reflex save against (the kobold
    /// rogue's hopping dodge in place of improved evasion). The engine only tells: <see cref="LeaveEvent"/> runs.
    /// </summary>
    public static bool LeavesOnSave(World w, Creature c)
    {
        var rows = TakenRows(w, c);
        if (rows.Count == 0) return false;
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        return rows.Any(r => t.GetInt(r, "LeaveOnSave", 0) != 0);
    }

    /// <summary>NWNX event (AFTER; tags SPELL, the spell id, and CASTER, the object id) when such a creature passes a Reflex save against a spell.</summary>
    public const string LeaveEvent = "OW_ON_LEAVE_AREA";

    // ---------------------------------------------------------------------------------------------- request 379

    static List<int> Numbers(string cell) =>
        cell.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(x => int.TryParse(x, out int v) ? v : -1).Where(v => v >= 0).ToList();

    /// <summary>fork_variant column FoeStep (1): what each favoured-enemy rise adds, for the enemies named in FoeBoost; the biggest of the variants' numbers, 0 without one.</summary>
    public static int FoeStep(World w, Creature c)
    {
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        return TakenRows(w, c).Select(r => t.GetInt(r, "FoeStep", 0)).DefaultIfEmpty(0).Max();
    }

    /// <summary>fork_variant column FoeBoost: the racialtypes rows of the enemies that use <see cref="FoeStep"/> (";" between).</summary>
    public static HashSet<int> FoeBoost(World w, Creature c)
    {
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        return TakenRows(w, c).SelectMany(r => Numbers(t.Get(r, "FoeBoost"))).ToHashSet();
    }

    /// <summary>fork_variant column FoeEvery (request 393): ranger levels between favoured-enemy rises (the book's 5); the smallest of the variants' numbers, 0 without one.</summary>
    public static int FoeEvery(World w, Creature c)
    {
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        return TakenRows(w, c).Select(r => t.GetInt(r, "FoeEvery", 0)).Where(v => v > 0).DefaultIfEmpty(0).Min();
    }

    /// <summary>fork_variant column FoeTypes (request 393): the favoured enemy feats (feat.2da rows, ";") a rise may go to; null when no variant names any.</summary>
    public static HashSet<int>? FoeTypes(World w, Creature c)
    {
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        var feats = TakenRows(w, c).SelectMany(r => Numbers(t.Get(r, "FoeTypes"))).ToHashSet();
        return feats.Count == 0 ? null : feats;
    }

    /// <summary>fork_variant column FoeSkills: the skills.2da rows a favoured enemy's bonus helps in place of the book's five; null when no variant names any.</summary>
    public static HashSet<int>? FoeSkills(World w, Creature c)
    {
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        var skills = TakenRows(w, c).SelectMany(r => Numbers(t.Get(r, "FoeSkills"))).ToHashSet();
        return skills.Count == 0 ? null : skills;
    }

    /// <summary>fork_variant column CompanionRow: the animal companion table row a taken variant fixes its companion to; -1 for none.</summary>
    public static int CompanionRow(World w, Creature c)
    {
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        foreach (var r in TakenRows(w, c))
            if (t.GetInt(r, "CompanionRow", -1) is >= 0 and var row) return row;
        return -1;
    }

    /// <summary>
    /// fork_variant column ReplaceSpells: "old>new;old>new" spells.2da rows, for a class's own variants: the old spell is no longer on
    /// the class's list and the new one is, at the level the old one was. Request 453: "old>" only takes the old spell off, and
    /// ">new@level" only puts the new one on at that level (a ranger's list that grows and loses spells). Tabletop rules, Variants on.
    /// Level is -1 when the new spell takes the old one's.
    /// </summary>
    public static List<(int Old, int New, int Level)> SpellSwaps(World w, Creature c, int cls)
    {
        var swaps = new List<(int, int, int)>();
        if (!ForkVariants.Active(w, c) || !c.Locals.Strings.ContainsKey(ForkVariants.Local + cls)) return swaps;
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        foreach (var label in ForkVariants.Taken(c, cls))
            for (int r = 0; r < t.RowCount; r++)
                if (t.Get(r, "Label").Trim().Equals(label, StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var pair in t.Get(r, "ReplaceSpells").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    {
                        int gt = pair.IndexOf('>');
                        if (gt < 0) continue;
                        string after = pair[(gt + 1)..];
                        int at = after.IndexOf('@'), level = -1;
                        if (at >= 0 && !int.TryParse(after.AsSpan(at + 1), out level)) continue;
                        if (at >= 0) after = after[..at];
                        bool hasOld = int.TryParse(pair.AsSpan(0, gt), out int old), hasNew = int.TryParse(after, out int @new);
                        if (hasOld && hasNew) swaps.Add((old, @new, -1));
                        else if (hasOld && after.Length == 0) swaps.Add((old, -1, -1));
                        else if (gt == 0 && hasNew && level is >= 0 and <= 9) swaps.Add((-1, @new, level));
                    }
                    break;
                }
        return swaps;
    }

    // ---------------------------------------------------------------------------------------------- request 380

    /// <summary>fork_variant column CompanionList: the animal companion table rows (";") a taken variant limits its companion to; empty: no limit. A fixed CompanionRow wins over it.</summary>
    public static List<int> CompanionList(World w, Creature c)
    {
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        return TakenRows(w, c).SelectMany(r => Numbers(t.Get(r, "CompanionList"))).Distinct().ToList();
    }

    /// <summary>Whether a variant the creature took of this class names its companions (CompanionList or CompanionRow).</summary>
    public static bool NamesCompanions(World w, Creature c, int cls)
    {
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        return TakenRows(w, c, cls).Any(r => Numbers(t.Get(r, "CompanionList")).Count > 0 || t.GetInt(r, "CompanionRow", -1) >= 0);
    }

    /// <summary>
    /// The animal companion rows some variant's CompanionList or CompanionRow names (a druid's elementals): they come only with
    /// that variant, so a master who didn't take one may not have them. Empty with the system off.
    /// </summary>
    public static HashSet<int> VariantOnlyCompanions(World w)
    {
        var rows = new HashSet<int>();
        // Request 507: a row that names the variant it needs (fork_companion NeedVariant) is never offered without it.
        if (Rules.ForkCompanionTables.Active(w))
        {
            var companions = w.Resources.TwoDA(Rules.ForkCompanionTables.Table);
            for (int r = 0; r < companions.RowCount; r++)
                if (Labels(companions.Get(r, NeedVariantColumn)).Count > 0) rows.Add(r);
        }
        if (!ForkVariants.Active(w)) return rows;
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        for (int r = 0; r < t.RowCount; r++)
        {
            rows.UnionWith(Numbers(t.Get(r, "CompanionList")));
            rows.UnionWith(Numbers(t.Get(r, "CompanionAdd")));
            if (t.GetInt(r, "CompanionRow", -1) is >= 0 and var row) rows.Add(row);
        }
        return rows;
    }

    /// <summary>fork_companion column: the variant label (";" for several, any will do) a companion row needs; empty: anyone's.</summary>
    public const string NeedVariantColumn = "NeedVariant";

    static List<string> Labels(string text) =>
        text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(s => s != "****").ToList();

    /// <summary>
    /// Request 507: the animal companion rows a taken variant adds to the usual choices (an elf ranger substitution level's
    /// elf hound; the standard companions stay): fork_variant CompanionAdd (";" rows) of the variants taken, and the
    /// fork_companion rows whose NeedVariant is one of them. They come on top of the limits of CompanionList, not in place
    /// of them. Empty with the variants off.
    /// </summary>
    public static HashSet<int> CompanionsAdded(World w, Creature c)
    {
        var rows = new HashSet<int>();
        var taken = TakenRows(w, c);
        if (taken.Count == 0) return rows;
        var t = w.Resources.TwoDA(ForkVariants.VariantTable);
        var labels = new HashSet<string>(taken.Select(r => t.Get(r, "Label").Trim()), StringComparer.OrdinalIgnoreCase);
        foreach (int r in taken) rows.UnionWith(Numbers(t.Get(r, "CompanionAdd")));
        if (Rules.ForkCompanionTables.Active(w))
        {
            var companions = w.Resources.TwoDA(Rules.ForkCompanionTables.Table);
            for (int r = 0; r < companions.RowCount; r++)
                if (Labels(companions.Get(r, NeedVariantColumn)).Any(labels.Contains)) rows.Add(r);
        }
        return rows;
    }
}
