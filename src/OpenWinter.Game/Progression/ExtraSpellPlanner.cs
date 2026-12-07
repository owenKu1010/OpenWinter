using OpenWinter.Game.Objects;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Progression;

/// <summary>
/// Level-up steps beyond a class's own spells known (fork additions, 接口 102):
/// <list type="bullet">
/// <item>fork_spellpick.2da (Class, Level, Feat, Count, ToClass, School, Descriptor, Lists, MaxLevel): at a level of
/// Class (Level empty: every level), with Feat if given, Count extra spells known for a casting class, chosen from Lists
/// (spells.2da columns; OWN or empty: the learner's own list; *: every class list), up to MaxLevel and the highest level
/// the learner casts, of one of the School letters or with one of the Descriptor bits (prc_spells.2da) when either is
/// given; optional MinLevel (the lowest spell level) and Highest (1: only spells of exactly the highest level, MaxLevel and what the learner casts taken in). A spell off the learner's list is learnt at its lowest level there and stays on the list (Hellbred, Exalted
/// Arcanist).</item>
/// <item>fork_extraslot.2da (Class, Level, Count, CountArcane, MinSpellLevel, HighestOnce): at a level of Class, Count
/// extra slots (CountArcane for an arcane class) for one casting class that casts MinSpellLevel, each at a level the
/// player picks, at most one at the highest level when HighestOnce. The first choice fixes the class (Wonderworker).
/// Request 401/402 add Feat (only with that feat) and OnlyFeatSpells 1 (a slot at exactly MinSpellLevel, for that feat's fork_spelllist spells only).</item>
/// </list>
/// </summary>
public static partial class ProgressionRules
{
    static readonly string[] AllLists = { "Bard", "Cleric", "Druid", "Paladin", "Ranger", "Wiz_Sorc" };

    /// <summary>The casting class a fork_spellpick row's spells go to: the named one, else the one this level raised, else the highest caster level.</summary>
    static int PickLearner(World w, Creature s, LevelPlan plan, string to, int raiser)
    {
        var cands = s.Classes.Where(k => k.Level > 0 && ForkSpellLists.ToMatches(w, s, to, raiser, k.Class)).Select(k => k.Class).ToList();
        if (cands.Count == 0) return -1;
        if (int.TryParse(to.Trim(), out int named)) return cands.Contains(named) ? named : -1;
        foreach (var chosen in new[] { plan.CastAdvance, plan.CastAdvanceDivine })
            if (chosen >= 0 && cands.Contains(chosen)) return chosen;
        var raised = cands.Where(k => CreatureRules.RaisedBy(w, s, raiser, k)).ToList();
        if (raised.Count > 0) cands = raised;
        return cands.OrderByDescending(k => CreatureRules.CasterLevel(w, s, k)).First();
    }

    static void PlanExtraSpells(World w, Creature s, LevelChoice ch, LevelPlan plan, CreatureClass cc)
    {
        var t = w.Resources.TwoDA("fork_spellpick");
        var spells = w.Resources.TwoDA("spells");
        var chosenAll = new HashSet<int>(ch.Spells.Values.SelectMany(l => l));
        for (int row = 0; row < t.RowCount; row++)
        {
            if (t.GetInt(row, "Class", -1) != ch.Class) continue;
            if (t.Get(row, "Level").Length > 0 && t.GetInt(row, "Level") != cc.Level) continue;
            int feat = t.GetInt(row, "Feat", -1);
            if (feat >= 0 && !s.Feats.Contains(feat)) continue;
            int count = t.GetInt(row, "Count", 1);
            if (count <= 0) continue;
            int learner = PickLearner(w, s, plan, t.Get(row, "ToClass"), ch.Class);
            if (learner < 0) continue;
            var lc = s.Classes.First(k => k.Class == learner);
            int max = MaxSpellLevel(w, learner, CreatureRules.CasterLevel(w, s, learner));
            if (t.Get(row, "MaxLevel").Length > 0) max = Math.Min(max, t.GetInt(row, "MaxLevel"));
            if (max < 0) continue;

            var tokens = t.Get(row, "Lists").Split(new[] { ' ', ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
            bool own = tokens.Length == 0 || tokens.Any(x => x.Equals("OWN", StringComparison.OrdinalIgnoreCase) || x == "*");
            var columns = tokens.Contains("*") ? AllLists : tokens.Where(x => !x.Equals("OWN", StringComparison.OrdinalIgnoreCase)).ToArray();
            var schools = t.Get(row, "School").Split(new[] { ' ', ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
            int descriptor = ForkSpellLists.Hex(t.Get(row, "Descriptor"));

            // Candidates and the level each is learnt at: the learner's own level first, else the lowest listed one.
            var level = new Dictionary<int, int>();
            if (own)
                for (int l = 0; l <= max; l++)
                    foreach (var sp in CreatureRules.ClassSpellsFor(w, s, learner, l)) level.TryAdd(sp, l);
            int levelAdd = Math.Max(0, t.GetInt(row, "LevelAdd", 0));   // request 604: an off-list spell counts that many levels higher (Eclectic Learning)
            if (columns.Length > 0)
                for (int sp = 0; sp < spells.RowCount; sp++)
                {
                    if (level.ContainsKey(sp)) continue;
                    int low = -1;
                    foreach (var col in columns)
                        if (int.TryParse(spells.Get(sp, col), out int l) && l >= 0 && (low < 0 || l < low)) low = l;
                    if (low < 0) continue;
                    int mine = CreatureRules.SpellLevelFor(w, s, learner, sp);
                    if (mine >= 0 && levelAdd > 0) continue;
                    level[sp] = mine >= 0 ? mine : low + levelAdd;
                }

            int minLevel = Math.Max(0, t.GetInt(row, "MinLevel", 0));   // request 456, 7
            // request 456, 11 (Universal Spells): AsSchool, a school letter: what is chosen counts as that school for this character
            // for good, and may be a spell of a barred school or one already known.
            string asSchool = t.Get(row, "AsSchool").Trim() is { Length: > 0 } letter && letter != "****" ? letter : "";
            bool highest = t.GetInt(row, "Highest", 0) != 0;
            var pick = new ExtraSpellPick { Row = row, LearnInto = learner, MaxLevel = max, AsSchool = asSchool };
            int available = 0;
            foreach (var (sp, l) in level.OrderBy(k => k.Value).ThenBy(k => k.Key))
            {
                if (l > max || l < minLevel || (highest && l != max) || !Spells.SpellTable.Exists(w, sp) || spells.GetInt(sp, "UserType", 1) != 1) continue;
                if (asSchool.Length == 0 && lc.KnownSpells.Any(k => k.Contains(sp)) || chosenAll.Contains(sp)) continue;
                if (!PickMatches(w, sp, schools, descriptor) || asSchool.Length == 0 && !ForkSchools.MayLearn(w, s, learner, sp)) continue;
                (pick.Choices.TryGetValue(l, out var list) ? list : pick.Choices[l] = new List<int>()).Add(sp);
                available++;
            }
            pick.Count = Math.Min(count, available);
            if (pick.Count == 0) continue;
            int index = plan.ExtraSpellPicks.Count;
            plan.ExtraSpellPicks.Add(pick);

            var picked = index < ch.ExtraSpells.Count ? ch.ExtraSpells[index] : new List<int>();
            int took = 0;
            foreach (var sp in picked)
            {
                int l = pick.Choices.FirstOrDefault(k => k.Value.Contains(sp), new(-1, new())).Key;
                if (!chosenAll.Add(sp)) { plan.Errors.Add(new("extra-spells", $"{SpellName(w, sp)} chosen twice.")); continue; }
                if (l < 0) { plan.Errors.Add(new("extra-spells", $"{SpellName(w, sp)} can't be learnt as an extra spell now.")); continue; }
                if (++took > pick.Count) continue;
                if (CreatureRules.SpellLevelFor(w, s, learner, sp) < 0) ForkSpellLists.RecordPicked(s, learner, sp, l);
                if (!lc.KnownSpells[l].Contains(sp)) lc.KnownSpells[l].Add(sp);
                if (asSchool.Length > 0) Spells.SpellTable.SetSchool(s, sp, asSchool);
            }
            if (took > pick.Count) plan.Errors.Add(new("extra-spells", $"Only {pick.Count} extra spell(s) can be learnt."));
            else if (took < pick.Count) plan.Errors.Add(new("extra-spells", $"Choose {pick.Count - took} more extra spell(s)."));
        }
        if (ch.ExtraSpells.Count > plan.ExtraSpellPicks.Count && ch.ExtraSpells.Skip(plan.ExtraSpellPicks.Count).Any(l => l.Count > 0))
            plan.Errors.Add(new("extra-spells", "No more extra spells can be learnt at this level."));
    }

    static bool PickMatches(World w, int spell, string[] schools, int descriptor)
    {
        if (schools.Length == 0 && descriptor == 0) return true;
        if (schools.Length > 0 && schools.Contains(w.Resources.TwoDA("spells").Get(spell, "School"), StringComparer.OrdinalIgnoreCase)) return true;
        if (descriptor != 0)
        {
            var p = w.Resources.TwoDA("prc_spells");
            if (spell < p.RowCount && (ForkSpellLists.Hex(p.Get(spell, "Descriptor")) & descriptor) != 0) return true;
        }
        return false;
    }

    static void PlanExtraSlots(World w, Creature s, LevelChoice ch, LevelPlan plan, CreatureClass cc)
    {
        var t = w.Resources.TwoDA("fork_extraslot");
        var rows = new List<int>();
        var granted = ForkVariants.GrantedFeats(w, s, ch.Class, cc.Level);
        for (int row = 0; row < t.RowCount; row++)
        {
            if (t.GetInt(row, "Class", -1) != ch.Class || t.Get(row, "Level").Length != 0 && t.GetInt(row, "Level") != cc.Level) continue;
            // request 401/402: Feat = only with that feat (held, or given by a variant taken now)
            if (t.GetInt(row, "Feat", -1) is >= 0 and var feat && !CreatureRules.HasFeat(w, s, feat, ignoreUses: true) && !granted.Contains(feat)) continue;
            // OnlyFeatSpells 1: a slot at exactly MinSpellLevel, kept for that feat's fork_spelllist spells, nothing for the player to choose
            if (t.GetInt(row, "OnlyFeatSpells", 0) == 1 && t.GetInt(row, "Feat", -1) is >= 0 and var only)
            {
                if (CreatureRules.IsSpellCaster(w, ch.Class) && t.GetInt(row, "MinSpellLevel") is >= 0 and <= 9 and var lv)
                    for (int i = 0; i < Math.Max(1, t.GetInt(row, "Count", 1)); i++) plan.FeatSlots.Add((ch.Class, lv, only));
                continue;
            }
            rows.Add(row);
        }
        foreach (var (fc, fl, ff) in plan.FeatSlots) ForkSpellLists.RecordFeatSlot(s, fc, fl, ff);
        if (rows.Count == 0)
        {
            if (ch.ExtraSlots.Count > 0 || ch.ExtraSlotClass >= 0) plan.Errors.Add(new("extra-slots", "This level gives no extra spell slots."));
            return;
        }
        var pick = new ExtraSlotPick { HighestOnce = rows.Any(r => t.GetInt(r, "HighestOnce") == 1) };
        plan.ExtraSlots = pick;
        int minLevel = rows.Max(r => t.GetInt(r, "MinSpellLevel"));
        int MaxOf(int k) => MaxSpellLevel(w, k, CreatureRules.CasterLevel(w, s, k));
        int fixedTo = ForkSpellLists.SlotTarget(s, ch.Class);
        if (fixedTo >= 0 && CreatureRules.ClassLevel(s, fixedTo) > 0) { pick.Fixed = true; pick.Targets.Add(fixedTo); }
        else
            pick.Targets.AddRange(s.Classes.Where(k => k.Level > 0).Select(k => k.Class)
                .Where(k => CreatureRules.IsSpellCaster(w, k) && !ForkPsionics.IsManifester(w, k) && MaxOf(k) >= minLevel)
                .OrderByDescending(k => CreatureRules.CasterLevel(w, s, k)));
        if (pick.Targets.Count == 0)
        {
            if (ch.ExtraSlots.Count > 0 || ch.ExtraSlotClass >= 0) plan.Errors.Add(new("extra-slots", "You have no spellcasting class that can take the extra spell slots."));
            return;
        }
        if (ch.ExtraSlotClass >= 0 && !pick.Targets.Contains(ch.ExtraSlotClass))
        {
            plan.Errors.Add(new("extra-slots", pick.Fixed ? "The extra spell slots already go to another class." : $"{ClassName(w, ch.ExtraSlotClass)} can't take the extra spell slots."));
            return;
        }
        pick.Target = pick.Fixed ? pick.Targets[0] : ch.ExtraSlotClass >= 0 ? ch.ExtraSlotClass : pick.Targets.Count == 1 ? pick.Targets[0] : -1;
        if (pick.Target < 0) { plan.Errors.Add(new("extra-slots", "Choose the class that gets the extra spell slots.")); return; }
        bool arcane = Classes(w).GetInt(pick.Target, "Arcane") != 0;
        pick.Count = rows.Sum(r => arcane && t.Get(r, "CountArcane").Length > 0 ? t.GetInt(r, "CountArcane") : t.GetInt(r, "Count", 1));
        pick.MaxLevel = MaxOf(pick.Target);
        var good = ch.ExtraSlots.Where(l => l >= 0 && l <= pick.MaxLevel).ToList();
        if (good.Count < ch.ExtraSlots.Count) plan.Errors.Add(new("extra-slots", $"Extra spell slots go to levels 0 to {pick.MaxLevel}."));
        if (ch.ExtraSlots.Count > pick.Count) plan.Errors.Add(new("extra-slots", $"Only {pick.Count} extra spell slot(s) at this level."));
        else if (ch.ExtraSlots.Count < pick.Count) plan.Errors.Add(new("extra-slots", $"Choose the level of {pick.Count - ch.ExtraSlots.Count} more extra spell slot(s)."));
        if (pick.HighestOnce && ForkSpellLists.ChosenSlots(s, pick.Target, pick.MaxLevel) + good.Count(l => l == pick.MaxLevel) > 1)
            plan.Errors.Add(new("extra-slots", $"Only one extra spell slot can go to your highest spell level ({pick.MaxLevel})."));
        ForkSpellLists.RecordSlots(s, ch.Class, pick.Target, good.Take(pick.Count));
    }

    /// <summary>Takes the level's extra spells known and extra slots (<see cref="LevelApplier"/>), as the plan worked them out.</summary>
    internal static ExtrasTaken ApplyExtras(World w, Creature c, LevelChoice ch, LevelPlan plan, Action<CreatureClass, int, int> learn)
    {
        var taken = new ExtrasTaken();
        for (int i = 0; i < plan.ExtraSpellPicks.Count && i < ch.ExtraSpells.Count; i++)
        {
            var pick = plan.ExtraSpellPicks[i];
            var into = c.Classes.FirstOrDefault(k => k.Class == pick.LearnInto);
            if (into == null) continue;
            foreach (var sp in ch.ExtraSpells[i].Distinct().Take(pick.Count))
            {
                int l = pick.Choices.FirstOrDefault(k => k.Value.Contains(sp), new(-1, new())).Key;
                if (l < 0) continue;
                bool had = into.KnownSpells[l].Contains(sp);   // an AsSchool pick may be a spell the class already knows: taking the level back must not forget it
                bool off = CreatureRules.SpellLevelFor(w, c, pick.LearnInto, sp) < 0;
                if (off && !had) ForkSpellLists.RecordPicked(c, pick.LearnInto, sp, l);
                if (!had) { learn(into, l, sp); taken.Spells.Add((pick.LearnInto, sp, l, off)); }
                if (pick.AsSchool.Length > 0)
                {
                    // The school the character made of it stays for good, and goes again with the level (TakeBack gives back what it was).
                    taken.Schools.Add((sp, Spells.SpellTable.ChosenSchool(c, sp) ?? ""));
                    Spells.SpellTable.SetSchool(c, sp, pick.AsSchool);
                }
            }
        }
        if (plan.ExtraSlots is { Target: >= 0 } xs)
        {
            bool first = ForkSpellLists.SlotTarget(c, ch.Class) < 0;
            var levels = ch.ExtraSlots.Where(l => l >= 0 && l <= xs.MaxLevel).Take(xs.Count).ToList();
            ForkSpellLists.RecordSlots(c, ch.Class, xs.Target, levels);
            taken.SlotClass = xs.Target; taken.SlotRaiser = ch.Class; taken.SlotFirst = first; taken.Slots.AddRange(levels);
        }
        foreach (var (fc, fl, ff) in plan.FeatSlots)
        {
            ForkSpellLists.RecordFeatSlot(c, fc, fl, ff);
            taken.FeatSlots.Add((fc, fl, ff));
        }
        return taken;
    }

    /// <summary>What a level took by fork_spellpick and fork_extraslot, written on the level's history entry so taking the level back can give it back.</summary>
    internal sealed class ExtrasTaken
    {
        public readonly List<(int Class, int Spell, int Level, bool Off)> Spells = new();
        public int SlotClass = -1, SlotRaiser = -1;
        public bool SlotFirst;
        public readonly List<int> Slots = new();
        /// <summary>Feat-only slots (fork_extraslot OnlyFeatSpells): class, spell level, feat.</summary>
        public readonly List<(int Class, int Level, int Feat)> FeatSlots = new();

        /// <summary>Spells the level made count as a school (AsSchool): the spell and the school letter it had before (empty for none).</summary>
        public readonly List<(int Spell, string Before)> Schools = new();

        public const string SchoolsField = "OwExtraSchools";
        public const string FeatSlotsField = "OwExtraFeatSlots";
        public const string SpellsField = "OwExtraSpells", SlotClassField = "OwExtraSlotClass", SlotRaiserField = "OwExtraSlotRaiser", SlotFirstField = "OwExtraSlotFirst", SlotsField = "OwExtraSlots";

        public void Write(GffStruct e)
        {
            if (Spells.Count > 0)
                e.SetString(SpellsField, string.Join(" ", Spells.Select(s => $"{s.Class}:{s.Spell}:{s.Level}:{(s.Off ? 1 : 0)}")));
            if (Schools.Count > 0) e.SetString(SchoolsField, string.Join(" ", Schools.Select(s => $"{s.Spell}:{(s.Before.Length > 0 ? s.Before : "-")}")));
            if (FeatSlots.Count > 0) e.SetString(FeatSlotsField, string.Join(" ", FeatSlots.Select(s => $"{s.Class}:{s.Level}:{s.Feat}")));
            if (Slots.Count == 0) return;
            e.SetInt(SlotClassField, SlotClass); e.SetInt(SlotRaiserField, SlotRaiser); e.SetInt(SlotFirstField, SlotFirst ? 1 : 0);
            e.SetString(SlotsField, string.Join(" ", Slots));
        }
    }
}
