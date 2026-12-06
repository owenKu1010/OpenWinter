using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Progression;

/// <summary>Result of building a new character: the BIC (when legal), the first level's plan and every broken rule.</summary>
public sealed record CharacterBuildResult(GffStruct? Bic, LevelPlan Plan, List<RuleError> Errors)
{
    public bool Ok => Errors.Count == 0 && Bic != null;

    /// <summary>The plans of the levels after the first (<see cref="NewCharacter.More"/>), each made on top of the one before; as many as could be planned.</summary>
    public IReadOnlyList<LevelPlan> MorePlans { get; init; } = [];
}

/// <summary>
/// Builds new characters: checks identity, looks and point buy, plans and applies the first level
/// with the same rules as a level-up, and writes a BIC laid out like the original's (fields in
/// the same order, level history, package gold and equipment as blueprint references).
/// </summary>
public static class CharacterFactory
{
    /// <summary>Clothing every new character wears (the original equips it in the chest slot).</summary>
    public const string StartingClothes = "nw_cloth001";
    const int ChestSlot = 0x2;

    /// <summary>Most levels a new character can be made with (the first and <see cref="NewCharacter.More"/> together; request 483).</summary>
    public const int MaxCreationLevels = 60;

    public static List<RuleError> IdentityErrors(World w, NewCharacter n)
    {
        var errors = new List<RuleError>();
        var races = w.Resources.TwoDA("racialtypes");
        if (n.Race < 0 || n.Race >= races.RowCount || races.GetInt(n.Race, "PlayerRace") != 1) errors.Add(new("race", "Choose a playable race."));
        if (n.Gender is not (0 or 1)) errors.Add(new("gender", "Choose a gender."));
        if (n.FirstName.Length == 0) errors.Add(new("name", "Enter a first name."));
        if (n.FirstName.Length > 40 || n.LastName.Length > 40 || n.FullName.Any(char.IsControl)) errors.Add(new("name", "That name is not allowed."));
        if (n.Deity.Length > 64 || n.Subrace.Length > 64) errors.Add(new("deity", "Deity and subrace are limited to 64 characters."));
        if (n.LawChaos is < 0 or > 100 || n.GoodEvil is < 0 or > 100) errors.Add(new("alignment", "Choose an alignment."));
        errors.AddRange(AbilityErrors(w, n));
        if (PortraitResRef(w, n) is not { Length: > 0 }) errors.Add(new("portrait", "Choose a portrait."));
        int mask = Ruleset.Int(w, "CHARGEN_ENABLED_PHENOTYPES", 5);
        if (n.Phenotype is < 0 or > 30 || (mask & (1 << n.Phenotype)) == 0) errors.Add(new("phenotype", "That body type is not available."));
        if (n.Colors.Any(c => c is < 0 or > 255)) errors.Add(new("colors", "Invalid colour."));
        if (n.BodyParts.Length > CreatureFactory.BodyPartFields.Length || n.BodyParts.Any(p => p is < 0 or > 65535) || (n.BodyParts.Length > 0 && n.BodyParts[0] < 1))
            errors.Add(new("appearance", "Invalid body part."));
        // A new character takes its race's appearance (racialtypes.2da Appearance), which -1 also selects.
        if (n.Appearance >= 0 && n.Race >= 0 && n.Race < races.RowCount && n.Appearance != races.GetInt(n.Race, "Appearance", -1))
            errors.Add(new("appearance", "That appearance is not available for the chosen race."));
        if (n.Wings < 0 || n.Wings >= Math.Max(1, w.Resources.TwoDA("wingmodel").RowCount)) errors.Add(new("appearance", "Invalid wings."));
        if (n.Tail < 0 || n.Tail >= Math.Max(1, w.Resources.TwoDA("tailmodel").RowCount)) errors.Add(new("appearance", "Invalid tail."));
        if (n.SoundSet >= w.Resources.TwoDA("soundset").RowCount) errors.Add(new("soundset", "Invalid voice set."));
        if (n.Level.Package >= 0 && !PackageBuilder.Fits(w, n.Level.Package, n.Level.Class))
            errors.Add(new("package", "That package is not for the chosen class."));
        return errors;
    }

    /// <summary>Point buy: every score between CHARGEN_BASE_ABILITY_MIN and _MAX, the class's primary ability at least _MIN_PRIMARY, total cost within the race's AbilitiesPointBuyNumber.</summary>
    public static List<RuleError> AbilityErrors(World w, NewCharacter n)
    {
        var errors = new List<RuleError>();
        if (n.Abilities.Length != 6) { errors.Add(new("abilities", "Six ability scores are needed.")); return errors; }
        int min = ProgressionRules.AbilityMin(w), max = ProgressionRules.AbilityMax(w);
        if (n.Abilities.Any(a => a < min || a > max)) errors.Add(new("abilities", $"Ability scores must be between {min} and {max} before racial adjustments."));
        // DND3R：开卡属性规则 0 = 30 buy、1 = 掷骰（选装 mod，见 Mods.CharGenRoll）、2 = 28 buy、3 = 32 buy
        int rule = n.AbilityRule == 1 && !w.CharGenRoll && !Mods.Enabled(Mods.CharGenRoll) ? 0 : n.AbilityRule;
        int budget = rule switch
        {
            2 => 28,
            3 => 32,
            _ => n.Race >= 0 ? ProgressionRules.PointBuyBudget(w, n.Race) : 30,
        };
        int cost = ProgressionRules.PointBuyTotal(w, n.Abilities);
        if (rule != 1 && cost > budget) errors.Add(new("abilities", $"The scores cost {cost} points; {budget} are available."));
        if (ProgressionRules.ClassExists(w, n.Level.Class)
            && NwRules.AbilityFromLabel(w.Resources.TwoDA("classes").Get(n.Level.Class, "PrimaryAbil")) is int primary and >= 0
            && n.Abilities[primary] < Ruleset.Int(w, "CHARGEN_BASE_ABILITY_MIN_PRIMARY", min))
            errors.Add(new("abilities", $"A {ProgressionRules.ClassName(w, n.Level.Class)} needs at least {Ruleset.Int(w, "CHARGEN_BASE_ABILITY_MIN_PRIMARY", min)} in its primary ability."));
        return errors;
    }

    /// <summary>The portrait resref: a portraits.2da row (po_ + BaseResRef) or, when allowed, a custom resref.</summary>
    public static string PortraitResRef(World w, NewCharacter n)
    {
        var portraits = w.Resources.TwoDA("portraits");
        if (n.PortraitId >= 0 && n.PortraitId < portraits.RowCount && portraits.Get(n.PortraitId, "BaseResRef") is { Length: > 0 } baseRes)
            return "po_" + baseRes.ToLowerInvariant();
        var custom = n.Portrait.ToLowerInvariant();
        if (custom.Length is > 0 and <= 16 && custom.All(ch => char.IsAsciiLetterOrDigit(ch) || ch == '_') && Ruleset.Int(w, "CHARGEN_ALLOW_CUSTOM_PORTRAITS", 1) != 0)
            return custom;
        return "";
    }

    /// <summary>Validates a new character (identity, abilities and the first level) without building it.</summary>
    public static CharacterBuildResult Validate(World w, NewCharacter n) => Build(w, n, commit: false);

    /// <summary>Builds the character's BIC, or reports why it isn't legal.</summary>
    public static CharacterBuildResult Build(World w, NewCharacter n, bool commit = true)
    {
        var errors = IdentityErrors(w, n);
        if (n.Race < 0 || n.Race >= w.Resources.TwoDA("racialtypes").RowCount) return new(null, new LevelPlan(), errors);
        var c = w.Creatures.FromTemplate(BlankTemplate(w, n));
        // Templates chosen at creation (request 332 point 1): refused before anything is built, so a client can tell the
        // player why on the step itself. Their level adjustment counts toward ECL, which is why they are laid on only
        // after the first level is planned.
        bool classic = Rules.ForkMetaMagic.Classic(w);   // request 400: classic takes PRC8's templates.2da rows, never fork_template
        var prcRows = new List<int>();
        if (classic)
            foreach (string choice in n.Templates)
            {
                int row = Rules.ForkTemplates.PrcRow(w, choice);
                if (row < 0) errors.Add(new("template", $"{choice} is not a template PRC offers."));
                else if (prcRows.Contains(row)) errors.Add(new("template", $"{choice} is chosen twice."));
                else prcRows.Add(row);
            }
        else foreach (string label in n.Templates)
        {
            int can = Rules.ForkTemplates.CanTake(w, c, label);
            if (can != Rules.ForkTemplates.Done) errors.Add(TemplateRefusal(label, can));
        }
        var plan = ProgressionRules.Plan(w, c, n.Level, player: true);
        errors.AddRange(plan.Errors);
        plan.Languages = ForkLanguages.ForNew(w, c, n.Level.Class);
        int rules = errors.Count;
        ForkLanguages.Check(plan.Languages, n.Level.Languages, errors);
        plan.Errors.AddRange(errors.Skip(rules));
        // Request 483: the levels after the first, planned one on top of the other on a scratch character (nothing is made until all are right).
        var morePlans = new List<LevelPlan>();
        if (n.More.Count > 0 && errors.Count == 0)
        {
            if (n.More.Count + 1 > MaxCreationLevels) errors.Add(new("levels", $"A new character can be made with at most {MaxCreationLevels} levels."));
            else
            {
                var dry = w.Creatures.FromTemplate(BlankTemplate(w, n));
                LevelApplier.Apply(w, dry, n.Level, ProgressionRules.Plan(w, dry, n.Level, player: true));
                for (int i = 0; i < n.More.Count && errors.Count == 0; i++)
                {
                    var p = ProgressionRules.Plan(w, dry, n.More[i], player: true);
                    morePlans.Add(p);
                    foreach (var e in p.Errors) errors.Add(e.Level >= 0 ? e : e with { Level = i + 2 });
                    if (p.Errors.Count == 0) LevelApplier.Apply(w, dry, n.More[i], p);
                }
            }
        }
        if (!commit || errors.Count > 0) return new(null, plan, errors) { MorePlans = morePlans };

        LevelApplier.Apply(w, c, n.Level, plan);
        ForkLanguages.Learn(c, plan.Languages, n.Level.Languages);
        // Templates after the first level: their feats are additions to what the class gave, and a script may still
        // refuse one through OW_ON_TEMPLATE_BEFORE — in which case the character isn't made.
        if (classic) Rules.ForkTemplates.RecordPrc(c, prcRows);   // laid on by PRC's ApplyTemplateToObject at the first entry
        else foreach (string label in n.Templates)
        {
            int made = Rules.ForkTemplates.Apply(w, c, label);
            if (made != Rules.ForkTemplates.Done) errors.Add(TemplateRefusal(label, made));
        }
        if (errors.Count > 0) return new(null, plan, errors);
        // Request 483: the rest of the levels, each as a level-up of the character as it now is.
        for (int i = 0; i < n.More.Count; i++)
        {
            var p = ProgressionRules.Plan(w, c, n.More[i], player: true);
            if (p.Errors.Count > 0)
            {
                foreach (var e in p.Errors) errors.Add(e.Level >= 0 ? e : e with { Level = i + 2 });
                return new(null, plan, errors) { MorePlans = morePlans };
            }
            LevelApplier.Apply(w, c, n.More[i], p);
        }
        if (n.More.Count > 0) c.Experience = Math.Max(c.Experience, CreatureRules.XPForLevel(w, c.TotalLevel));   // the experience the levels stand for
        // Request 21: the race's model scale, kept on the character (a pure look; size and reach stay the race's)
        if (ForkRaceLooks.Defaults(w.Resources.TwoDA(ForkRaceLooks.Table), n.Race, n.Gender).Scale is { } scale)
            c.Locals.Floats[ForkRaceLooks.ScaleLocal] = scale;
        // Request 476: the age chosen is kept within what the feats the character now has allow (fork_age_scale: a dragon-blooded
        // kobold lives five or ten times as long); BlankTemplate could only clamp it before the feats were given.
        if (Rules.ForkAging.Scale(w, c) is > 1 and var lived)
        {
            int age = Rules.ForkAging.Starting(w, n.Race, n.Level.Class, n.Age >= 0 ? n.Age : w.Resources.TwoDA("racialtypes").GetInt(n.Race, "AGE"), lived);
            if (age != c.Age) { Rules.ForkAging.SetAge(w, c, age); c.Template.SetInt("Age", age); }
        }
        c.CurrentHitPoints = c.MaxHitPoints;
        c.StartingPackage = StartingPackage(w, n);
        var t = c.Template;
        t.SetRowId("StartingPackage", c.StartingPackage);
        var ac = CreatureRules.ArmorClass(w, c);
        t.SetShort("ArmorClass", ac.Total);
        t.SetByte("BaseAttackBonus", CreatureRules.BaseAttackBonus(w, c));
        t.Set("RefSaveThrow", GffType.Char, (sbyte)CreatureRules.BaseSave(w, c, 2));
        t.Set("WillSaveThrow", GffType.Char, (sbyte)CreatureRules.BaseSave(w, c, 3));
        t.Set("FortSaveThrow", GffType.Char, (sbyte)CreatureRules.BaseSave(w, c, 1));
        PrepareSpells(w, c);

        var bic = ObjectSerializer.CreatureGff(w, c, 0xFFFFFFFF, asCharacter: true);
        // Like the original: stored current hit points exclude bonuses; PregameCurrent holds the real value.
        bic.SetShort("CurrentHitPoints", c.BaseHitPoints);
        bic.SetShort("PregameCurrent", c.MaxHitPoints);
        var packages = w.Resources.TwoDA("packages");
        bic.SetDWord("Gold", (uint)Math.Max(0, packages.GetInt(c.StartingPackage, "Gold")));
        var equip = new List<GffStruct>();
        if (w.Resources.Read(StartingClothes, ResType.Uti) != null)
            equip.Add(new GffStruct(ChestSlot).SetResRef("EquippedRes", StartingClothes));
        bic.SetList("Equip_ItemList", equip);
        var items = new List<GffStruct>();
        var eq = w.Resources.TwoDA(packages.Get(c.StartingPackage, "Equip2DA").ToLowerInvariant());
        for (int r = 0; r < eq.RowCount; r++)
            if (eq.Get(r, "Label") is { Length: > 0 } res && w.Resources.Read(res.ToLowerInvariant(), ResType.Uti) != null)
                items.Add(new GffStruct().SetResRef("InventoryRes", res.ToLowerInvariant()));
        bic.SetList("ItemList", items);
        return new(bic, plan, errors) { MorePlans = morePlans };
    }

    /// <summary>Why a template can't be taken, in words a player reads on the character-creation step.</summary>
    static RuleError TemplateRefusal(string label, int code) => new("template", code switch
    {
        Rules.ForkTemplates.NoSuchTemplate => $"There is no template called {label}.",
        Rules.ForkTemplates.AlreadyHas => $"{label} is already on the character.",
        Rules.ForkTemplates.Excluded => $"{label} can't stand beside another template the character has.",
        Rules.ForkTemplates.WrongRace => $"{label} can't be taken by this race.",
        Rules.ForkTemplates.WrongAlignment => $"{label} can't be taken with this alignment.",
        Rules.ForkTemplates.Classic => $"{label} is a tabletop template; the classic rules use PRC's instead.",
        Rules.ForkTemplates.Skipped => $"A script refused {label}.",
        _ => $"{label} can't be taken.",
    });

    static int StartingPackage(World w, NewCharacter n)
    {
        if (n.Level.Package >= 0) return n.Level.Package;
        int pkg = w.Resources.TwoDA("classes").GetInt(n.Level.Class, "Package", -1);
        return pkg >= 0 ? pkg : 255;
    }

    /// <summary>A wizard starts with its first spells prepared, like the original's new characters.</summary>
    static void PrepareSpells(World w, Creature c)
    {
        foreach (var cc in c.Classes)
        {
            if (!ProgressionRules.HasSpellbook(w, cc.Class) || !CreatureRules.MemorizesSpells(w, cc.Class)) continue;
            for (int lvl = 0; lvl < 10; lvl++)
            {
                int slots = CreatureRules.SpellSlots(w, c, cc.Class, lvl);
                var known = cc.KnownSpells[lvl];
                for (int i = 0; i < slots && known.Count > 0; i++) cc.Memorized[lvl].Add((known[i % known.Count], 0, true));
            }
        }
    }

    /// <summary>A level-0 character file (identity and looks, no classes), fields in the original's order.</summary>
    public static GffStruct BlankTemplate(World w, NewCharacter n)
    {
        var races = w.Resources.TwoDA("racialtypes");
        var t = new GffStruct(0xFFFFFFFF);
        t.SetLocString("FirstName", new LocString(n.FirstName));
        t.SetLocString("LastName", new LocString(n.LastName));
        t.SetLocString("Description", new LocString(n.Description));
        t.SetDWord("Gold", 0);
        t.SetResRef("Conversation", "");
        t.SetInt("Age", Rules.ForkAging.Starting(w, n.Race, n.Level.Class, n.Age >= 0 ? n.Age : races.GetInt(n.Race, "AGE")));
        t.SetByte("OW_AgeVer", Rules.ForkAging.Version);   // an age chosen under the aging rules: it counts
        t.SetByte("Gender", n.Gender);
        t.SetRowId("Race", n.Race);
        t.SetString("Subrace", n.Subrace);
        t.SetByte("StartingPackage", 255);
        t.SetString("Deity", n.Deity);
        t.SetShort("ArmorClass", 10);
        t.SetByte("BaseAttackBonus", 0);
        t.Set("RefSaveThrow", GffType.Char, (sbyte)0);
        t.Set("WillSaveThrow", GffType.Char, (sbyte)0);
        t.Set("FortSaveThrow", GffType.Char, (sbyte)0);
        t.SetByte("MClassLevUpIn", 0);
        t.SetWord("SoundSetFile", n.SoundSet >= 0 ? n.SoundSet : DefaultSoundSet(w, n.Gender));
        t.SetList("ClassList", new List<GffStruct>());
        t.SetWord("SkillPoints", 0);
        int skills = w.Resources.TwoDA("skills").RowCount;
        t.SetList("SkillList", Enumerable.Range(0, skills).Select(_ => new GffStruct().SetByte("Rank", 0)).ToList());
        t.SetList("FeatList", new List<GffStruct>());
        string[] ab = { "Str", "Dex", "Con", "Int", "Wis", "Cha" };
        for (int i = 0; i < 6; i++) t.SetByte(ab[i], n.Abilities.Length == 6 ? n.Abilities[i] : 8);
        t.SetShort("CurrentHitPoints", 0);
        t.SetShort("HitPoints", 0);
        t.SetShort("MaxHitPoints", 0);
        t.SetShort("PregameCurrent", 0);
        t.SetList("LvlStatList", new List<GffStruct>());
        t.SetDWord("Experience", 0);
        t.SetResRef("Portrait", PortraitResRef(w, n));
        t.SetByte("GoodEvil", n.GoodEvil);
        t.SetByte("LawfulChaotic", n.LawChaos);
        string[] colors = { "Color_Skin", "Color_Hair", "Color_Tattoo1", "Color_Tattoo2" };
        for (int i = 0; i < 4; i++) t.SetByte(colors[i], n.Colors.Length == 4 ? n.Colors[i] : 0);
        t.SetInt("Phenotype", n.Phenotype);
        int appearance = n.Appearance >= 0 ? n.Appearance : races.GetInt(n.Race, "Appearance");
        t.SetWord("Appearance_Type", appearance);
        var parts = DefaultBodyParts();
        for (int i = 0; i < parts.Length && i < n.BodyParts.Length; i++) parts[i] = n.BodyParts[i];
        SetPart(t, "Appearance_Head", parts[0]);
        t.SetDWord("Tail_New", (uint)n.Tail);
        t.SetDWord("Wings_New", (uint)n.Wings);
        // Body parts in the original's field order; the right foot is stored under the armour label.
        foreach (var (field, index) in new[]
        {
            ("BodyPart_Neck", 1), ("BodyPart_Torso", 2), ("BodyPart_Belt", 4), ("BodyPart_Pelvis", 3),
            ("BodyPart_LShoul", 6), ("BodyPart_LBicep", 8), ("BodyPart_LFArm", 10), ("BodyPart_LHand", 12),
            ("BodyPart_LThigh", 14), ("BodyPart_LShin", 16), ("BodyPart_LFoot", 18),
            ("BodyPart_RShoul", 5), ("BodyPart_RBicep", 7), ("BodyPart_RFArm", 9), ("BodyPart_RHand", 11),
            ("BodyPart_RThigh", 13), ("BodyPart_RShin", 15), ("ArmorPart_RFoot", 17),
        })
            SetPart(t, field, parts[index]);
        return t;
    }

    static void SetPart(GffStruct t, string field, int value)
    {
        t.SetByte(field, Math.Min(value, 255));
        if (value > 255) t.SetWord("x" + field, value);
    }

    /// <summary>A new character's body: everything 1 except belt and shoulders (0), as the original.</summary>
    public static int[] DefaultBodyParts()
    {
        var parts = Enumerable.Repeat(1, CreatureFactory.BodyPartFields.Length).ToArray();
        parts[4] = 0; parts[5] = 0; parts[6] = 0;
        return parts;
    }

    /// <summary>First player voice set (soundset.2da TYPE 0) of the gender.</summary>
    public static int DefaultSoundSet(World w, int gender)
    {
        var t = w.Resources.TwoDA("soundset");
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "TYPE", -1) == 0 && t.GetInt(r, "GENDER", -1) == gender && t.Get(r, "RESREF").Length > 0) return r;
        return 0;
    }

    /// <summary>Writes a new character into the (sandboxed) local vault; returns the file path.</summary>
    public static string SaveToLocalVault(World w, GffStruct bic)
    {
        var dir = Path.Combine(w.System<PersistenceSystem>().UserRoot, "localvault");
        return SaveTo(w, dir, bic);
    }

    internal static string SaveTo(World w, string dir, GffStruct bic)
    {
        Directory.CreateDirectory(dir);
        var talk = w.Resources.Talk;
        string name = new string((bic.GetLocString("FirstName").Resolve(talk) + bic.GetLocString("LastName").Resolve(talk))
            .Where(char.IsAsciiLetterOrDigit).ToArray()).ToLowerInvariant();
        if (name.Length > 16) name = name[..16];
        if (name.Length == 0) name = "character";
        string file = name;
        for (int i = 1; File.Exists(Path.Combine(dir, file + ".bic")) && i < 1000; i++)
            file = name[..Math.Min(name.Length, 16 - i.ToString().Length)] + i;
        var path = Path.Combine(dir, file + ".bic");
        File.WriteAllBytes(path + ".tmp", Gff.Write(bic, "BIC "));
        File.Move(path + ".tmp", path, overwrite: true);
        return path;
    }
}
