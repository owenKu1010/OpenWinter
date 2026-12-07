using System.Text.Json;

namespace OpenWinter.Game.Progression;

/// <summary>
/// What a player picks for one level: the class, the ability increase (every fourth level),
/// skill ranks, feats, new spells and the first-level class options (domains, school,
/// familiar or companion). Hit points are not chosen; the rules compute them.
/// </summary>
public sealed class LevelChoice
{
    public int Class = -1;
    /// <summary>A substitution level (fork_variant Kind SUBLEVEL) taken for this class level, or empty for the standard level.</summary>
    public string SubLevel = "";
    /// <summary>Class variants and alternate class features (fork_variant, not substitution levels) taken with this level.</summary>
    public List<string> Variants = new();
    /// <summary>ABILITY_* raised this level (every fourth character level), or -1.</summary>
    public int Ability = -1;
    /// <summary>Ranks added per skill (skills.2da row → ranks).</summary>
    public Dictionary<int, int> Skills = new();
    /// <summary>Chosen feats (general and class bonus feats together; granted feats are added by the rules).</summary>
    public List<int> Feats = new();
    /// <summary>New known spells by spell level (spontaneous casters' picks, wizard spellbook additions).</summary>
    public Dictionary<int, List<int>> Spells = new();
    public int Domain1 = -1, Domain2 = -1, School = -1;
    /// <summary>The schools a specialist gives up (tabletop rules): two, one for a diviner.</summary>
    public List<int> Barred = new();
    /// <summary>Set when replaying a character made without barred schools: don't ask for them.</summary>
    public bool NoBarred;
    /// <summary>Set when replaying a character made before its race had a say in the domains (fork_race_domain).</summary>
    public bool AnyDomains;
    public int Familiar = -1, Companion = -1;
    /// <summary>Use PRC's PnP familiar table (prc_familiar) instead of NWN's hen_familiar.</summary>
    public bool PnpFamiliars;
    /// <summary>The choice said which table its familiar row is from (a new familiar then follows it, not the host's rule).</summary>
    public bool PnpFamiliarsSet;
    public string FamiliarName = "", CompanionName = "";
    /// <summary>packages.2da row the build follows (recorded as StartingPackage at creation), or -1.</summary>
    public int Package = -1;
    /// <summary>The languages learnt at creation (fork_language.2da rows; see <see cref="ForkLanguages"/>).</summary>
    public List<int> Languages = new();
    /// <summary>武术（军道/剑圣）：升级时用一个新招式换掉一个已知招式（法术 id，-1 = 不换）。</summary>
    public int ManeuverSwapForget = -1, ManeuverSwapLearn = -1;
    /// <summary>自发施法换法术：忘掉哪个、换成哪个（同环）；-1 = 不换。</summary>
    public int SpellSwapForget = -1, SpellSwapLearn = -1;
    /// <summary>炽念使 8、15 级：互换的主要灵域与次要灵域（专长 id，-1 = 不换；request 356）。</summary>
    public int MantleSwapPrimary = -1, MantleSwapSecondary = -1;
    /// <summary>
    /// The spellcasting class this level raises, for a class whose levels raise one the player picks (classes.2da
    /// ForkCastAdvance). -1: the engine picks (the only one, else the highest caster level); <see cref="CastAdvanceOldWay"/>: none recorded.
    /// </summary>
    public int CastAdvance = -1;
    /// <summary>For a class raising an arcane and a divine class (ForkCastAdvance "2"): the divine one; <see cref="CastAdvance"/> is then the arcane one.</summary>
    public int CastAdvanceDivine = -1;
    /// <summary>The class whose features this level raises (ForkClassAdvance, request 693). -1: the engine picks (the one CastAdvance names, else the highest); <see cref="CastAdvanceOldWay"/>: none.</summary>
    public int ClassAdvance = -1;
    /// <summary>Extra spells known from a filtered list, one list per <see cref="LevelPlan.ExtraSpellPicks"/> entry (fork_spellpick).</summary>
    public List<List<int>> ExtraSpells = new();
    /// <summary>The casting class that gets the level's extra spell slots (fork_extraslot; -1: the only one, or the one fixed before).</summary>
    public int ExtraSlotClass = -1;
    /// <summary>The spell level of each extra slot.</summary>
    public List<int> ExtraSlots = new();
    /// <summary>A level taken before the choice existed: it stays unrecorded and counts the old way.</summary>
    public const int CastAdvanceOldWay = -2;

    public int SkillRanks(int skill) => Skills.GetValueOrDefault(skill);

    /// <summary>
    /// Every pick, with collections of its own. Recommend completes such a copy, so a pick that isn't carried over would
    /// be planned as if the player hadn't made it (request 269: the raised casting class).
    /// </summary>
    public LevelChoice Copy()
    {
        var c = (LevelChoice)MemberwiseClone();
        c.Skills = new(Skills);
        c.Feats = new(Feats);
        c.Spells = Spells.ToDictionary(k => k.Key, k => new List<int>(k.Value));
        c.Barred = new(Barred);
        c.Languages = new(Languages);
        c.ExtraSpells = ExtraSpells.Select(l => new List<int>(l)).ToList();
        c.ExtraSlots = new(ExtraSlots);
        c.Variants = new(Variants);
        return c;
    }

    public static LevelChoice FromJson(JsonElement e)
    {
        var c = new LevelChoice();
        if (e.ValueKind != JsonValueKind.Object) return c;
        c.Class = Int(e, "class", -1);
        c.Ability = Int(e, "ability", -1);
        c.Domain1 = Int(e, "domain1", -1);
        c.Domain2 = Int(e, "domain2", -1);
        c.School = Int(e, "school", -1);
        if (e.TryGetProperty("barred", out var barred) && barred.ValueKind == JsonValueKind.Array)
            foreach (var v in barred.EnumerateArray().Take(8)) if (v.TryGetInt32(out int b)) c.Barred.Add(b);
        c.Familiar = Int(e, "familiar", -1);
        c.Companion = Int(e, "companion", -1);
        c.PnpFamiliars = e.ValueKind == JsonValueKind.Object && e.TryGetProperty("pnpFamiliars", out var pf) && pf.ValueKind == JsonValueKind.True;
        c.PnpFamiliarsSet = e.ValueKind == JsonValueKind.Object && e.TryGetProperty("pnpFamiliars", out _);
        c.Package = Int(e, "package", -1);
        if (e.TryGetProperty("languages", out var tongues) && tongues.ValueKind == JsonValueKind.Array)
            foreach (var v in tongues.EnumerateArray().Take(ForkLanguages.MaxLanguages)) if (v.TryGetInt32(out int l) && !c.Languages.Contains(l)) c.Languages.Add(l);
        c.ManeuverSwapForget = Int(e, "maneuverSwapForget", -1);
        c.ManeuverSwapLearn = Int(e, "maneuverSwapLearn", -1);
        c.SpellSwapForget = Int(e, "spellSwapForget", -1);
        c.SpellSwapLearn = Int(e, "spellSwapLearn", -1);
        c.MantleSwapPrimary = Int(e, "mantleSwapPrimary", -1);
        c.MantleSwapSecondary = Int(e, "mantleSwapSecondary", -1);
        c.CastAdvance = Math.Max(-1, Int(e, "castAdvance", -1));
        c.CastAdvanceDivine = Math.Max(-1, Int(e, "castAdvanceDivine", -1));
        c.ClassAdvance = Math.Max(-1, Int(e, "classAdvance", -1));
        c.ExtraSlotClass = Math.Max(-1, Int(e, "extraSlotClass", -1));
        if (e.TryGetProperty("extraSlots", out var xs) && xs.ValueKind == JsonValueKind.Array)
            foreach (var v in xs.EnumerateArray().Take(40)) if (v.TryGetInt32(out int l)) c.ExtraSlots.Add(l);
        if (e.TryGetProperty("extraSpells", out var xp) && xp.ValueKind == JsonValueKind.Array)
            foreach (var list in xp.EnumerateArray().Take(16))
            {
                var l = new List<int>();
                if (list.ValueKind == JsonValueKind.Array)
                    foreach (var v in list.EnumerateArray().Take(40)) if (v.TryGetInt32(out int sp)) l.Add(sp);
                c.ExtraSpells.Add(l);
            }
        c.SubLevel = Str(e, "subLevel");
        if (e.TryGetProperty("variants", out var vs) && vs.ValueKind == JsonValueKind.Array)
            foreach (var v in vs.EnumerateArray().Take(16)) if (v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } label && !c.Variants.Contains(label)) c.Variants.Add(label);
        c.FamiliarName = Str(e, "familiarName");
        c.CompanionName = Str(e, "companionName");
        if (e.TryGetProperty("skills", out var skills))
        {
            if (skills.ValueKind == JsonValueKind.Array)
            {
                int i = 0;
                foreach (var v in skills.EnumerateArray()) { if (v.TryGetInt32(out int n) && n != 0) c.Skills[i] = n; i++; }
            }
            else if (skills.ValueKind == JsonValueKind.Object)
                foreach (var p in skills.EnumerateObject())
                    if (int.TryParse(p.Name, out int s) && p.Value.TryGetInt32(out int n) && n != 0) c.Skills[s] = n;
        }
        if (e.TryGetProperty("feats", out var feats) && feats.ValueKind == JsonValueKind.Array)
            foreach (var v in feats.EnumerateArray()) if (v.TryGetInt32(out int f)) c.Feats.Add(f);
        if (e.TryGetProperty("spells", out var spells))
        {
            if (spells.ValueKind == JsonValueKind.Array)
            {
                int lvl = 0;
                foreach (var list in spells.EnumerateArray()) { AddSpells(c, lvl++, list); }
            }
            else if (spells.ValueKind == JsonValueKind.Object)
                foreach (var p in spells.EnumerateObject())
                    if (int.TryParse(p.Name, out int lvl)) AddSpells(c, lvl, p.Value);
        }
        return c;
    }

    static void AddSpells(LevelChoice c, int level, JsonElement list)
    {
        if (list.ValueKind != JsonValueKind.Array || level < 0 || level > 9) return;
        var l = new List<int>();
        foreach (var v in list.EnumerateArray()) if (v.TryGetInt32(out int s)) l.Add(s);
        if (l.Count > 0) c.Spells[level] = l;
    }

    internal static int Int(JsonElement e, string name, int fallback) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.TryGetInt32(out int i) ? i : fallback;
    internal static string Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    /// <summary>The JSON shape <see cref="FromJson"/> reads (clients send this).</summary>
    public object ToJson() => new
    {
        @class = Class, ability = Ability,
        skills = Skills.ToDictionary(k => k.Key.ToString(), k => k.Value),
        feats = Feats,
        spells = Spells.ToDictionary(k => k.Key.ToString(), k => k.Value),
        domain1 = Domain1, domain2 = Domain2, school = School, barred = Barred,
        familiar = Familiar, familiarName = FamiliarName, pnpFamiliars = PnpFamiliars,
        companion = Companion, companionName = CompanionName,
        package = Package, languages = Languages,
        maneuverSwapForget = ManeuverSwapForget, maneuverSwapLearn = ManeuverSwapLearn,
        spellSwapForget = SpellSwapForget, spellSwapLearn = SpellSwapLearn,
        mantleSwapPrimary = MantleSwapPrimary, mantleSwapSecondary = MantleSwapSecondary,
        castAdvance = CastAdvance, castAdvanceDivine = CastAdvanceDivine, classAdvance = ClassAdvance,
        extraSpells = ExtraSpells, extraSlotClass = ExtraSlotClass, extraSlots = ExtraSlots,
        subLevel = SubLevel, variants = Variants,
    };
}

/// <summary>Everything chosen when creating a character: identity, looks, starting abilities and the first level.</summary>
public sealed class NewCharacter
{
    public string FirstName = "", LastName = "";
    public int Gender, Race = -1;
    public string Subrace = "", Deity = "", Description = "";
    public int Age = -1;
    /// <summary>portraits.2da row; <see cref="Portrait"/> is the resref (po_…) when a custom one is used.</summary>
    public int PortraitId = -1;
    public string Portrait = "";
    public int LawChaos = 50, GoodEvil = 50;
    /// <summary>开卡属性规则：0 = NWN 30 buy、1 = 掷骰（3.5）、2 = 28 buy、3 = 32 buy。</summary>
    public int AbilityRule;
    /// <summary>Point-buy scores before racial adjustments (STR, DEX, CON, INT, WIS, CHA).</summary>
    public int[] Abilities = { 8, 8, 8, 8, 8, 8 };
    /// <summary>appearance.2da row; -1 uses the race's (racialtypes.2da Appearance).</summary>
    public int Appearance = -1;
    public int Phenotype;
    /// <summary>Body part numbers in CreatureFactory.BodyPartFields order (head first); empty = defaults.</summary>
    public int[] BodyParts = Array.Empty<int>();
    /// <summary>Skin, hair, tattoo 1, tattoo 2 palette indices.</summary>
    public int[] Colors = { 0, 0, 0, 0 };
    public int Wings, Tail;
    public int SoundSet = -1;
    /// <summary>
    /// Templates taken at creation (fork_template.2da labels): the inherited ones (Kind 1), request 332 point 1.
    /// Their level adjustment counts toward the character's ECL, so the first level is planned before they are laid on.
    /// </summary>
    public List<string> Templates = new();
    public LevelChoice Level = new();
    /// <summary>
    /// The levels after the first, taken at creation (request 483: a race with forced racial Hit Dice is made with all of them): one choice for each, in order.
    /// The server checks them one on top of the other and builds the character in one go, as if the player had levelled up that many times.
    /// </summary>
    public List<LevelChoice> More = new();

    public static NewCharacter FromJson(JsonElement e)
    {
        var n = new NewCharacter();
        if (e.ValueKind != JsonValueKind.Object) return n;
        n.FirstName = LevelChoice.Str(e, "firstName").Trim();
        n.LastName = LevelChoice.Str(e, "lastName").Trim();
        n.Gender = LevelChoice.Int(e, "gender", 0);
        n.Race = LevelChoice.Int(e, "race", -1);
        n.AbilityRule = LevelChoice.Int(e, "abilityRule", 0);
        n.Subrace = LevelChoice.Str(e, "subrace");
        n.Deity = LevelChoice.Str(e, "deity");
        n.Description = LevelChoice.Str(e, "description");
        n.Age = LevelChoice.Int(e, "age", -1);
        n.PortraitId = LevelChoice.Int(e, "portraitId", -1);
        n.Portrait = LevelChoice.Str(e, "portrait");
        n.LawChaos = LevelChoice.Int(e, "lawChaos", 50);
        n.GoodEvil = LevelChoice.Int(e, "goodEvil", 50);
        n.Appearance = LevelChoice.Int(e, "appearance", -1);
        n.Phenotype = LevelChoice.Int(e, "phenotype", 0);
        n.Wings = LevelChoice.Int(e, "wings", 0);
        n.Tail = LevelChoice.Int(e, "tail", 0);
        n.SoundSet = LevelChoice.Int(e, "soundSet", -1);
        if (Strings(e, "templates") is { } tpl) n.Templates = tpl.ToList();
        if (Ints(e, "abilities") is { Length: 6 } ab) n.Abilities = ab;
        if (Ints(e, "bodyParts") is { } parts) n.BodyParts = parts;
        if (Ints(e, "colors") is { Length: 4 } col) n.Colors = col;
        if (e.TryGetProperty("level", out var lvl)) n.Level = LevelChoice.FromJson(lvl);
        if (e.TryGetProperty("moreLevels", out var more) && more.ValueKind == JsonValueKind.Array)
            foreach (var m in more.EnumerateArray().Take(CharacterFactory.MaxCreationLevels)) n.More.Add(LevelChoice.FromJson(m));
        return n;
    }

    static int[]? Ints(JsonElement e, string name)
    {
        if (!e.TryGetProperty(name, out var v) || v.ValueKind != JsonValueKind.Array) return null;
        return v.EnumerateArray().Select(x => x.TryGetInt32(out int i) ? i : 0).ToArray();
    }

    static string[]? Strings(JsonElement e, string name)
    {
        if (!e.TryGetProperty(name, out var v) || v.ValueKind != JsonValueKind.Array) return null;
        return v.EnumerateArray()
            .Select(x => x.ValueKind == JsonValueKind.String ? (x.GetString() ?? "").Trim() : "")
            .Where(s => s.Length > 0).ToArray();
    }

    public string FullName => string.Join(" ", new[] { FirstName, LastName }.Where(s => s.Length > 0));

    /// <summary>The JSON shape <see cref="FromJson"/> reads (clients send this).</summary>
    public object ToJson() => new
    {
        firstName = FirstName, lastName = LastName, gender = Gender, race = Race, subrace = Subrace, deity = Deity,
        description = Description, age = Age, portraitId = PortraitId, portrait = Portrait, lawChaos = LawChaos, goodEvil = GoodEvil,
        abilities = Abilities, abilityRule = AbilityRule, appearance = Appearance, phenotype = Phenotype, bodyParts = BodyParts, colors = Colors,
        wings = Wings, tail = Tail, soundSet = SoundSet, templates = Templates, level = Level.ToJson(), moreLevels = More.Select(m => m.ToJson()).ToList(),
    };
}

/// <summary>
/// One broken rule: a short code clients can key on and a message for the player, and where known the character
/// level, feat, skill or spell it concerns.
/// </summary>
public readonly record struct RuleError(string Code, string Message, int Level = -1, int Feat = -1, int Skill = -1, int Spell = -1)
{
    public override string ToString() => $"{Code}: {Message}";
}
