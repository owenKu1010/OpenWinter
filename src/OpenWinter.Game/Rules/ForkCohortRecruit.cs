using System.Globalization;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Conversations;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Players;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Society;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The adventurer's handbook's cohort cards (6 register, 7 manage, 56 Hathran) for the client's own window (a fork
/// addition, docs/COHORT.md): what may be recruited is worked out here by PRC8's rules (prc_inc_leadersh); the doing is
/// the last step of PRC8's own handbook script, run without opening its conversation.
/// </summary>
public static class ForkCohortRecruit
{
    public const string Script = "prc_switchesc", Database = "PRCCOHORTS";
    public const string RecruitedLocal = "CohortRecruited", HathranVariable = "PRC_HATHRAN_COHORT_TYPE";

    // Stages of prc_switchesc.
    const int StageStoredConfirm = 12, StageCustomConfirm = 17, StageDeleteConfirm = 20, StageRegisterConfirm = 200;

    const int FeatLeadership = 4365, FeatEpicLeadership = 4366, FeatLegendaryCommander = 4367, FeatHathranCohort = 2571,
        FeatGatherHorde = 4612, FeatImprovedCohort = 5276, FeatEcclesiarch = 5275, FeatGreatDiplomat = 5274,
        FeatRulership = 24045, FeatMightMakesRight = 24046;
    const int ClassBarbarian = 0, ClassThrallherd = 212, ClassShadowThiefAmn = 254, ClassInvalid = 255;
    /// <summary>PRC8 recruits only the base classes (their AI works).</summary>
    const int LastClass = 10;

    /// <summary>PRC8's order of the nine alignments: law/chaos and good/evil values.</summary>
    public static readonly (int Order, int Moral)[] Alignments =
        [(85, 85), (50, 85), (15, 85), (85, 50), (50, 50), (15, 50), (85, 15), (50, 15), (15, 15)];

    // DMG table of Leadership score to cohort level, as PRC8 carries it on past 25.
    static readonly int[] LevelByScore =
        [0, 0, 1, 2, 3, 3, 4, 5, 5, 6, 7, 7, 8, 9, 10, 10, 11, 12, 12, 13, 14, 15, 15, 16, 17, 17];

    public static int LevelForScore(int score) =>
        score <= 0 || score > 70 ? 0
        : score <= 25 ? LevelByScore[score]
        : score <= 59 ? 18 + (score - 26) / 2
        : score == 60 ? 35
        : 36 + (score - 61) / 2;

    static Creature Own(Creature player) => FamiliarPossession.Own(player);

    internal static int SwitchValue(World w, string name) => Switch(w, name);

    static int Switch(World w, string name) =>
        ForkPrcSwitches.TryRead(w, name, out int v) ? v : w.Module.Locals.Ints.GetValueOrDefault(name);

    static bool Has(World w, Creature c, int feat) => CreatureRules.HasFeat(w, c, feat, ignoreUses: true);

    static int Levels(Creature c, int cls) => CreatureRules.ClassLevel(c, cls);

    // ---- PRC8's persistent locals of a player (inc_persistsql) ----

    static SqlDb? PlayerDb(World w, Creature c)
    {
        var db = c.HasPlayer ? w.System<PersistenceSystem>().ObjectDb(c) : null;
        if (db == null) return null;
        using var make = db.PrepareInternal("CREATE TABLE IF NOT EXISTS sqlocalsplayer_table " +
            "(type INTEGER, varname TEXT, value TEXT, timestamp INTEGER, PRIMARY KEY(type, varname))");
        make.Step();
        return db;
    }

    public static int PersistentInt(World w, Creature c, string name)
    {
        if (PlayerDb(w, c) is not { } db) return c.Locals.Ints.GetValueOrDefault(name);
        using var q = db.PrepareInternal("SELECT value FROM sqlocalsplayer_table WHERE type = 1 AND varname = ?1");
        q.BindText(1, name);
        return q.Step() == SQLitePCL.raw.SQLITE_ROW ? (int)q.Int(0) : 0;
    }

    static void SetPersistentInt(World w, Creature c, string name, int value)
    {
        if (PlayerDb(w, c) is not { } db) { c.Locals.Ints[name] = value; c.Locals.Touch(name); return; }
        using var q = db.PrepareInternal("INSERT OR REPLACE INTO sqlocalsplayer_table (type, varname, value, timestamp) " +
            "VALUES (1, ?1, ?2, strftime('%s','now'))");
        q.BindText(1, name);
        q.BindText(2, value.ToString(CultureInfo.InvariantCulture));
        q.Step();
    }

    // ---- the rules ----

    public static IReadOnlyList<Creature> Cohorts(World w, Creature pc) =>
        w.AllObjects.OfType<Creature>().Where(c => !c.IsDestroyed && !c.IsPC && c.Master == pc.Id
            && c.AssociateType == AssociateService.Henchman
            && c.Tag.Equals(ForkCohortTalk.CohortTag, StringComparison.OrdinalIgnoreCase)).ToList();

    public static int MaxCohorts(World w, Creature pc)
    {
        int n = 0;
        if (Levels(pc, ClassThrallherd) == 0)
        {
            if (Has(w, pc, FeatLeadership)) n++;
            if (Has(w, pc, FeatLegendaryCommander)) n++;
        }
        else if (Switch(w, "PRC_THRALLHERD_LEADERSHIP") != 0)
            n += Levels(pc, ClassThrallherd) > 9 ? 2 : 1;
        if (Has(w, pc, FeatHathranCohort)) n++;
        if (Has(w, pc, FeatGatherHorde) && Switch(w, "PRC_ORC_WARLORD_COHORT") != 0) n++;
        return n + Switch(w, "PRC_BONUS_COHORTS");
    }

    /// <summary>PRC8's GetECL.</summary>
    public static int Ecl(World w, Creature pc)
    {
        int level = pc.TotalLevel;
        if (Switch(w, "PRC_ECL_USES_XP_NOT_HD") != 0 && pc.HasPlayer)
            level = (int)(0.5 + Math.Sqrt(0.25 + pc.Experience / 500.0));
        var ecl = w.Resources.TwoDA("ECL");
        if (Switch(w, "PRC_XP_USE_SIMPLE_LA") != 0) level += ecl.GetInt(pc.Race, "LA", 0);
        if (Switch(w, "PRC_XP_INCLUDE_RACIAL_HIT_DIE_IN_LA") != 0) level += ecl.GetInt(pc.Race, "RaceHD", 0);
        return level + PersistentInt(w, pc, "template_LA") - PersistentInt(w, pc, "LA_Buyoff");
    }

    public static int Score(World w, Creature pc)
    {
        int score = Ecl(w, pc) + CreatureRules.AbilityModifier(w, pc, NwRules.AbilityCha);
        if (Has(w, pc, FeatMightMakesRight)) score += CreatureRules.AbilityModifier(w, pc, NwRules.AbilityStr);
        if (Has(w, pc, FeatRulership)) score += 4;
        if (Has(w, pc, FeatEcclesiarch)) score += 2;
        if (Has(w, pc, FeatGreatDiplomat)) score += 2;
        if (Levels(pc, ClassShadowThiefAmn) >= 3) score += Levels(pc, ClassShadowThiefAmn) - 2;
        return !Has(w, pc, FeatEpicLeadership) && score > 25 ? 25 : score;
    }

    /// <summary>The level a cohort recruited now would have (PRC8's GetCohortMaxLevel).</summary>
    public static int CohortLevel(World w, Creature pc)
    {
        // Counted with the new one among them.
        int master = Ecl(w, pc), have = Cohorts(w, pc).Count + 1, bonus = Switch(w, "PRC_BONUS_COHORTS");
        if (have <= bonus) return master;
        int level = LevelForScore(Score(w, pc));
        bool thrall = Switch(w, "PRC_THRALLHERD_LEADERSHIP") != 0 && Levels(pc, ClassThrallherd) > 0;
        if (thrall && have <= bonus + 1) level = Math.Min(level, master - 1);
        else
        {
            level = Math.Min(level, master - 2);
            if (!thrall && Has(w, pc, FeatImprovedCohort)) level++;
        }
        if (level > 20 && !Has(w, pc, FeatEpicLeadership)) level = 20;
        return level;
    }

    static bool IsOrcRace(World w, int race) =>
        w.Resources.TwoDA("racialtypes").Get(race, "Label") is var label
        && label.Contains("orc", StringComparison.OrdinalIgnoreCase)
        || race is 5 or 14 || label.Contains("orog", StringComparison.OrdinalIgnoreCase)
        || label.Contains("tanarukk", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The last free place of a Hathran must go to a barbarian (or one with the feat) when none of its cohorts is one,
    /// and of an orc warlord to an orc.
    /// </summary>
    static bool ChoiceAllowed(World w, Creature pc, int race, IReadOnlyList<int> classes, bool ethran)
    {
        var mine = Cohorts(w, pc);
        bool last = mine.Count >= MaxCohorts(w, pc) - 1;
        if (Has(w, pc, FeatHathranCohort) && last && !ethran && !classes.Contains(ClassBarbarian)
            && !mine.Any(c => Has(w, c, FeatHathranCohort) || Levels(c, ClassBarbarian) > 0))
            return false;
        if (Has(w, pc, FeatGatherHorde) && Switch(w, "PRC_ORC_WARLORD_COHORT") != 0 && last && !IsOrcRace(w, race)
            && !mine.Any(c => IsOrcRace(w, c.Race)))
            return false;
        return true;
    }

    public static string Blueprint(int race, int cls, int gender) => $"prc_npc_{race}_{cls}_{gender}";

    static bool HasBlueprint(World w, int race, int cls, int gender) =>
        w.Resources.Contains(Blueprint(race, cls, gender), ResType.Utc);

    /// <summary>Why nobody can be recruited now ("" when somebody can).</summary>
    public static string RecruitError(World w, Creature pc)
    {
        if (MaxCohorts(w, pc) <= 0) return "You can't lead cohorts.";
        if (Cohorts(w, pc).Count >= MaxCohorts(w, pc)) return "You have as many cohorts as you can lead.";
        if (pc.Locals.Ints.GetValueOrDefault(RecruitedLocal) != 0) return "You have already recruited today.";
        return "";
    }

    // PRC8's menu hides "standard" (the stored ones) by the custom switch and the custom ones by the standard switch;
    // here each switch does what its name says.
    static bool CustomOff(World w) => Switch(w, "PRC_DISABLE_CUSTOM_COHORTS") != 0;
    static bool StoredOff(World w) => Switch(w, "PRC_DISABLE_STANDARD_COHORTS") != 0;

    // ---- stored cohorts (campaign database) ----

    static int StoredInt(World w, int id, string field) =>
        CampaignDatabase.Read(w, Database, $"Cohort_{id}_{field}", "", CampaignDatabase.TypeInt, v => (int)v.Int(), 0);

    static string StoredText(World w, int id, string field) =>
        CampaignDatabase.Read(w, Database, $"Cohort_{id}_{field}", "", CampaignDatabase.TypeString, v => v.Text(), "");

    static int StoredCount(World w) =>
        CampaignDatabase.Read(w, Database, "CohortCount", "", CampaignDatabase.TypeInt, v => (int)v.Int(), 0);

    public sealed record Stored(int Id, string Name, int Race, int[] Classes, int Order, int Moral, bool Ethran);

    public static List<Stored> StoredCohorts(World w)
    {
        var list = new List<Stored>();
        for (int id = 1, n = StoredCount(w); id <= n; id++)
        {
            if (StoredInt(w, id, "deleted") != 0 || StoredText(w, id, "name") is not { Length: > 0 } name) continue;
            var classes = Enumerable.Range(1, 8).Select(i => StoredInt(w, id, $"class{i}"))
                .Where(c => c != ClassInvalid).ToArray();
            list.Add(new Stored(id, name, StoredInt(w, id, "race"), classes, StoredInt(w, id, "order"),
                StoredInt(w, id, "moral"), StoredInt(w, id, "ethran") != 0));
        }
        return list;
    }

    /// <summary>Whether a stored cohort may join: not the character itself, not already following, and the rules above.</summary>
    static bool CanJoin(World w, Creature pc, Stored s) =>
        s.Name != pc.DisplayName(w.Resources.Talk)
        && !Cohorts(w, pc).Any(c => c.DisplayName(w.Resources.Talk) == s.Name)
        && ChoiceAllowed(w, pc, s.Race, s.Classes, s.Ethran);

    static bool CanRegister(World w, Creature pc) =>
        Switch(w, "PRC_DISABLE_REGISTER_COHORTS") == 0
        && StoredCohorts(w).All(s => s.Name != pc.DisplayName(w.Resources.Talk));

    // ---- doing it ----

    /// <summary>Answers prc_switchesc's confirmation <paramref name="stage"/> with yes, with no conversation on screen.</summary>
    static void PrcStep(World w, Creature pc, int stage)
    {
        if (w.Systems.OfType<ConversationService>().FirstOrDefault() is { } convo) PrcRites.CloseHandbook(convo, pc);
        pc.Locals.Strings["ChoiceValues_0"] = "1";
        pc.Locals.Ints["ChoiceValues"] = 2;   // PRC8's arrays keep their size plus one
        pc.Locals.Ints["ChoiceOffset"] = 0;
        pc.Locals.Ints["DynConv_Var"] = 1;
        pc.Locals.Ints["DynConv_Stage"] = stage;
        var ev = new EventContext();
        ev.Values["PCSpeaker"] = pc.Id;
        w.Scripts?.Run(Script, pc.Id, ev);
        pc.Locals.Strings.Remove("ChoiceValues_0");
        foreach (var name in new[] { "ChoiceValues", "ChoiceOffset", "DynConv_Var", "DynConv_Stage" }) pc.Locals.Ints.Remove(name);
    }

    static void SetLocal(Creature pc, string name, int value) { pc.Locals.Ints[name] = value; pc.Locals.Touch(name); }

    /// <summary>After the engine's own making: once a day, and the window's answer.</summary>
    static void Finish(Request r, Creature pc, Creature? made)
    {
        if (made != null) SetLocal(pc, RecruitedLocal, 1);
        Tell(r.World, r.Player, made != null ? "recruit" : "", made != null ? "" : "That can't be done.");
    }

    // ---- the window ----

    static string Text(World w, string table, int row) =>
        w.Resources.TwoDA(table).GetInt(row, "Name", -1) is >= 0 and var strref ? w.Resources.TlkString((uint)strref) : "";

    static object[] Races(World w, int level)
    {
        var t = w.Resources.TwoDA("racialtypes");
        bool racialHd = Switch(w, "PRC_XP_USE_SIMPLE_RACIAL_HD") != 0;
        var list = new List<object>();
        for (int race = 0; race < t.RowCount; race++)
        {
            if (t.GetInt(race, "PlayerRace", 0) != 1) continue;
            if (racialHd && level <= w.Resources.TwoDA("ECL").GetInt(race, "RaceHD", 0)) continue;
            var classes = Enumerable.Range(0, LastClass + 1)
                .Select(cls => new { id = cls, genders = new[] { 0, 1 }.Where(g => HasBlueprint(w, race, cls, g)).ToArray() })
                .Where(c => c.genders.Length > 0).ToArray();
            if (classes.Length > 0) list.Add(new { id = race, name = Text(w, "racialtypes", race), classes });
        }
        return list.ToArray();
    }

    static void Tell(World w, Creature player, string done = "", string error = "")
    {
        var pc = Own(player);
        int level = CohortLevel(w, pc);
        string why = RecruitError(w, pc);
        bool custom = !CustomOff(w) && why.Length == 0;
        w.Output?.Notify("cohort-recruit", pc, new
        {
            max = MaxCohorts(w, pc),
            cohorts = Cohorts(w, pc).Select(c => new { id = c.Id, name = c.DisplayName(w.Resources.Talk), level = c.TotalLevel }).ToArray(),
            score = Score(w, pc),
            level,
            why,
            canCustom = custom,
            races = custom ? Races(w, level) : [],
            classes = Enumerable.Range(0, LastClass + 1).Select(cls => new
            {
                id = cls,
                name = Text(w, "classes", cls),
                alignments = Enumerable.Range(0, Alignments.Length)
                    .Where(a => ProgressionRules.AlignmentAllowed(w, cls, Alignments[a].Order, Alignments[a].Moral)).ToArray(),
            }).ToArray(),
            canStored = !StoredOff(w) && why.Length == 0,
            stored = StoredCohorts(w).Select(s => new
            {
                id = s.Id,
                name = s.Name,
                race = Text(w, "racialtypes", s.Race),
                classes = s.Classes.Select(c => Text(w, "classes", c)).ToArray(),
                order = s.Order,
                moral = s.Moral,
                canJoin = CanJoin(w, pc, s),
            }).ToArray(),
            canRegister = CanRegister(w, pc),
            hathran = Has(w, pc, FeatHathranCohort) ? PersistentInt(w, pc, HathranVariable) : -1,
            native = ForkCohortNative.On(w),
            done,
            error,
        }, player);
    }

    static bool Ready(Request r) => r.Player.HasPlayer && ForkSystems.On(r.World, ForkCohortTalk.System);

    /// <summary>"cohort-recruit-data" {}: the handbook's cohort window asks for everything.</summary>
    [ClientRequest("cohort-recruit-data")]
    static void Data(Request r)
    {
        if (Ready(r)) Tell(r.World, r.Player);
    }

    /// <summary>"cohort-recruit-custom" { race, gender, class, alignment (0-8) }.</summary>
    [ClientRequest("cohort-recruit-custom")]
    static void Custom(Request r)
    {
        if (!Ready(r)) return;
        var w = r.World;
        var pc = Own(r.Player);
        int race = r.Int("race", -1), gender = r.Int("gender", -1), cls = r.Int("class", -1), align = r.Int("alignment", -1);
        string why = CustomOff(w) ? "That can't be done." : RecruitError(w, pc);
        if (why.Length == 0 && (race < 0 || gender is < 0 or > 1 || cls is < 0 or > LastClass || align < 0 || align >= Alignments.Length
            || w.Resources.TwoDA("racialtypes").GetInt(race, "PlayerRace", 0) != 1 || !HasBlueprint(w, race, cls, gender)
            || !ProgressionRules.AlignmentAllowed(w, cls, Alignments[align].Order, Alignments[align].Moral)
            || Switch(w, "PRC_XP_USE_SIMPLE_RACIAL_HD") != 0 && CohortLevel(w, pc) <= w.Resources.TwoDA("ECL").GetInt(race, "RaceHD", 0)))
            why = "That can't be done.";
        if (why.Length == 0 && !ChoiceAllowed(w, pc, race, [cls], false)) why = "That one can't be your last cohort.";
        if (why.Length > 0) { Tell(w, r.Player, error: why); return; }
        if (ForkCohortNative.On(w))
        {
            var made = ForkCohortNative.Custom(w, pc, race, cls, gender, Alignments[align].Order, Alignments[align].Moral,
                CohortLevel(w, pc));
            Finish(r, pc, made);
            return;
        }
        SetLocal(pc, "CustomCohortRace", race);
        SetLocal(pc, "CustomCohortClass", cls);
        SetLocal(pc, "CustomCohortGender", gender);
        SetLocal(pc, "CustomCohortOrder", Alignments[align].Order);
        SetLocal(pc, "CustomCohortMoral", Alignments[align].Moral);
        PrcStep(w, pc, StageCustomConfirm);
        foreach (var name in new[] { "CustomCohortRace", "CustomCohortClass", "CustomCohortGender", "CustomCohortOrder", "CustomCohortMoral" })
            pc.Locals.Ints.Remove(name);
        Tell(w, r.Player, done: "recruit");
    }

    /// <summary>"cohort-recruit-stored" { id }.</summary>
    [ClientRequest("cohort-recruit-stored")]
    static void RecruitStored(Request r)
    {
        if (!Ready(r)) return;
        var w = r.World;
        var pc = Own(r.Player);
        var s = StoredCohorts(w).FirstOrDefault(s => s.Id == r.Int("id", -1));
        string why = StoredOff(w) || s == null || !CanJoin(w, pc, s) ? "That can't be done." : RecruitError(w, pc);
        if (why.Length > 0) { Tell(w, r.Player, error: why); return; }
        if (ForkCohortNative.On(w)) { Finish(r, pc, ForkCohortNative.Stored(w, pc, s!.Id, CohortLevel(w, pc))); return; }
        SetLocal(pc, "CohortID", s!.Id);
        PrcStep(w, pc, StageStoredConfirm);
        pc.Locals.Ints.Remove("CohortID");
        Tell(w, r.Player, done: "recruit");
    }

    /// <summary>"cohort-stored-delete" { id }: forgets a registered cohort. The window asks "are you sure" first.</summary>
    [ClientRequest("cohort-stored-delete")]
    static void Forget(Request r)
    {
        if (!Ready(r)) return;
        var w = r.World;
        var pc = Own(r.Player);
        int id = r.Int("id", -1);
        if (!StoredCohorts(w).Any(s => s.Id == id)) { Tell(w, r.Player, error: "That can't be done."); return; }
        if (ForkCohortNative.On(w)) ForkCohortNative.Forget(w, id);
        else
        {
            SetLocal(pc, "CohortID", id);
            PrcStep(w, pc, StageDeleteConfirm);
            pc.Locals.Ints.Remove("CohortID");
        }
        Tell(w, r.Player, done: "delete");
    }

    /// <summary>
    /// "cohort-register" {}: PRC8 takes the character to level 40, stores it once every level is taken, and gives the
    /// experience back. The window says so and asks first.
    /// </summary>
    [ClientRequest("cohort-register")]
    static void Register(Request r)
    {
        if (!Ready(r)) return;
        var w = r.World;
        var pc = Own(r.Player);
        if (!CanRegister(w, pc) || pc.InCombat) { Tell(w, r.Player, error: "That can't be done."); return; }
        if (!ForkCohortNative.On(w)) PrcStep(w, pc, StageRegisterConfirm);
        else if (!ForkCohortNative.Register(w, pc)) { Tell(w, r.Player, error: "That can't be done."); return; }
        Tell(w, r.Player, done: "register");
    }

    /// <summary>"cohort-hathran" { type: 0 barbarian, 1 the other }: the Hathran's kind of cohort.</summary>
    [ClientRequest("cohort-hathran")]
    static void Hathran(Request r)
    {
        if (!Ready(r)) return;
        var w = r.World;
        var pc = Own(r.Player);
        int type = r.Int("type", -1);
        if (!Has(w, pc, FeatHathranCohort) || type is < 0 or > 1) { Tell(w, r.Player, error: "That can't be done."); return; }
        SetPersistentInt(w, pc, HathranVariable, type);
        Tell(w, r.Player, done: "hathran");
    }
}
