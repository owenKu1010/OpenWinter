using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Progression;

/// <summary>
/// Fills in a level from a class package (packages.2da: Attribute, Domain1/2, School, Associate and
/// the SkillPref2DA / FeatPref2DA / SpellPref2DA preference lists): the "Recommended" choices of the
/// character wizard, and how LevelUpHenchman levels NPCs.
/// </summary>
public static class PackageBuilder
{
    /// <summary>
    /// Whether a class may use a package: one of its own (packages.2da ClassID), or its classes.2da default even when
    /// that is another class's (PRC gives many classes no package of their own: Samurai uses the monk's).
    /// </summary>
    public static bool Fits(World w, int package, int cls)
    {
        var packages = w.Resources.TwoDA("packages");
        return package >= 0 && package < packages.RowCount && (packages.GetInt(package, "ClassID", -1) == cls || package == DefaultPackage(w, cls));
    }

    /// <summary>The package a class uses by default (classes.2da Package), or -1.</summary>
    public static int DefaultPackage(World w, int cls) => w.Resources.TwoDA("classes").GetInt(cls, "Package", -1);

    /// <summary>
    /// Completes a level choice from a package. Parts the caller already chose (ability, skills, feats,
    /// spells, domains, school) are kept; empty parts are filled. The result is legal when any legal
    /// choice exists (check with <see cref="ProgressionRules.Plan"/>).
    /// </summary>
    public static LevelChoice Complete(World w, Creature c, LevelChoice partial, bool player = true, bool fillSkills = true, bool fillFeats = true, bool fillSpells = true)
    {
        var ch = partial.Copy();
        int cls = ch.Class;
        var packages = w.Resources.TwoDA("packages");
        int pkg = Fits(w, ch.Package, cls) ? ch.Package
            : c.StartingPackage != 255 && Fits(w, c.StartingPackage, cls) ? c.StartingPackage
            : DefaultPackage(w, cls);
        ch.Package = pkg;
        bool prc = player && PrcRecommend.Applies(w);

        var plan = ProgressionRules.Plan(w, c, ch, player, checkVariables: player);
        if (plan.AbilityIncrease && ch.Ability < 0)
        {
            int a = NwRules.AbilityFromLabel(packages.Get(pkg, "Attribute"));
            if (a < 0) a = NwRules.AbilityFromLabel(w.Resources.TwoDA("classes").Get(cls, "PrimaryAbil"));
            ch.Ability = a >= 0 ? a : NwRules.AbilityStr;
        }
        var domains = w.Resources.TwoDA("domains");
        if (plan.PickDomains && (ch.Domain1 < 0 || ch.Domain2 < 0 || ch.Domain1 == ch.Domain2 || Rules.ForkRaceDomain.Error(w, c, ch.Domain1, ch.Domain2) != null))
        {
            var valid = Enumerable.Range(0, domains.RowCount).Where(d => domains.Get(d, "Label").Length > 0 && domains.Get(d, "Name").Length > 0).ToList();
            int d1 = packages.GetInt(pkg, "Domain1", -1), d2 = packages.GetInt(pkg, "Domain2", -1);
            if (!valid.Contains(d1)) d1 = valid.FirstOrDefault(-1);
            if (!valid.Contains(d2) || d2 == d1) d2 = valid.FirstOrDefault(d => d != d1, -1);
            (ch.Domain1, ch.Domain2) = Rules.ForkRaceDomain.Pick(w, c.Race, valid, d1, d2, ch.Domain1, ch.Domain2, c.Deity);
        }
        if (plan.PickSchool && ch.School < 0) ch.School = Math.Max(0, packages.GetInt(pkg, "School", 0));
        if (plan.PickSchool && ch.Barred.Count == 0) ch.Barred = Rules.ForkSchools.DefaultBarred(w, ch.School);

        if (fillSkills && ch.Skills.Count == 0)
        {
            plan = ProgressionRules.Plan(w, c, ch, player, checkVariables: player);
            int points = plan.SkillPointsAvailable;
            var order = PrefList(w, packages.Get(pkg, "SkillPref2DA"), "SKILLINDEX").ToList();
            if (prc) order.InsertRange(0, PrcRecommend.FirstSkills(cls));
            // Then the class skills, then anything else, so points aren't left over when the list runs out.
            order.AddRange(plan.Skills.Where(o => o.ClassSkill).Select(o => o.Skill));
            foreach (var sk in order.Distinct())
            {
                var opt = plan.Skills.FirstOrDefault(o => o.Skill == sk);
                if (opt == null || IsHiddenSkill(w, sk)) continue;
                int ranks = Math.Min(opt.MaxRanks - opt.Current, points / opt.Cost);
                if (ranks <= 0) continue;
                ch.Skills[sk] = ranks;
                points -= ranks * opt.Cost;
            }
        }

        if (fillFeats && ch.Feats.Count == 0)
        {
            var prefs = PrefList(w, packages.Get(pkg, "FeatPref2DA"), "FeatIndex").ToList();
            // A level that asks for one of a group (a school to give up) gets that first; the rest fills around it.
            plan = ProgressionRules.Plan(w, c, ch, player, checkVariables: player);
            // The caster level and spell level the character has after this level (prestige advancement left out:
            // a feat it would allow is only left to the player).
            var (casterLevel, spellLevel, markers0, auras0, dexterity0) = PrcRecommend.Inputs(w, c, cls, plan.NewClassLevel);
            var markers = prc ? markers0 : null;
            var auras = prc ? auras0 : default;
            int dexterity = prc ? dexterity0 : int.MaxValue;
            var group = Rules.ForkIncantatrix.PickOne(w, ch.Class, plan.NewClassLevel);
            if (group.Count > 0 && group.FirstOrDefault(plan.BonusFeatChoices.Contains, -1) is >= 0 and var required) ch.Feats.Add(required);
            // A psion's discipline (the fork's own psionics): the package's preferred one, else the first; never two.
            var disciplines = Rules.ForkPsionics.Disciplines(w, ch.Class);
            if (plan.Errors.Any(e => e.Message == "Choose a discipline."))
            {
                int first = prefs.Concat(disciplines).FirstOrDefault(f => disciplines.Contains(f) && plan.BonusFeatChoices.Contains(f), -1);
                if (first >= 0) ch.Feats.Add(first);
            }
            for (int guard = 0; guard < 16; guard++)
            {
                plan = ProgressionRules.Plan(w, c, ch, player, checkVariables: player);
                var open = plan.Errors.Where(e => e.Code == "feats-unspent").ToList();
                if (open.Count == 0) break;
                // A group of picks of its own (fork_pick) is filled from its list.
                var group2 = plan.PickGroups.FirstOrDefault(g => g.Used < g.Slots && (g.Repeat > 0 ? g.Choices.Count > 0 : g.Choices.Any(f => !ch.Feats.Contains(f))));
                // Request 699: the level's repeat pick goes to one held already.
                if (group2 is { Repeat: 2, Slots: >= 2, Repeats: 0 }
                    && group2.Choices.FirstOrDefault(f => c.Feats.Contains(f) || ch.Feats.Contains(f), -1) is >= 0 and var boost) { ch.Feats.Add(boost); continue; }
                bool bonusOpen = open.Any(e => e.Message.Contains("bonus"));
                var choices = group2?.Choices ?? (bonusOpen ? plan.BonusFeatChoices : plan.GeneralFeatChoices);
                int pick = -1;
                if (prc && group2 == null)
                {
                    var owned = c.Feats.Concat(ch.Feats).ToHashSet();
                    var weighed = choices.Select(f => (Feat: f, Weight: PrcRecommend.Weigh(cls, plan.NewClassLevel, f, owned, casterLevel, auras, dexterity, spellLevel, markers))).ToList();
                    choices = weighed.Where(x => x.Weight >= 0 && !disciplines.Contains(x.Feat)).Select(x => x.Feat).ToList();
                    pick = weighed.Where(x => x.Weight > 0 && !ch.Feats.Contains(x.Feat) && !disciplines.Contains(x.Feat)).Select(x => x.Feat).FirstOrDefault(-1);
                }
                if (pick < 0) pick = prefs.FirstOrDefault(f => choices.Contains(f) && !ch.Feats.Contains(f) && !disciplines.Contains(f), -1);
                if (pick < 0) pick = choices.FirstOrDefault(f => !ch.Feats.Contains(f) && !disciplines.Contains(f), -1);
                if (pick < 0) break;
                ch.Feats.Add(pick);
            }
        }

        if (fillSpells && ch.Spells.Count == 0)
        {
            plan = ProgressionRules.Plan(w, c, ch, player, checkVariables: player);
            var prefs = PrefList(w, packages.Get(pkg, "SpellPref2DA"), "SpellIndex").ToList();
            // Only spells on the package's list, in its order (nwserver, parity suite package_spell_picks: a sorcerer
            // stays at the list's four cantrips). A spellbook takes them from the levels it could cast before this
            // level: a wizard learns 1st-level spells at wizard 3 and its first 5th-level ones at wizard 10.
            // A PRC class on another class's package, or with no spell list, has nothing to follow: any spell it may learn fills what is left.
            bool noList = prc && (prefs.Count == 0 || packages.GetInt(pkg, "ClassID", -1) != cls) && !Rules.ManeuverLearning.Applies(w, cls);
            // A player's recommended choice has to be one the level-up accepts: where the list runs out (four
            // cantrips for a sorcerer or bard whose table gives more), any other spell it may learn fills the rest.
            bool fill = noList || (player && !Rules.ManeuverLearning.Applies(w, cls));
            foreach (var pick in plan.Spells.Where(p => p.Class == cls))
            {
                foreach (var (lvl, n) in pick.PerLevel)
                {
                    var options = pick.Choices.GetValueOrDefault(lvl) ?? new List<int>();
                    var chosen = prefs.Where(options.Contains).Distinct().Take(n).ToList();
                    if (fill) chosen.AddRange(options.Except(chosen).Take(n - chosen.Count).ToList());
                    if (chosen.Count > 0) ch.Spells[lvl] = chosen;
                }
                if (pick.AnyLevel > 0)
                {
                    // Psionic powers (LearnInto set) already list only the levels the manifester can reach; the class
                    // has no spell table, so the spellbook rule would leave nothing and the level-up be refused.
                    int maxLevel = pick.LearnInto >= 0 || plan.NewClassLevel <= 1
                        ? pick.MaxLevel : ProgressionRules.MaxSpellLevel(w, cls, plan.NewClassLevel - 1);
                    var all = pick.Choices.Where(k => k.Key <= maxLevel).SelectMany(k => k.Value.Select(sp => (Level: k.Key, Spell: sp))).ToList();
                    var chosen = prefs.SelectMany(sp => all.Where(x => x.Spell == sp)).Distinct().Take(pick.AnyLevel).ToList();
                    if (fill) chosen.AddRange(all.Except(chosen).Take(pick.AnyLevel - chosen.Count).ToList());
                    // A short list below the new level (PRC8's assassin knows few 1st-level spells) is topped up from the
                    // levels the class reaches now, or the level-up is refused for picks it couldn't make.
                    if (fill && chosen.Count < pick.AnyLevel)
                        chosen.AddRange(pick.Choices.Where(k => k.Key > maxLevel && k.Key <= pick.MaxLevel)
                            .SelectMany(k => k.Value.Select(sp => (Level: k.Key, Spell: sp))).Take(pick.AnyLevel - chosen.Count).ToList());
                    foreach (var (lvl, sp) in chosen)
                        (ch.Spells.TryGetValue(lvl, out var l) ? l : ch.Spells[lvl] = new List<int>()).Add(sp);
                }
            }
        }

        if (prc && fillSpells && ch.Spells.Count == 0) FillManeuvers(w, c, ch, player);

        if ((ch.Familiar < 0 || ch.Companion < 0) && packages.GetInt(pkg, "Associate", -1) is int assoc and >= 0)
        {
            plan = ProgressionRules.Plan(w, c, ch, player, checkVariables: player);
            // One the character already has stays (LevelApplier keeps it while the choice is left at -1).
            if (plan.PickFamiliar && ch.Familiar < 0 && !c.Feats.Contains(NwRules.FeatSummonFamiliar))
            {
                // The table the level will be applied with (LevelApplier): the player's shown one for a new familiar.
                // packages.2da's Associate is a row of the classic hen_familiar; in prc_familiar that row is another animal.
                bool pnp = FamiliarTables.Rule(w, c, ch);
                ch.Familiar = !pnp && FamiliarTables.Valid(w, false, assoc) ? assoc : FamiliarTables.Default(w, pnp);
            }
            if (plan.PickCompanion && ch.Companion < 0 && !c.Feats.Contains(NwRules.FeatAnimalCompanion))
                ch.Companion = plan.CompanionRow >= 0 ? plan.CompanionRow       // F8-74: within what the variants allow
                    : plan.CompanionOffered(assoc) && Rules.ForkCompanionTables.Allowed(w, assoc, plan.CompanionLevel) ? assoc
                    : Rules.ForkCompanionTables.Default(w, plan.CompanionOffered);
        }
        return ch;
    }

    /// <summary>Picks a martial adept's maneuvers and stances in list order; each pick can open others of its discipline.</summary>
    static void FillManeuvers(World w, Creature c, LevelChoice ch, bool player)
    {
        if (!Rules.ManeuverLearning.Applies(w, ch.Class)) return;
        for (int guard = 0; guard < 40; guard++)
        {
            var plan = ProgressionRules.Plan(w, c, ch, player, checkVariables: player);
            var picked = ch.Spells.Values.SelectMany(x => x).ToHashSet();
            int stances = picked.Count(s => Rules.ManeuverLearning.IsStanceSpell(w, ch.Class, s));
            bool stance = picked.Count - stances >= plan.ManeuverSlots;
            if (stance && stances >= plan.StanceSlots) return;
            int pick = (stance ? plan.StanceChoices : plan.ManeuverChoices).FirstOrDefault(s => !picked.Contains(s), -1);
            if (pick < 0 || Rules.ManeuverLearning.Entry(w, ch.Class, pick) is not { } entry) return;
            (ch.Spells.TryGetValue(entry.Level, out var list) ? list : ch.Spells[entry.Level] = new List<int>()).Add(pick);
        }
    }

    /// <summary>Placeholder rows modules leave in skills.2da ("{Not Used}" names) that the original's sheet hides.</summary>
    public static bool IsHiddenSkill(World w, int skill)
    {
        var name = ProgressionRules.SkillName(w, skill);
        return name.Length == 0 || name.StartsWith('{');
    }

    static IEnumerable<int> PrefList(World w, string table, string column)
    {
        if (table.Length == 0) yield break;
        var t = w.Resources.TwoDA(table.ToLowerInvariant());
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, column, -1) is int v and >= 0) yield return v;
    }

    /// <summary>
    /// LevelUpHenchman: one more level for an NPC, chosen from its package (nPackage, else its
    /// starting package, else the class default). Returns the new total level, or 0.
    /// </summary>
    public static int LevelUpNpc(World w, Creature c, int cls, int package, bool readyAllSpells, bool checkVariables = true)
    {
        CreatureRules.EnsureInit(w, c);
        if (cls == NwRules.ClassInvalid || cls < 0)
        {
            var main = c.Classes.OrderByDescending(k => k.Level).FirstOrDefault();
            if (main == null) return 0;
            cls = main.Class;
        }
        var ch = Complete(w, c, new LevelChoice { Class = cls, Package = package == 255 ? -1 : package }, player: false);
        // cls_pres_* VAR rows bar NPCs too (nwserver, parity suite prog_prereq: an unset variable that must be 1).
        var plan = ProgressionRules.Plan(w, c, ch, player: false, checkVariables: checkVariables);
        // Class errors (no such class, maximum level, alignment) stop the level; unfillable picks don't.
        if (plan.Errors.Any(e => e.Code is "class" or "alignment" or "prereq")) return 0;
        LevelApplier.Apply(w, c, ch, plan, ProgressionRules.HitDie(w, cls));
        if (!c.IsPC) PrepareSpells(w, c, cls, ch.Package);
        if (readyAllSpells) CreatureRules.RestoreSpells(w, c);
        return c.TotalLevel;
    }

    /// <summary>
    /// Fills a preparing class's empty slots from its package's list: what is already prepared stays, and each empty
    /// slot takes the spell prepared least often, the earliest on the list first. A spellbook offers only the spells in
    /// it, and a repeat gives way to a spell not prepared yet. Nothing is ready until the creature rests (nwserver,
    /// parity suite package_memorized; the original picks a wizard's repeats at random).
    /// </summary>
    static void PrepareSpells(World w, Creature c, int cls, int package)
    {
        int index = CreatureRules.ClassIndex(c, cls);
        if (index < 0 || !CreatureRules.MemorizesSpells(w, cls)) return;
        bool book = ProgressionRules.HasSpellbook(w, cls);
        var cc = c.Classes[index];
        var prefs = PrefList(w, w.Resources.TwoDA("packages").Get(package, "SpellPref2DA"), "SpellIndex").Distinct().ToList();
        for (int lvl = 0; lvl < 10; lvl++)
        {
            int slots = CreatureRules.SpellSlots(w, c, cls, lvl);
            var options = prefs.Where(s => CreatureRules.SpellLevelForClass(w, cls, s) == lvl && (!book || cc.KnownSpells[lvl].Contains(s))).ToList();
            if (slots <= 0 || options.Count == 0) continue;
            var list = cc.Memorized[lvl];
            int Count(int spell) => list.Count(m => m.Spell == spell);
            for (int i = list.Count - 1; i >= 0; i--)
                if (Count(list[i].Spell) > 1 && options.Any(s => Count(s) == 0)) list[i] = (options.First(s => Count(s) == 0), 0, false);
            for (int i = 0; i < slots; i++)
            {
                if (i < list.Count && list[i].Spell >= 0) continue;
                var pick = (options.MinBy(Count), 0, false);
                if (i < list.Count) list[i] = pick; else list.Add(pick);
            }
        }
    }
}
