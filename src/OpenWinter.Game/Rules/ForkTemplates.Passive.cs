using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 649 (passive effects of the remaining templates; tabletop rules with the engine's templates), more columns of
/// fork_template.2da:
/// <list type="bullet">
/// <item>SaveMod ("poison:4;illusion:4;mind:4"; negative too): against a save type (poison, disease, fear, mind, spell, trap... the
/// SAVING_THROW_TYPE_ names) or a school of magic (enchantment, divination, illusion...).</item>
/// <item>AC ("insight:WIS;deflection:CHA+5"): typed armour class bonuses (insight, deflection, dodge, luck, profane, sacred...), a
/// number or an ability modifier with a number added. Init (the same value, without a type): initiative.</item>
/// <item>Grapple (a number): added to the grapple checks (OW_GRAPPLE_BONUS). Immune also takes "enchantment" (spells of that
/// school) and "web". Tremor (feet): tremorsense. Subtype ("Earth;Water;Extraplanar"): the subtypes it adds.</item>
/// <item>BabProg ("full", "3/4", "1/2") and GoodSaves ("Fort;Ref;Will", or "none"; empty: unchanged): the base attack bonus and saves
/// of the Hit Dice the creature had from monster classes (classes.2da PlayerClass 0) are worked out by these instead; its levels in
/// player classes and the Hit Dice the template itself adds keep their own tables.</item>
/// <item>Request 663: StripKeep (feat rows StripKind leaves), NatACMul (percent of the base natural armour), FlyManeuverStep (-1: one
/// step worse, never worse than clumsy), BreathDmgPct (percent of breath weapon damage).</item>
/// </list>
/// </summary>
public sealed partial class ForkTemplates
{
    /// <summary>The start of the sources of the typed bonuses (<see cref="ForkBonuses"/>) a template's AC and Init give.</summary>
    public const string BonusSourcePrefix = "template/";

    /// <summary>Creature local int: the steps its templates move its maneuverability (FlyManeuverStep, request 663; negative is worse).</summary>
    public const string FlyStepLocal = "OW_TEMPLATE_FLYSTEP";

    /// <summary>BreathDmgPct (request 663): the percent of a breath weapon's damage the creature's templates leave (spells.2da ForkBreath); 100 with none.</summary>
    public static int BreathPercent(World w, GameObject? creator, int spell)
    {
        if (creator is not Creature c || spell < 0 || Spells.SpellTable.Table(w).GetInt(spell, ForkQuickBreath.Column, 0) == 0) return 100;
        int percent = 100;
        foreach (int row in Rows(w, c))
            if (Int(w, row, "BreathDmgPct") is > 0 and var of) percent = percent * of / 100;
        return percent;
    }

    /// <summary>BreathDCAbility (request 696; Str ... Cha): the ability the creature's templates figure its breath weapon's save DC with, in place of Constitution; -1: none.</summary>
    public static int BreathDcAbility(World w, Creature c)
    {
        string[] names = ["Str", "Dex", "Con", "Int", "Wis", "Cha"];
        foreach (int row in Rows(w, c))
            if (Array.FindIndex(names, n => n.Equals(Cell(w, row, "BreathDCAbility"), StringComparison.OrdinalIgnoreCase)) is >= 0 and var ability) return ability;
        return -1;
    }

    /// <summary>What a breath weapon's script (spells.2da ForkBreath), figuring its DC with Constitution, has to be moved by (<see cref="BreathDcAbility"/>).</summary>
    public static int BreathDcShift(World w, GameObject? creator, int spell)
    {
        if (creator is not Creature c || spell < 0 || BreathDcAbility(w, c) is not (>= 0 and var ability)
            || Spells.SpellTable.Table(w).GetInt(spell, ForkQuickBreath.Column, 0) == 0) return 0;
        return CreatureRules.AbilityModifier(w, c, ability) - CreatureRules.AbilityModifier(w, c, NwRules.AbilityCon);
    }

    /// <summary>A template with damage reduction something/magic is in force: the creature's natural weapons count as magic against damage reduction (MM glossary, Damage Reduction; request 696).</summary>
    public static bool MagicNatural(World w, Creature c)
    {
        int hd = Math.Max(1, c.TotalLevel);
        foreach (int row in Rows(w, c))
            if (Banded(Cell(w, row, "DR"), hd) > 0 && (BandedText(Cell(w, row, "DRBypass"), hd) ?? "").Contains("magic", StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>StrikeAs (request 696; "Evil;Magic"): what the creature's attacks (natural, unarmed and held weapons, request 767) count as against damage reduction.</summary>
    public static IEnumerable<string> StrikeAs(World w, Creature c)
    {
        foreach (int row in Rows(w, c))
            foreach (var name in List(Cell(w, row, "StrikeAs"))) yield return name;
    }

    /// <summary>SaveAbility (request 696; "Will:Cha"): the ability whose modifier a save of that kind (1 Fortitude, 2 Reflex, 3 Will) takes; -1: the usual one.</summary>
    public static int SaveAbilityOf(World w, Creature c, int save)
    {
        string[] names = ["Str", "Dex", "Con", "Int", "Wis", "Cha"];
        foreach (int row in Rows(w, c))
            foreach (var (name, value) in Pairs(Cell(w, row, "SaveAbility")))
                if (SaveNumber(name) == save && Array.FindIndex(names, n => n.Equals(value, StringComparison.OrdinalIgnoreCase)) is >= 0 and var ability) return ability;
        return -1;
    }

    /// <summary>The OnDeath scripts of the creature's templates (request 719), run on it as it dies.</summary>
    public static IEnumerable<string> DeathScripts(World w, Creature c) => Rows(w, c).Select(row => Cell(w, row, "OnDeath")).Where(s => s.Length > 0).ToList();

    /// <summary>The OnHit scripts of the creature's templates (request 707).</summary>
    public static IEnumerable<string> HitScripts(World w, Creature c) => Rows(w, c).Select(row => Cell(w, row, "OnHit")).Where(s => s.Length > 0).ToList();

    static int SaveNumber(string name) => name.ToLowerInvariant() switch { "fort" => NwRules.SaveFort, "ref" => NwRules.SaveReflex, "will" => NwRules.SaveWill, _ => 0 };

    /// <summary>SaveMod's "fort", "ref" and "will" (request 696): a bonus to that save whatever it is against.</summary>
    static IEnumerable<(int Save, int Amount)> SaveKindMods(World w, int row)
    {
        foreach (var (name, value) in Pairs(Cell(w, row, "SaveMod")))
            if (SaveNumber(name) is > 0 and var save && int.TryParse(value, out int amount) && amount != 0) yield return (save, amount);
    }

    /// <summary>SRAdd (added to the spell resistance the creature has, if it has any) and SRMin (it is at least that), request 696: the dracolich's +3, at least 16.</summary>
    public static int AdjustSpellResistance(World w, Creature c, int resistance)
    {
        int add = 0, least = 0;
        foreach (int row in Rows(w, c)) { add += Int(w, row, "SRAdd"); least = Math.Max(least, Int(w, row, "SRMin")); }
        if (resistance > 0) resistance += add;
        return Math.Max(resistance, least);
    }

    /// <summary>SRVsSpells (request 696; "15+HD:12;48;96", spells.2da rows): spell resistance against those spells only (resistance to negative or positive energy). 0: none.</summary>
    public static int SpellResistanceAgainst(World w, Creature c, int spell)
    {
        int best = 0;
        if (spell < 0) return 0;
        foreach (int row in Rows(w, c))
        {
            var parts = Cell(w, row, "SRVsSpells").Split(':', 2);
            if (parts.Length != 2 || !List(parts[1]).Any(s => int.TryParse(s, out int id) && id == spell)) continue;
            int sum = 0;
            foreach (var term in parts[0].Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                sum += term.Equals("HD", StringComparison.OrdinalIgnoreCase) ? Math.Max(1, c.TotalLevel) : int.TryParse(term, out int n) ? n : 0;
            if (Int(w, row, "SRMax") is > 0 and var most) sum = Math.Min(sum, most);   // request 707
            best = Math.Max(best, sum);
        }
        return best;
    }

    /// <summary>Companion (an animal companion table row) and CompanionOffset (added to the class levels, at least 1 in all): the companion a template gives (request 704); null: none.</summary>
    public static (int Row, int Offset)? CompanionOf(World w, Creature c)
    {
        foreach (int row in Rows(w, c))
            if (int.TryParse(Cell(w, row, "Companion"), out int companion) && companion >= 0) return (companion, Int(w, row, "CompanionOffset"));
        return null;
    }

    /// <summary>The levels in player classes (not a monster's own Hit Dice).</summary>
    public static int ClassLevels(World w, Creature c)
    {
        var classes = w.Resources.TwoDA("classes");
        return c.Classes.Where(x => classes.GetInt(x.Class, "PlayerClass", 0) != 0).Sum(x => x.Level);
    }

    /// <summary>
    /// SkillVs (request 704; "23:CHA:10;5:Intimidate:2"): a bonus to skill checks aimed at a creature of a racialtypes row; the skill is a skills.2da
    /// row or Label, or an ability (CHA...) for every skill keyed to it.
    /// </summary>
    public static int SkillVs(World w, Creature c, int skill, GameObject? versus)
    {
        if (versus is not Creature other || other == c || skill < 0) return 0;
        var skills = w.Resources.TwoDA("skills");
        int sum = 0;
        foreach (int row in Rows(w, c))
            foreach (var part in List(Cell(w, row, "SkillVs")))
            {
                var words = part.Split(':', StringSplitOptions.TrimEntries);
                // the target: a racialtypes row, or (request 780) the name of a subtype it has
                if (words.Length != 3 || !int.TryParse(words[2], out int bonus)
                    || !(int.TryParse(words[0], out int race) ? other.IsRace(race) : ForkRaceGaps.HasSubtype(w, other, words[0]))) continue;
                if (int.TryParse(words[1], out int named) ? named == skill
                    : words[1].Equals(skills.Get(skill, "Label"), StringComparison.OrdinalIgnoreCase) || words[1].Equals(skills.Get(skill, "KeyAbility"), StringComparison.OrdinalIgnoreCase)) sum += bonus;
            }
        return sum;
    }

    /// <summary>Creature local string a blueprint or script may set to name its species for <see cref="KinBonus"/>.</summary>
    public const string SpeciesLocal = "OW_SPECIES";

    /// <summary>
    /// Kin (request 719, 10; ";": appearance.2da rows, or words a creature's OW_SPECIES may carry): the animals of a template's own
    /// kind (a werebear's bears and dire bears, MM lycanthropic empathy). KinBonus (4 when empty) is added to checks that
    /// change such an animal's attitude, and the creature may make them without wild empathy. 0: the target is not its kind.
    /// </summary>
    public static int KinBonus(World w, Creature c, Creature target)
    {
        if (target == c || w.Resources.TwoDA(Table).ColumnIndex("Kin") < 0) return 0;
        int best = 0;
        foreach (int row in Rows(w, c))
            if (List(Cell(w, row, "Kin")).Any(s => int.TryParse(s, out int look) ? target.AppearanceType == look
                    : s.Equals(target.Locals.Strings.GetValueOrDefault(SpeciesLocal), StringComparison.OrdinalIgnoreCase)))
                best = Math.Max(best, w.Resources.TwoDA(Table).ColumnIndex("KinBonus") >= 0 && Int(w, row, "KinBonus") is > 0 and var n ? n : 4);
        return best;
    }

    /// <summary>
    /// FeatUses (request 731, 7; "feat:uses[:requirement]" joined with ';', a <see cref="ForkReq"/> term): while the requirement
    /// holds the feat has at least that many uses a day (the most of the rows that hold); 0 for no say. Tabletop rules.
    /// </summary>
    public static int FeatUsesPerDay(World w, Creature c, int feat, int rank)
    {
        if (!c.Locals.Strings.ContainsKey(ListLocal) || !Combat.ForkClassRules.Pnp(w) || w.Resources.TwoDA(Table).ColumnIndex("FeatUses") < 0) return 0;
        int most = 0;
        foreach (int row in Rows(w, c))
            foreach (var entry in List(Cell(w, row, "FeatUses")))
            {
                var p = entry.Split(':', 3, StringSplitOptions.TrimEntries);
                if (p.Length >= 2 && int.TryParse(p[0], out int f) && (f == feat || f == rank) && int.TryParse(p[1], out int uses)
                    && (p.Length < 3 || ForkReq.Meets(w, c, p[2]))) most = Math.Max(most, uses);
            }
        return most;
    }

    /// <summary>TrackBonus (request 719, 12): added to Survival checks to follow tracks, all templates together.</summary>
    public static int TrackBonus(World w, Creature c) =>
        w.Resources.TwoDA(Table).ColumnIndex("TrackBonus") < 0 ? 0 : Rows(w, c).Sum(row => Int(w, row, "TrackBonus"));

    /// <summary>
    /// What templates (";" labels) do for an animal being trained (request 719, 12): TrickCap (it may know that many tricks, if more
    /// than three for each point of Intelligence), TrainDC and TrainWeeks (added to the DC and the weeks, -2 and -1: a bright
    /// beast's), Tricks (";", fork_animaltrick rows it knows from the start).
    /// </summary>
    public static (int TrickCap, int Dc, int Weeks, List<int> Tricks) Training(World w, string templates)
    {
        int cap = 0, dc = 0, weeks = 0;
        var tricks = new List<int>();
        var t = w.Resources.TwoDA(Table);
        foreach (var label in List(templates))
        {
            if (Row(w, label) is not (>= 0 and var row)) continue;
            int Number(string column) => t.ColumnIndex(column) >= 0 ? Int(w, row, column) : 0;
            cap = Math.Max(cap, Number("TrickCap"));
            dc += Number("TrainDC");
            weeks += Number("TrainWeeks");
            if (t.ColumnIndex("Tricks") >= 0)
                tricks.AddRange(List(Cell(w, row, "Tricks")).Select(s => int.TryParse(s, out int n) ? n : -1).Where(n => n >= 0));
        }
        return (cap, dc, weeks, tricks);
    }

    static readonly (string Name, string Letter)[] Schools =
        [("abjuration", "A"), ("conjuration", "C"), ("divination", "D"), ("enchantment", "E"), ("evocation", "V"), ("illusion", "I"), ("necromancy", "N"), ("transmutation", "T")];

    static IEnumerable<int> Rows(World w, Creature c)
    {
        if (!c.Locals.Strings.ContainsKey(ListLocal) || !On(w)) yield break;
        foreach (var label in Of(c))
            if (Row(w, label) is >= 0 and var row) yield return row;
    }

    static IEnumerable<(string Name, string Value)> Pairs(string cell)
    {
        foreach (var pair in List(cell))
        {
            var parts = pair.Split(':', StringSplitOptions.TrimEntries);
            if (parts.Length == 2) yield return (parts[0], parts[1]);
        }
    }

    /// <summary>A number, or an ability modifier (STR ... CHA) with an optional number added or taken ("CHA+5").</summary>
    static int Formula(World w, Creature c, string text)
    {
        text = text.Trim();
        if (int.TryParse(text, out int number)) return number;
        if (text.Length < 3) return 0;
        int a = Array.FindIndex(AbilityNames, n => n.Equals(text[..3], StringComparison.OrdinalIgnoreCase));
        if (a < 0) return 0;
        return CreatureRules.AbilityModifier(w, c, a) + (int.TryParse(text[3..], out int more) ? more : 0);
    }

    /// <summary>The SaveMod rows that go by save type, as effects (<see cref="Effects"/>).</summary>
    static IEnumerable<(int Type, int Amount)> SaveTypeMods(World w, EffectConstants k, int row)
    {
        foreach (var (name, value) in Pairs(Cell(w, row, "SaveMod")))
        {
            if (!int.TryParse(value, out int amount) || amount == 0 || SaveNumber(name) > 0 || Schools.Any(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) continue;
            if (Constant(k, "SAVING_THROW_TYPE_", name.Equals("mind", StringComparison.OrdinalIgnoreCase) ? "MIND_SPELLS" : name) is { } type) yield return (type, amount);
        }
    }

    static readonly (string Name, string[] Labels)[] SaveWords = [("sleep", ["Sleep"]), ("paralysis", ["Paraly", "Hold_Person", "Hold_Monster", "Hold_Animal", "HoldPerson", "HoldMonster", "HoldAnimal"])];

    static int RaceRow(World w, string word)
    {
        var races = w.Resources.TwoDA("racialtypes");
        if (int.TryParse(word, out int row)) return row;
        for (int r = 0; r < races.RowCount; r++)
            if (races.Get(r, "Label").Equals(word, StringComparison.OrdinalIgnoreCase)) return r;
        return -1;
    }

    /// <summary>Creature local float: game time until which its magic immunity and damage reduction are gone (SpellImmuneAct open).</summary>
    public const string OpenLocal = "OW_TEMPLATE_OPEN";

    public static bool DefencesOpen(World w, GameObject target) =>
        target.Locals.Floats.Count > 0 && target.Locals.Floats.GetValueOrDefault(OpenLocal) > w.GameTime;

    /// <summary>
    /// SpellImmuneAct (request 780; "daze:ROW;slow:ROW;open:ROW;heal:ROW", spells.2da rows): what a spell does to a creature its
    /// magic immunity (OW_SPELL_IMMUNE) would otherwise keep it from: daze it a round, slow it 2d6 rounds, take its immunity and
    /// damage reduction away for a round, or give back all its hit points. True: the spell was such a one and has done that.
    /// </summary>
    public static bool ImmuneAct(World w, Creature c, int spell)
    {
        if (!c.Locals.Strings.ContainsKey(ListLocal)) return false;
        foreach (int row in Rows(w, c))
            foreach (var part in List(Cell(w, row, "SpellImmuneAct")))
            {
                if (part.Split(':', StringSplitOptions.TrimEntries) is not [var what, var id] || !int.TryParse(id, out int only) || only != spell) continue;
                var k = EffectConstants.Of(w);
                var system = w.System<EffectSystem>();
                switch (what.ToLowerInvariant())
                {
                    case "daze": system.Apply(new Effect { Type = Combat.CombatK.EffectDazed, SubType = k.Extraordinary, Creator = c.Id, SpellId = -1 }, k.Temporary, c, 6f); break;
                    case "slow": system.Apply(new Effect { Type = k["EFFECT_TYPE_SLOW"], SubType = k.Extraordinary, Creator = c.Id, SpellId = -1 }, k.Temporary, c, 6f * (Random.Shared.Next(1, 7) + Random.Shared.Next(1, 7))); break;
                    case "open": c.Locals.Floats[OpenLocal] = (float)w.GameTime + 6f; c.Locals.Touch(OpenLocal); break;
                    case "heal": var full = new Effect { Type = k.Heal, Creator = c.Id, SpellId = -1 }; full.Ints[0] = 100000; system.Apply(full, k.Instant, c, 0); break;
                    default: continue;
                }
                return true;
            }
        return false;
    }

    /// <summary>The SaveMod bonus against a spell for its school.</summary>
    public static int SchoolSaveMod(World w, Creature c, int spell)
    {
        int sum = 0;
        if (spell < 0) return 0;
        foreach (int row in Rows(w, c))
        {
            string letter = w.Resources.TwoDA("spells").Get(spell, "School");
            foreach (var (name, value) in Pairs(Cell(w, row, "SaveMod")))
                if (Schools.Any(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && s.Letter.Equals(letter, StringComparison.OrdinalIgnoreCase))
                    && int.TryParse(value, out int amount)) sum += amount;
            // request 780: "sleep:4", "paralysis:4", against spells that put to sleep or paralyse
            foreach (var (name, value) in Pairs(Cell(w, row, "SaveMod")))
                if (SaveWords.FirstOrDefault(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { Labels: { } labels }
                    && int.TryParse(value, out int vs) && w.Resources.TwoDA("spells").Get(spell, "Label") is var label
                    && labels.Any(l => label.Contains(l, StringComparison.OrdinalIgnoreCase))) sum += vs;
            foreach (var one in List(Cell(w, row, "SaveMod")))   // request 707: "spell:row:value", against that spell only
                if (one.Split(':', StringSplitOptions.TrimEntries) is [var word, var id, var by] && word.Equals("spell", StringComparison.OrdinalIgnoreCase)
                    && int.TryParse(id, out int only) && only == spell && int.TryParse(by, out int more)) sum += more;
        }
        return sum;
    }

    /// <summary>Immune "enchantment" or "web" and this is such a spell, or "choice:Label" and it is the spell picked in that fork_choice row (request 685).</summary>
    public static bool ImmuneToSpell(World w, Creature c, int spell)
    {
        if (spell < 0) return false;
        foreach (int row in Rows(w, c))
            foreach (var name in List(Cell(w, row, "Immune")))
                if (name.StartsWith("choice:", StringComparison.OrdinalIgnoreCase) && Progression.ForkChoice.Values(c, name[7..].Trim()) is var picked
                        && (picked.Contains(spell) || picked.Contains(w.Resources.TwoDA("spells").GetInt(spell, "Master", -1)))
                    || name.StartsWith("spell:", StringComparison.OrdinalIgnoreCase) && int.TryParse(name[6..], out int one) && (one == spell || one == w.Resources.TwoDA("spells").GetInt(spell, "Master", -1))   // request 696
                    || name.Equals("enchantment", StringComparison.OrdinalIgnoreCase) && w.Resources.TwoDA("spells").Get(spell, "School").Equals("E", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("web", StringComparison.OrdinalIgnoreCase) && w.Resources.TwoDA("spells").Get(spell, "Label").Equals("Web", StringComparison.OrdinalIgnoreCase))
                    return true;
        return false;
    }

    /// <summary>A Subtype one of the creature's templates adds.</summary>
    public static bool AddsSubtype(World w, Creature c, string subtype) =>
        Rows(w, c).Any(row => List(Cell(w, row, "Subtype")).Any(entry =>
        {
            // request 780: "Extraplanar@Outsider", the subtype only where the creature's race (or type) is that
            var parts = entry.Split('@', 2, StringSplitOptions.TrimEntries);
            return parts[0].Equals(subtype, StringComparison.OrdinalIgnoreCase) && (parts.Length == 1
                || w.Resources.TwoDA("racialtypes").Get(c.Race, "Label").Equals(parts[1], StringComparison.OrdinalIgnoreCase));
        }));

    /// <summary>AC and Init, as typed bonuses that follow the creature's templates and ability scores.</summary>
    static void SyncBonuses(World w, Creature c)
    {
        var want = new List<(string Source, string Item, string Type, int Value)>();
        foreach (var label in Of(c))
        {
            if (Row(w, label) is not (>= 0 and var row)) continue;
            string from = BonusSourcePrefix + label.ToUpperInvariant() + "/";
            foreach (var (type, value) in Pairs(Cell(w, row, "AC")))
                if (ForkBonuses.IsType(type.ToLowerInvariant())) want.Add((from + "AC/" + type.ToLowerInvariant(), "AC", type.ToLowerInvariant(), Formula(w, c, value)));
            if (Cell(w, row, "Init") is { Length: > 0 } init) want.Add((from + "Init", "Initiative", "untyped", Formula(w, c, init)));
        }
        ForkBonuses.Replace(w, c, BonusSourcePrefix, want);
    }

    static bool Existing(World w, int cls) => w.Resources.TwoDA("classes").Get(cls, "PlayerClass") == "0";

    /// <summary>What the creature's monster Hit Dice, those a template added left out, are by class.</summary>
    static List<(int Class, int Levels)> OldHitDice(World w, Creature c, List<int> rows)
    {
        var list = new List<(int, int)>();
        foreach (var cc in c.Classes)
        {
            if (!Existing(w, cc.Class)) continue;
            int levels = cc.Level - rows.Where(r => Int(w, r, "RacialHD") > 0 && Cell(w, r, "RacialClass").Length > 0 && Int(w, r, "RacialClass") == cc.Class).Sum(r => Int(w, r, "RacialHD"));
            if (levels > 0) list.Add((cc.Class, levels));
        }
        return list;
    }

    /// <summary>What BabProg adds to (or takes from) the base attack bonus the class tables give.</summary>
    public static int BabShift(World w, Creature c)
    {
        var rows = Rows(w, c).ToList();
        string progress = rows.Select(r => Cell(w, r, "BabProg")).LastOrDefault(p => p.Length > 0) ?? "";
        if (progress is not ("full" or "3/4" or "1/2")) return 0;
        var old = OldHitDice(w, c, rows);
        int hd = old.Sum(x => x.Levels);
        int now = progress == "full" ? hd : progress == "3/4" ? hd * 3 / 4 : hd / 2;
        return hd == 0 ? 0 : now - old.Sum(x => CreatureRules.ClassTable(w, x.Class, "AttackBonusTable").GetInt(x.Levels - 1, "BAB"));
    }

    /// <summary>What GoodSaves adds to (or takes from) a base save (1 Fortitude, 2 Reflex, 3 Will).</summary>
    public static int SaveShift(World w, Creature c, int save, string column)
    {
        var rows = Rows(w, c).ToList();
        string good = rows.Select(r => Cell(w, r, "GoodSaves")).LastOrDefault(p => p.Length > 0) ?? "";
        if (good.Length == 0) return 0;
        var old = OldHitDice(w, c, rows);
        int hd = old.Sum(x => x.Levels);
        string name = save == 1 ? "Fort" : save == 2 ? "Ref" : "Will";
        int now = List(good).Contains(name, StringComparer.OrdinalIgnoreCase) ? 2 + hd / 2 : hd / 3;
        return hd == 0 ? 0 : now - old.Sum(x => CreatureRules.ClassTable(w, x.Class, "SavingThrowTable").GetInt(x.Levels - 1, column));
    }
}
