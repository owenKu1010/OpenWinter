using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Progression;

/// <summary>
/// The data the character wizard and the level-up window show, resolved through the module's haks:
/// names, descriptions and icons of races, classes, skills, feats, spells, domains, schools,
/// packages, voice sets and associates, plus the point-buy and alignment rules. Long texts
/// (feat and spell descriptions) are sent on demand ("chargen-describe").
/// </summary>
public static class ChargenData
{
    static string Tlk(World w, string table, int row, string column) =>
        w.Resources.TwoDA(table).GetInt(row, column, -1) is var strref and >= 0 ? ProgressionRules.StripColors(w.Resources.TlkString(unchecked((uint)strref))) : "";

    static readonly (int LawChaos, int GoodEvil, string Name)[] Alignments =
    {
        (85, 85, "Lawful Good"), (50, 85, "Neutral Good"), (15, 85, "Chaotic Good"),
        (85, 50, "Lawful Neutral"), (50, 50, "True Neutral"), (15, 50, "Chaotic Neutral"),
        (85, 15, "Lawful Evil"), (50, 15, "Neutral Evil"), (15, 15, "Chaotic Evil"),
    };

    /// <param name="native">For a real NWN server, whose own rules choose the familiars.</param>
    /// <summary>
    /// The templates a character may be created with (request 332 point 1): the inherited ones (Kind 1), with the races
    /// and creature types that may take them and the templates each can't stand beside. Empty when the tabletop
    /// template rules aren't played — under the classic rules PRC8's own templates.2da is what counts.
    /// </summary>
    static object[] Templates(World w)
    {
        if (Rules.ForkMetaMagic.Classic(w)) return Rules.ForkTemplates.PrcChoices(w);   // request 400: PRC8's own templates.2da
        if (!Rules.ForkTemplates.On(w)) return Array.Empty<object>();
        var t = w.Resources.TwoDA(Rules.ForkTemplates.Table);
        var list = new List<object>();
        for (int r = 0; r < t.RowCount; r++)
        {
            string label = t.Get(r, "Label").Trim();
            if (label.Length == 0 || t.GetInt(r, "Kind", 0) != Rules.ForkTemplates.KindInherited) continue;
            list.Add(new
            {
                label,
                name = Rules.ForkTemplates.Name(w, r),
                description = Rules.ForkTemplates.Description(w, r),
                la = t.GetInt(r, "LA", 0),
                races = Split(t.Get(r, "Races")),
                types = Split(t.Get(r, "Types")),
                excludes = Split(t.Get(r, "Excludes")),
                align = Split(t.Get(r, "Align")).Where(x => x != "****").ToArray(),
                forceAlign = t.Get(r, "ForceAlign").Trim() is var fa && fa != "****" ? fa : "",
                category = Rules.ForkTemplates.Category(w, r),   // request 782
                partial = Rules.ForkTemplates.Partial(w, r),
            });
        }
        return list.ToArray();
    }

    static string[] Split(string cells) =>
        cells.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public static object Static(World w, bool native = false)
    {
        var res = w.Resources;
        var races = res.TwoDA("racialtypes");
        var classes = res.TwoDA("classes");
        var variantCounts = ForkVariants.Active(w) ? ForkVariants.All(w).SelectMany(v => v.Classes).GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count()) : new Dictionary<int, int>();
        var skills = res.TwoDA("skills");
        var feats = res.TwoDA("feat");
        var metaFeats = FeatKinds.MetaFeats(w);
        var featClass = FeatKinds.ClassOf(w);
        var packages = res.TwoDA("packages");
        var domains = res.TwoDA("domains");
        var schools = res.TwoDA("spellschools");
        var spells = res.TwoDA("spells");
        int min = ProgressionRules.AbilityMin(w), max = ProgressionRules.AbilityMax(w);
        int mask = Ruleset.Int(w, "CHARGEN_ENABLED_PHENOTYPES", 5);
        var phenotypes = res.TwoDA("phenotype");
        var soundsets = res.TwoDA("soundset");
        return new
        {
            pointBuy = new
            {
                min, max,
                primaryMin = min,   // the original's primary-ability minimum is dropped (CharacterFactory.AbilityErrors)
                cost = Enumerable.Range(min, max - min + 1).Select(s => ProgressionRules.PointBuyCost(w, s)).ToArray(),
            },
            deityDomains = Rules.ForkRaceDomain.AllDeities(w),
            templates = Templates(w),
            races = Enumerable.Range(0, races.RowCount).Where(r => races.GetInt(r, "PlayerRace") == 1 && races.Get(r, "Name").Length > 0).Select(r => new
            {
                id = r,
                name = Tlk(w, "racialtypes", r, "Name"),
                description = Tlk(w, "racialtypes", r, "Description"),
                adjust = Enumerable.Range(0, 6).Select(a => ProgressionRules.RacialAdjustment(w, r, a)).ToArray(),
                budget = ProgressionRules.PointBuyBudget(w, r),
                favored = Rules.ForkRacePnp.RaceInt(w, r, "Favored", "ForkPnpFavored", -1),
                favored2 = Rules.CreatureRules.SecondFavoredClass(w, r),
                domainMust = Rules.ForkRaceDomain.For(w, r).Must,
                domainOnly = Rules.ForkRaceDomain.For(w, r).Only,
                source = ProgressionRules.RaceSource(w, r),
                stock = r <= 6,
                book = races.Get(r, ProgressionRules.BookColumn),
                label = races.Get(r, "Label"),
                // 还原程度（Restoration）：2 = 完全还原，1 = 大部分还原，0 = 不标。
                restored = (int)Restoration.OfRace(races.Get(r, "Label")),
                appearance = races.GetInt(r, "Appearance"),
                age = races.GetInt(r, "AGE"),
                // The aging rules' starting ages (null when not played or the race doesn't age): least age by class group, most, stage thresholds.
                aging = Rules.ForkAging.ChargenInfo(w, r),
                // The help panel's title (racialtypes NamePlural), the default description (Biography) and the name
                // generator's letter tables (NameGenTableA, NameGenTableB: + "m"/"f" for first names, "l" for last).
                plural = Tlk(w, "racialtypes", r, "NamePlural"),
                biography = Tlk(w, "racialtypes", r, "Biography"),
                nameGen = new[] { races.Get(r, "NameGenTableA"), races.Get(r, "NameGenTableB") }.Where(x => x.Length > 0).Select(x => x.ToLowerInvariant()).ToArray(),
            }).ToArray(),
            classes = Enumerable.Range(0, classes.RowCount).Where(c => ProgressionRules.ClassExists(w, c)).Select(c => new
            {
                id = c,
                name = ProgressionRules.ClassName(w, c),
                description = Tlk(w, "classes", c, "Description"),
                icon = classes.Get(c, "Icon").ToLowerInvariant(),
                hitDie = ProgressionRules.HitDie(w, c),
                skillPoints = classes.GetInt(c, "SkillPointBase"),
                primary = classes.Get(c, "PrimaryAbil"),
                // The class's suggested starting scores (classes.2da Str..Cha), STR DEX CON INT WIS CHA.
                recommended = new[] { "Str", "Dex", "Con", "Int", "Wis", "Cha" }.Select(col => classes.GetInt(c, col, 10)).ToArray(),
                player = ProgressionRules.IsPlayerClass(w, c) && Rules.ForkSystems.Offers(w, "classes", c),
                prestige = ProgressionRules.IsPrestige(w, c),
                // 自发施法职业（SpontaneousLearning）：1 = 按表挑，2 = 会全表；swap = PnP 换法术的等级（起始、间隔、最后，0 = 不封顶），没有就是 null。
                spontaneous = SpontaneousLearning.Handles(w, c) ? (SpontaneousLearning.KnowsAll(w, c) ? 2 : 1) : 0,
                swap = SpontaneousLearning.PnpSwapRule(w, c) is { } sr ? new[] { sr.Start, sr.Step, sr.Last } : null,
                swapBoth = SpontaneousLearning.SwapsByBookUnderBothRules(w, c), // 经典也照 swap 的等级（盗法者）
                caster = CreatureRules.IsSpellCaster(w, c),
                stock = ProgressionRules.IsStockClassRow(c),
                // How many class variants and alternate features the class has (fork_variant; 0 when the variant system is off): the tag on the class card.
                variants = variantCounts.GetValueOrDefault(c),
                templateClass = Rules.ForkTemplateClass.Listed(w, c),   // request 674: the list filter and the card tag
                // Gives spells: a casting class, or a prestige class whose levels add to a caster level (ArcSpellLvlMod / DivSpellLvlMod). For the list filter.
                casting = CreatureRules.IsSpellCaster(w, c) || classes.GetInt(c, "ArcSpellLvlMod", 0) > 0 || classes.GetInt(c, "DivSpellLvlMod", 0) > 0,
                // The tag on the class card, and the classes.2da label the search also finds.
                source = ProgressionRules.ClassSource(w, c),
                label = classes.Get(c, "Label"),
                restored = (int)Restoration.OfClass(classes.Get(c, "Label")),
                book = classes.Get(c, ProgressionRules.BookColumn),
                // Allowed alignments, in the order of "alignments" below.
                alignments = Alignments.Select(a => ProgressionRules.AlignmentAllowed(w, c, a.LawChaos, a.GoodEvil)).ToArray(),
                packages = Enumerable.Range(0, packages.RowCount).Where(p => packages.GetInt(p, "ClassID", -1) == c && packages.GetInt(p, "PlayerClass") == 1).ToArray(),
                defaultPackage = PackageBuilder.DefaultPackage(w, c),
                ageGroup = Rules.ForkAging.ClassGroup(w, c),   // which of a race's starting ages (1–3)
            }).ToArray(),
            alignments = Alignments.Select(a => new { lawChaos = a.LawChaos, goodEvil = a.GoodEvil, name = a.Name }).ToArray(),
            skills = Enumerable.Range(0, skills.RowCount).Where(s => ProgressionRules.SkillExists(w, s)).Select(s => new
            {
                id = s,
                name = ProgressionRules.SkillName(w, s),
                icon = skills.Get(s, "Icon").ToLowerInvariant(),
                ability = skills.Get(s, "KeyAbility"),
                untrained = skills.GetInt(s, "Untrained") == 1,
                hidden = PackageBuilder.IsHiddenSkill(w, s),
            }).ToArray(),
            feats = Enumerable.Range(0, feats.RowCount).Where(f => ProgressionRules.FeatExists(w, f)).Select(f => new
            {
                id = f,
                name = ProgressionRules.FeatName(w, f),
                icon = feats.Get(f, "ICON").ToLowerInvariant(),
                category = feats.Get(f, "TOOLSCATEGORIES"),
                kind = FeatKinds.Of(w, f, ProgressionRules.FeatName(w, f), metaFeats, featClass),
                master = feats.GetInt(f, "MASTERFEAT", -1),
            }).ToArray(),
            // Master feats group their sub-feats in the classic feat list (Weapon Focus: one row, its weapons in a popup).
            masterfeats = Enumerable.Range(0, res.TwoDA("masterfeats").RowCount).Where(m => res.TwoDA("masterfeats").Get(m, "STRREF").Length > 0).Select(m => new
            {
                id = m,
                name = Tlk(w, "masterfeats", m, "STRREF"),
                icon = res.TwoDA("masterfeats").Get(m, "ICON").ToLowerInvariant(),
                description = "",
            }).ToArray(),
            spells = Enumerable.Range(0, spells.RowCount).Where(s => spells.Get(s, "Label").Length > 0 && spells.Get(s, "Name").Length > 0).Select(s => new
            {
                id = s,
                name = ProgressionRules.SpellName(w, s),
                icon = spells.Get(s, "IconResRef").ToLowerInvariant(),
                school = spells.Get(s, "School"),
            }).ToArray(),
            packages = Enumerable.Range(0, packages.RowCount).Where(p => packages.GetInt(p, "PlayerClass") == 1 && packages.Get(p, "Name").Length > 0).Select(p => new
            {
                id = p,
                name = Tlk(w, "packages", p, "Name"),
                description = Tlk(w, "packages", p, "Description"),
                @class = packages.GetInt(p, "ClassID", -1),
            }).ToArray(),
            domains = Enumerable.Range(0, domains.RowCount).Where(d => domains.Get(d, "Label").Length > 0 && domains.Get(d, "Name").Length > 0 && Rules.ForkBooks.DomainOpen(w, d)).Select(d => new
            {
                id = d,
                name = Tlk(w, "domains", d, "Name"),
                description = DomainText(w, d),
                icon = domains.Get(d, "Icon").ToLowerInvariant(),
                feat = domains.GetInt(d, "GrantedFeat", -1),
            }).ToArray(),
            schools = Enumerable.Range(0, schools.RowCount).Where(s => schools.Get(s, "Label").Length > 0).Select(s => new
            {
                id = s,
                name = Tlk(w, "spellschools", s, "StringRef"),
                description = Tlk(w, "spellschools", s, "Description"),
            }).ToArray(),
            familiars = Associates(w, FamiliarTables.Classic),
            pnpFamiliars = Associates(w, FamiliarTables.Pnp),
            pnpFamiliarsAvailable = FamiliarTables.PnpAvailable(w),
            pnpFamiliarsDefault = !native && FamiliarTables.ForNew(w),
            companions = Associates(w, ForkCompanionTables.For(w)),
            companionTable = ForkCompanionTables.For(w),
            phenotypes = Enumerable.Range(0, Math.Min(31, phenotypes.RowCount)).Where(p => (mask & (1 << p)) != 0)
                .Select(p => new { id = p, name = Tlk(w, "phenotype", p, "Name") is { Length: > 0 } n ? n : phenotypes.Get(p, "Label") }).ToArray(),
            soundsets = Enumerable.Range(0, soundsets.RowCount).Where(s => soundsets.GetInt(s, "TYPE", -1) == 0 && soundsets.Get(s, "RESREF").Length > 0)
                .Select(s => new { id = s, name = Tlk(w, "soundset", s, "STRREF") is { Length: > 0 } n ? n : soundsets.Get(s, "LABEL"), gender = soundsets.GetInt(s, "GENDER") }).ToArray(),
            customPortraits = Ruleset.Int(w, "CHARGEN_ALLOW_CUSTOM_PORTRAITS", 1) != 0,
            recommended = Ruleset.Int(w, "CHARGEN_ENABLE_RECOMMENDED_BUTTON", 1) != 0,
            // The clothes every new character starts in, for the classic appearance screen's model (it is shown dressed: c42).
            clothing = ClothingVisual(w),
            wings = w.Resources.TwoDA("wingmodel").RowCount,
            tails = w.Resources.TwoDA("tailmodel").RowCount,
        };
    }

    /// <summary>The starting clothes' look (CharacterFactory.StartingClothes), read from the blueprint; null when missing.</summary>
    static object? ClothingVisual(World w)
    {
        var t = w.Resources.ReadGff(CharacterFactory.StartingClothes, OpenWinter.Aurora.Resources.ResType.Uti);
        if (t == null) return null;
        return new
        {
            slot = 2,
            baseItem = (int)t.GetInt("BaseItem"),
            modelParts = new[] { "ModelPart1", "ModelPart2", "ModelPart3" }.Select(f => (int)CreatureFactory.Wide(t, f)).ToArray(),
            colors = ItemFactory.ColorFields.Select(f => (int)t.GetInt(f)).ToArray(),
            armorParts = ItemFactory.ArmorPartFields.Select(f => f.Length == 0 ? 0 : (int)CreatureFactory.Wide(t, f)).ToArray(),
        };
    }

    static object[] Associates(World w, string table)
    {
        var t = w.Resources.TwoDA(table);
        return Enumerable.Range(0, t.RowCount).Where(r => t.Get(r, "BASERESREF").Length > 0)
            .Select(r => (object)new
            {
                id = r,
                name = Tlk(w, table, r, "STRREF") is { Length: > 0 } n ? n : t.Get(r, "NAME"),
                description = Tlk(w, table, r, "DESCRIPTION"),
                benefit = AssociateBenefit(w, table, r),
                levelAdj = table == ForkCompanionTables.Table ? ForkCompanionTables.LevelAdj(w, r) : 0,
                appearance = AssociateAppearance(w, t.Get(r, "BASERESREF")),
            }).ToArray();
    }

    /// <summary>What a tabletop familiar gives its master ({ kind, param, amount, name }); null for the other tables.</summary>
    static object? AssociateBenefit(World w, string table, int row) =>
        table == FamiliarTables.Pnp && FamiliarTables.MasterBonus(w, row) is var (kind, param, amount)
            ? new { kind, param, amount, name = kind == "sk" ? ProgressionRules.SkillName(w, param) : "" } : null;

    /// <summary>
    /// How a familiar or companion looks, for the wizard's 3D preview: its first-level blueprint
    /// (BASERESREF + "01", as summoning resolves it, or the bare resref) read without creating it.
    /// Null when the module has no such blueprint.
    /// </summary>
    public static object? AssociateAppearance(World w, string baseRef)
    {
        baseRef = baseRef.ToLowerInvariant();
        string resref = baseRef + "01";
        var utc = w.Resources.ReadGff(resref, OpenWinter.Aurora.Resources.ResType.Utc);
        if (utc == null) { resref = baseRef; utc = w.Resources.ReadGff(resref, OpenWinter.Aurora.Resources.ResType.Utc); }
        if (utc == null) return null;
        return new
        {
            resref,
            type = (int)utc.GetInt("Appearance_Type"),
            gender = (int)utc.GetInt("Gender"),
            phenotype = (int)utc.GetInt("Phenotype"),
            bodyParts = CreatureFactory.BodyPartFields.Select(f => (int)CreatureFactory.Wide(utc, f, 1)).ToArray(),
            colors = new[] { "Color_Skin", "Color_Hair", "Color_Tattoo1", "Color_Tattoo2" }.Select(f => (int)utc.GetInt(f)).ToArray(),
            tail = (int)utc.GetInt("Tail_New", utc.GetInt("Tail")),
            wings = (int)utc.GetInt("Wings_New", utc.GetInt("Wings")),
        };
    }

    /// <summary>
    /// Portraits for a race and gender (portraits.2da Race/Sex, not plot or inanimate): the race's own first, in row
    /// order, then the other playable races' of the same gender. The original's list for a female elf starts with
    /// the 19 installed elf portraits and goes on with others (menu capture); that the rest are the
    /// other playable races' in row order is inferred from the next row's faces.
    /// </summary>
    public static object Portraits(World w, int race, int gender)
    {
        var t = w.Resources.TwoDA("portraits");
        var races = w.Resources.TwoDA("racialtypes");
        var own = new List<object>();
        var others = new List<object>();
        var rest = new List<object>();
        for (int r = 0; r < t.RowCount; r++)
        {
            var baseRes = t.Get(r, "BaseResRef");
            int pr = t.GetInt(r, "Race", -1);
            if (baseRes.Length == 0 || pr < 0 || t.GetInt(r, "Sex", -1) != gender) continue;
            if (t.GetInt(r, "Plot") == 1 || t.Get(r, "InanimateType").Length > 0) continue;
            var entry = new { id = r, resref = "po_" + baseRes.ToLowerInvariant() };
            if (pr == race) own.Add(entry);
            else if (pr < races.RowCount && races.GetInt(pr, "PlayerRace") == 1) others.Add(entry);
            else rest.Add(entry);
        }
        // A server whose only playable races have no portraits of their own (a drow-only world: the faces all
        // belong to races it switched off) still needs a list to pick from.
        if (own.Count + others.Count == 0) others = rest;
        return new { race, gender, portraits = own.Concat(others).ToList() };
    }

    /// <summary>A domain's description, with the spells the tabletop rules give when they differ from its text (F8-78).</summary>
    static string DomainText(World w, int domain)
    {
        string text = Tlk(w, "domains", domain, "Description");
        return Spells.ForkDomainSpells.TabletopLine(w, domain) is { Length: > 0 } line ? text + "\n\n" + line : text;
    }

    /// <summary>Name and description of one entry ("feat", "spell", "skill", "class", "race", "domain", "school", "package").</summary>
    public static object Describe(World w, string kind, int id)
    {
        var (table, name, desc) = kind switch
        {
            "feat" => ("feat", "FEAT", "DESCRIPTION"),
            "spell" => ("spells", "Name", "SpellDesc"),
            "skill" => ("skills", "Name", "Description"),
            "class" => ("classes", "Name", "Description"),
            "race" => ("racialtypes", "Name", "Description"),
            "domain" => ("domains", "Name", "Description"),
            "school" => ("spellschools", "StringRef", "Description"),
            "package" => ("packages", "Name", "Description"),
            "masterfeat" => ("masterfeats", "STRREF", "DESCRIPTION"),
            _ => ("", "", ""),
        };
        if (table.Length == 0) return new { kind, id, name = "", text = "" };
        string text = kind == "domain" ? DomainText(w, id) : Tlk(w, table, id, desc);
        if (kind == "spell" && Rules.ForkPreCast.ComponentLine(w, id) is { Length: > 0 } line) text += "\n\n" + line;   // G10: the spell's components
        return new { kind, id, name = kind == "spell" ? ProgressionRules.SpellName(w, id) : Tlk(w, table, id, name), text };
    }

    /// <summary>The "plan" payload: options for the level, the choice's errors, and the resulting numbers.</summary>
    public static object Plan(World w, LevelPlan p, LevelChoice? auto = null)
    {
        var a = p.After;
        bool hasClass = p.Class >= 0 && ProgressionRules.ClassExists(w, p.Class) && a.TotalLevel > 0;
        return new
        {
            ok = p.Ok,
            errors = p.Errors.Select(e => new { code = e.Code, message = e.Message }).ToArray(),
            @class = p.Class,
            newLevel = p.NewCharacterLevel,
            newClassLevel = p.NewClassLevel,
            hitDie = p.HitDie,
            abilityIncrease = p.AbilityIncrease,
            skillPoints = new { available = p.SkillPointsAvailable, carried = p.SkillPointsCarried, gained = p.SkillPointsGained, spent = p.SkillPointsSpent, left = p.SkillPointsLeft },
            skills = p.Skills.Select(s => new { id = s.Skill, cost = s.Cost, max = s.MaxRanks, current = s.Current, classSkill = s.ClassSkill }).ToArray(),
            feats = new { general = p.GeneralFeatSlots, bonus = p.BonusFeatSlots, granted = p.GrantedFeats, generalChoices = p.GeneralFeatChoices, groups = p.PickGroups.Where(g => g.Slots > 0).Select(g => new { key = g.Key, name = g.Name, slots = g.Slots, choices = g.Choices, repeat = g.Repeat }), bonusChoices = p.BonusFeatChoices, lockedChoices = p.LockedFeatChoices.Select(l => new { feat = l.Feat, bonus = l.Bonus, why = l.Why }) },
            spells = p.Spells.Select(s => new
            {
                @class = s.Class,
                perLevel = s.PerLevel.ToDictionary(k => k.Key.ToString(), k => k.Value),
                anyLevel = s.AnyLevel,
                maxLevel = s.MaxLevel,
                advanced = s.AdvancedLearning,
                // PRC8's invocations, utterances (choices keyed by lexicon) or mysteries; absent for spells and powers.
                kind = s.PrcKnown is { } known ? Rules.PrcKnownLearning.Kind(known) : null,
                choices = s.Choices.ToDictionary(k => k.Key.ToString(), k => k.Value),
                granted = s.Granted.ToDictionary(k => k.Key.ToString(), k => k.Value),
            }).ToArray(),
            // The spellcasting class this level raises (CreatureRules.AdvancesOneClass): send castAdvance; chosen is what the engine takes when none is sent.
            // Class variants and substitution levels this level can take (fork_variant); the client sends the chosen labels in LevelChoice.Variants / SubLevel.
            variants = p.Variants.Select(v => new
            {
                label = v.Label, name = v.Name, desc = v.Desc, kind = v.Kind, level = v.Level, result = v.Result, on = v.On,
                replaces = v.Replaces.Select(r => new { slot = r.Slot, name = r.Name }), excludes = v.Excludes,
                restore = v.Restore,   // request 417: FULL / PART / NONE, "" when the table doesn't say
                source = v.Source,     // the book, as fork_variant's Source code ("" when blank)
            }).ToArray(),
            // Request 693: the class whose features this level raises: send classAdvance.
            classAdvance = p.ClassAdvanceChoices.Count > 0 ? new { choices = p.ClassAdvanceChoices, chosen = p.ClassAdvance } : null,
            castAdvance = p.CastAdvanceChoices.Count > 0 ? new { choices = p.CastAdvanceChoices, chosen = p.CastAdvance } : null,
            // A class raising one of each kind (ForkCastAdvance "2"): the divine half, sent as castAdvanceDivine (castAdvance is then the arcane half).
            castAdvanceDivine = p.CastAdvanceDivineChoices.Count > 0 ? new { choices = p.CastAdvanceDivineChoices, chosen = p.CastAdvanceDivine } : null,
            // 武术（ToB）：这一级的招式/架势名额（招式走上面 spells 那个 pick，这里只给界面显示用）
            maneuvers = new
            {
                slots = p.ManeuverSlots,
                stances = p.StanceSlots,
                maneuverSpells = p.ManeuverChoices,   // 可选招式（界面用来区分名额）
                stanceSpells = p.StanceChoices,       // 可选架势
                entries = p.ManeuverEntries.Select(e => new { spell = e.Spell, level = e.Level, stance = e.Stance, enabled = e.Enabled, why = e.Why }),
                canSwap = p.CanSwapManeuvers,
                known = p.KnownManeuvers.Select(k => new { spell = k.Spell, level = k.Level, stance = k.Stance }),
            },
            // 自发施法换法术（术士等）：可被换掉的已知法术、每环换进来的候选
            spellSwap = p.CanSwapSpells ? new
            {
                @class = p.SpellSwapClass,
                maxLevel = p.SpellSwapMaxLevel,
                known = p.SwappableSpells.Select(k => new { spell = k.Spell, level = k.Level }),
                choices = p.SwapChoices.ToDictionary(k => k.Key.ToString(), k => k.Value),
            } : null,
            // 炽念使 8、15 级：主次灵域互换（专长 id）
            mantleSwap = p.CanSwapMantles ? new { @class = p.MantleSwapClass, primary = p.MantlePrimary, secondary = p.MantleSecondary } : null,
            languages = p.Languages is { } tongues ? new
            {
                slots = tongues.Slots,
                own = tongues.Own.Select(l => new { id = l, name = ForkLanguages.Name(w, l) }),
                // Common first and marked: whoever isn't born with it should see it at once.
                // minor (fork_language column Minor): the screen folds these away under the main ones
                choices = tongues.Choices.OrderByDescending(l => l == ForkLanguages.Common(w))
                    .Select(l => new { id = l, name = ForkLanguages.Name(w, l), common = l == ForkLanguages.Common(w), minor = w.Resources.TwoDA(ForkSpeech.Table).GetInt(l, "Minor") == 1 }),
            } : null,
            // Extra spells known from a filtered list (fork_spellpick): send extraSpells, one list per entry.
            extraSpells = p.ExtraSpellPicks.Select(x => new { learnInto = x.LearnInto, count = x.Count, maxLevel = x.MaxLevel, choices = x.Choices.ToDictionary(k => k.Key.ToString(), k => k.Value) }).ToArray(),
            // Extra spell slots at chosen levels (fork_extraslot): send extraSlotClass (unless fixed) and extraSlots.
            extraSlots = p.ExtraSlots is { } xs ? new { target = xs.Target, targets = xs.Targets, @fixed = xs.Fixed, count = xs.Count, maxLevel = xs.MaxLevel, highestOnce = xs.HighestOnce } : null,
            domainCount = p.DomainCount,
            pickDomains = p.PickDomains, pickSchool = p.PickSchool, barredSchools = p.BarredSchools, pickFamiliar = p.PickFamiliar, pickCompanion = p.PickCompanion, companionLevel = p.CompanionLevel, companionRow = p.CompanionRow, companionList = p.CompanionList, companionHidden = p.CompanionHidden,
            stats = hasClass ? new
            {
                abilities = Enumerable.Range(0, 6).Select(i => CreatureRules.AbilityScore(w, a, i, baseOnly: true)).ToArray(),
                bab = CreatureRules.BaseAttackBonus(w, a),
                fortitude = CreatureRules.BaseSave(w, a, 1) + CreatureRules.Modifier(CreatureRules.AbilityScore(w, a, 2, baseOnly: true)),
                reflex = CreatureRules.BaseSave(w, a, 2) + CreatureRules.Modifier(CreatureRules.AbilityScore(w, a, 1, baseOnly: true)),
                will = CreatureRules.BaseSave(w, a, 3) + CreatureRules.Modifier(CreatureRules.AbilityScore(w, a, 4, baseOnly: true)),
            } : null,
            auto = auto?.ToJson(),
        };
    }
}
