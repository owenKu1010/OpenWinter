using System.Text.Json;
using System.Text.Json.Nodes;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Class planner, step 1 (职业规划器规格.md §4.2–4.3): working out a plan on copies, targets, saving.</summary>
public class ClassPlannerTests
{
    const int Wizard = 10, PaleMaster = 34, Fighter = 4, WeaponMaster = 33;

    static Creature Existing(World w, int cls)
    {
        var n = ProgressionTests.Spec(w, 6, cls);
        n.GoodEvil = 20;
        var result = CharacterFactory.Build(w, n);
        Assert.True(result.Ok, string.Join("; ", result.Errors));
        var c = w.Creatures.FromTemplate(Gff.Read(Gff.Write(result.Bic!, "BIC ")));
        w.Register(c);
        return c;
    }

    /// <summary>Gives the character the single feats the class asks for (the package doesn't aim for them).</summary>
    static Creature WithFeatsFor(World w, Creature c, int cls)
    {
        foreach (var p in ProgressionRules.Prerequisites(w, c, cls).Where(p => p.Type == "FEAT" && !p.Met))
            c.Feats.Add(int.Parse(p.Param1));
        return c;
    }

    /// <summary>Package choices for a run of classes, laid out on copies (the way a player would fill a plan).</summary>
    static List<LevelChoice> Choices(World w, Creature start, params int[] classes)
    {
        var list = new List<LevelChoice>();
        var cur = start;
        foreach (int cls in classes)
        {
            var ch = PackageBuilder.Complete(w, cur, new LevelChoice { Class = cls }, player: false);
            list.Add(ch);
            cur = ProgressionRules.Plan(w, cur, ch, player: false, checkVariables: false).After;
        }
        return list;
    }

    static ClassRef Ref(World w, int row) => new(row, w.Resources.TwoDA("classes").Get(row, "Label"));

    static int[] Run(params (int Class, int Levels)[] path) => path.SelectMany(p => Enumerable.Repeat(p.Class, p.Levels)).ToArray();

    [DataFact]
    public void AWizardPlanFindsTheFirstPaleMasterLevelAndLeavesTheCharacterAlone()
    {
        var w = new World(TestData.Module);
        var pc = WithFeatsFor(w, Existing(w, Wizard), PaleMaster);
        int xp = pc.Experience, feats = pc.Feats.Count;
        var (start, points) = ClassPlanner.FromExisting(pc);
        var levels = Choices(w, start, Run((Wizard, 4), (PaleMaster, 3)));

        var r = ClassPlanner.Run(w, start, points, levels, [Ref(w, PaleMaster)], selected: 4, player: false);

        Assert.Equal(7, r.Levels.Count);
        Assert.All(r.Levels, l => Assert.True(l.Ok, string.Join("; ", l.Errors)));
        Assert.Equal(Enumerable.Range(2, 7), r.Levels.Select(l => l.CharacterLevel));
        Assert.NotNull(r.Levels[4].Plan);
        Assert.Null(r.Levels[3].Plan);
        Assert.Equal(8, r.End.TotalLevel);
        var t = Assert.Single(r.Targets);
        Assert.False(t.LabelMismatch);
        Assert.Equal(6, t.EarliestLevel);  // wizard 5 casts 3rd-level arcane spells
        Assert.Empty(t.MissingAtEnd);
        // The real character wasn't touched.
        Assert.Equal(1, pc.TotalLevel);
        Assert.Equal(xp, pc.Experience);
        Assert.Equal(feats, pc.Feats.Count);
    }

    [DataFact]
    public void ABrokenLevelIsKeptAndTheLevelsAfterItAreMarked()
    {
        var w = new World(TestData.Module);
        var (start, points) = ClassPlanner.FromExisting(Existing(w, Wizard));
        var levels = Choices(w, start, Run((Wizard, 3)));
        levels.Insert(0, new LevelChoice { Class = PaleMaster });

        var r = ClassPlanner.Run(w, start, points, levels, [Ref(w, PaleMaster)], player: false);

        Assert.False(r.Levels[0].Ok);
        Assert.False(r.Levels[0].AfterBrokenLevel);
        Assert.Equal(PaleMaster, r.Levels[0].Class);
        Assert.All(r.Levels.Skip(1), l => Assert.True(l.AfterBrokenLevel));
        // Not reachable without the broken level: the earliest level isn't claimed from states built on it.
        Assert.Equal(-1, r.Targets[0].EarliestLevel);
    }

    [DataFact]
    public void ANewCharacterPlanStartsAtLevelOne()
    {
        var w = new World(TestData.Module);
        var n = ProgressionTests.Spec(w, 6, Fighter);
        var (start, points) = ClassPlanner.FromNew(w, n);
        Assert.Equal(0, start.TotalLevel);
        var levels = Choices(w, start, Run((Fighter, 4)));

        var r = ClassPlanner.Run(w, start, points, levels, [], player: false);

        Assert.Equal(1, r.Levels[0].CharacterLevel);
        Assert.All(r.Levels, l => Assert.True(l.Ok, string.Join("; ", l.Errors)));
        Assert.Equal(4, CreatureRules.ClassLevel(r.End, Fighter));
    }

    [DataFact]
    public void APlanSavesAndReadsBackAndNoticesAChangedClassTable()
    {
        var w = new World(TestData.Module);
        var n = ProgressionTests.Spec(w, 6, Fighter);
        var (start, _) = ClassPlanner.FromNew(w, n);
        var plan = new ClassPlanFile
        {
            Name = "战士/武器大师 test", Module = "Chapter1", NewStart = n,
            Levels = Choices(w, start, Run((Fighter, 3))),
            Targets = { Ref(w, PaleMaster), new ClassRef(PaleMaster, "NotThisClass") },
        };
        string dir = Path.Combine(Path.GetTempPath(), "ow-classplans-" + Guid.NewGuid().ToString("N"));
        try
        {
            string path = ClassPlanner.Save(dir, plan);
            Assert.EndsWith(".json", path);
            Assert.Single(ClassPlanner.List(dir));
            var back = ClassPlanner.Load(path);
            Assert.NotNull(back);
            Assert.Equal(plan.Name, back!.Name);
            Assert.Equal(n.Race, back.NewStart!.Race);
            Assert.Equal(n.Abilities, back.NewStart.Abilities);
            Assert.Equal(plan.Levels.Select(l => l.Class), back.Levels.Select(l => l.Class));
            Assert.Equal(plan.Levels.Select(l => string.Join(",", l.Feats)), back.Levels.Select(l => string.Join(",", l.Feats)));
            Assert.Equal(plan.Levels.Select(l => string.Join(",", l.Skills.OrderBy(k => k.Key))), back.Levels.Select(l => string.Join(",", l.Skills.OrderBy(k => k.Key))));

            var r = ClassPlanner.Run(w, back, player: false);
            Assert.All(r.Levels, l => Assert.True(l.Ok, string.Join("; ", l.Errors)));
            Assert.False(r.Targets[0].LabelMismatch);
            Assert.True(r.Targets[1].LabelMismatch);
            Assert.Equal(-1, r.Targets[1].EarliestLevel);

            File.WriteAllText(Path.Combine(dir, "broken.json"), "{ not json");
            Assert.Null(ClassPlanner.Load(Path.Combine(dir, "broken.json")));
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    [DataFact]
    public void TargetsListEachConditionWithItsFigures()
    {
        var w = new World(TestData.Module);
        var (start, points) = ClassPlanner.FromExisting(Existing(w, Wizard));
        var levels = Choices(w, start, Run((Wizard, 2)));

        var r = ClassPlanner.Run(w, start, points, levels, [Ref(w, PaleMaster)], player: false);
        var t = r.Targets[0];
        var arcane = Assert.Single(t.Requirements, q => q.Kind == "arcane");
        Assert.Equal(3, arcane.Need);
        Assert.Equal(2, arcane.Have);  // wizard 3
        Assert.False(arcane.Met);

        r = ClassPlanner.Run(w, start, points, Choices(w, start, Run((Wizard, 4))), [Ref(w, PaleMaster)], player: false);
        Assert.True(Assert.Single(r.Targets[0].Requirements, q => q.Kind == "arcane").Met);

        // A fighter at level 1 aiming for weapon master: base attack +1 of +5, and feats it doesn't have yet.
        var (f, fp) = ClassPlanner.FromExisting(Existing(w, Fighter));
        var wm = ClassPlanner.Run(w, f, fp, [], [Ref(w, WeaponMaster)], player: false).Targets[0];
        var bab = Assert.Single(wm.Requirements, q => q.Kind == "bab");
        Assert.Equal((5, 1, false), (bab.Need, bab.Have!.Value, bab.Met!.Value));
        Assert.Contains(wm.Requirements, q => q.Kind == "skill" && q.Have is not null);
        Assert.Contains(wm.Requirements, q => q.Kind == "feat" && q.Met == false);
        // The list and the refusals come from the same check.
        Assert.Equal(wm.MissingAtEnd.Select(e => e.Message).Order(), wm.Requirements.Where(q => q.Met == false).Select(q => q.Text).Order());
    }

    /// <summary>A second-level maneuver asks for one of its discipline; the planner judges it after that pick whatever the order they were made in.</summary>
    [DataFact]
    public void AManeuverNeedingAnotherIsFineWhenItIsListedFirst()
    {
        var w = new World(TestData.Module);
        var classes = w.Resources.TwoDA("classes");
        int sword = Enumerable.Range(0, classes.RowCount).First(i => classes.Get(i, "Label").Equals("Swordsage", StringComparison.OrdinalIgnoreCase));
        if (!PrcManeuvers.Exists(w, sword) || PrcManeuvers.Budget(w, sword, 5).Known == 0) return;   // the test game data carries no PRC maneuver tables
        var (start, _) = ClassPlanner.FromExisting(Existing(w, Fighter));
        var levels = Choices(w, start, Run((sword, 5)));
        var cur = start;
        for (int i = 0; i < 4; i++) cur = ProgressionRules.Plan(w, cur, levels[i], player: false, checkVariables: false).After;
        var last = levels[4];
        var plan = ProgressionRules.Plan(w, cur, last, player: false, checkVariables: false);
        var pick = plan.Spells.FirstOrDefault(p => p.Class == sword);
        if (pick == null || plan.ManeuverSlots < 2) Assert.Fail("early 1 slots=" + plan.ManeuverSlots);   // (this class table gives no maneuvers at this level)
        var cat = PrcManeuvers.Catalog(w, sword);
        int disciplines = PrcManeuvers.AllowedDisciplines(sword);
        var known = cur.Classes.First(c => c.Class == sword).KnownSpells.SelectMany(l => l).ToHashSet();
        bool Usable(PrcManeuver m) => m.Spell >= 0 && m.Level >= 1 && m.Level <= pick.MaxLevel && (m.Discipline & disciplines) != 0 && m.Type != PrcManeuvers.TypeStance && !known.Contains(m.Spell);
        // a discipline none of whose maneuvers the character knows yet, with a maneuver that asks for one and one that asks for none
        var needing = cat.FirstOrDefault(m => Usable(m) && m.Prereq == 1 && !cat.Any(x => x.Discipline == m.Discipline && known.Contains(x.Spell)));
        if (needing.Spell <= 0) Assert.Fail("early 2 " + string.Join(",", cat.Where(Usable).Select(m => $"L{m.Level}P{m.Prereq}D{m.Discipline}")));
        var first = cat.FirstOrDefault(m => Usable(m) && m.Discipline == needing.Discipline && m.Prereq == 0);
        if (first.Spell <= 0) Assert.Fail("early 3");
        var ch = last.Copy();
        ch.Spells.Clear();
        ch.Spells[needing.Level] = [needing.Spell];                 // the dependent pick is listed before the one it needs
        if (!ch.Spells.TryGetValue(first.Level, out var l)) ch.Spells[first.Level] = l = [];
        l.Add(first.Spell);
        var again = ProgressionRules.Plan(w, cur, ch, player: false, checkVariables: false);
        Assert.DoesNotContain(again.Errors, e => e.Message.StartsWith("Prerequisite not met"));
    }

    /// <summary>For every player class, what the list marks unmet is what the engine refuses (variables left out).</summary>
    [DataFact]
    public void EveryClassListsWhatTheEngineRefuses()
    {
        var w = new World(TestData.Module);
        var (start, _) = ClassPlanner.FromExisting(Existing(w, Wizard));
        var wrong = new List<string>();
        int seen = 0;
        for (int cls = 0; cls < w.Resources.TwoDA("classes").RowCount; cls++)
        {
            if (!ProgressionRules.IsPlayerClass(w, cls)) continue;
            seen++;
            var list = ClassPlanner.Requirements(w, start, cls);
            var refused = ProgressionRules.ClassErrors(w, start, cls, true, checkVariables: false).Select(e => e.Message).ToList();
            var missing = refused.Except(list.Where(q => q.Met == false).Select(q => q.Text)).ToList();
            // PRC's spell-level variables are listed from the copy though the refusals leave variables out.
            var extra = list.Where(q => q.Met == false && !refused.Contains(q.Text) && q.Kind is not ("arcane" or "divine" or "spell")).Select(q => q.Text).ToList();
            if (missing.Count + extra.Count > 0) wrong.Add($"{cls}: missing [{string.Join(" | ", missing)}] extra [{string.Join(" | ", extra)}]");
        }
        Assert.True(seen > 10);
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {seen}: " + string.Join("\n", wrong.Take(10)));
    }

    sealed class Output : IWorldOutput
    {
        public readonly List<(string Kind, JsonElement Data)> Notes = new();
        public void Speak(GameObject speaker, string text, int volume) { }
        public void PlayAnimation(GameObject o, int animation, float speed, float duration) { }
        public void SendMessage(Creature pc, string text) { }
        public void FloatingText(Creature over, string text, bool toFaction) { }
        public void Notify(string kind, GameObject? subject, object data, Creature? player = null) => Notes.Add((kind, JsonSerializer.SerializeToElement(data)));
    }

    static JsonElement Ask(World w, Creature? player, object data) =>
        JsonSerializer.SerializeToElement(ClassPlanRequests.Answer(w, player, JsonSerializer.SerializeToElement(data)));

    static JsonNode PlanJson(ClassPlanFile p) => p.ToJson();

    [DataFact]
    public void TheRequestSendsALineALevelAndTheSelectedLevelsOptions()
    {
        var w = new World(TestData.Module);
        var o = new Output();
        w.Output = o;
        var pc = WithFeatsFor(w, Existing(w, Wizard), PaleMaster);
        var (start, _) = ClassPlanner.FromExisting(pc);
        var plan = new ClassPlanFile
        {
            Name = "pale", ExistingName = "Testa", ExistingLevel = 1,
            Levels = Choices(w, start, Run((Wizard, 4), (PaleMaster, 3))),
            Targets = { Ref(w, PaleMaster) },
        };

        Assert.True(ClientRequests.Handle(w, pc, "classplan", JsonSerializer.Serialize(new { plan = PlanJson(plan), selected = 4 })));
        var r = Assert.Single(o.Notes, n => n.Kind == "classplan-result").Data;
        Assert.Equal(7, r.GetProperty("levels").GetArrayLength());
        Assert.Equal(6, r.GetProperty("levels")[4].GetProperty("level").GetInt32());
        Assert.Equal(PaleMaster, r.GetProperty("plan").GetProperty("class").GetInt32());
        Assert.Contains(r.GetProperty("classes").EnumerateArray(), c => c.GetProperty("id").GetInt32() == PaleMaster && c.GetProperty("available").GetBoolean());
        Assert.Equal(6, r.GetProperty("targets")[0].GetProperty("earliestLevel").GetInt32());
        Assert.Contains(r.GetProperty("targets")[0].GetProperty("requirements").EnumerateArray(), q => q.GetProperty("kind").GetString() == "arcane" && q.GetProperty("met").GetBoolean());
        Assert.Equal(8, r.GetProperty("end").GetProperty("level").GetInt32());
        Assert.Equal(1, r.GetProperty("start").GetProperty("level").GetInt32());
        Assert.Equal(1, pc.TotalLevel);

        // The level after the last: the classes from the end state, no options.
        var next = Ask(w, pc, new { plan = PlanJson(plan), selected = 7 });
        Assert.Equal(JsonValueKind.Null, next.GetProperty("plan").ValueKind);
        Assert.Contains(next.GetProperty("classes").EnumerateArray(), c => c.GetProperty("id").GetInt32() == PaleMaster && c.GetProperty("level").GetInt32() == 3);
        // Out of range: nothing selected.
        var far = Ask(w, pc, new { plan = PlanJson(plan), selected = 99 });
        Assert.Equal(-1, far.GetProperty("selected").GetInt32());
        Assert.Equal(JsonValueKind.Null, far.GetProperty("classes").ValueKind);
    }

    [DataFact]
    public void TheRequestFillsTheSelectedLevelFromThePackageOnANewCharacter()
    {
        var w = new World(TestData.Module);
        var n = ProgressionTests.Spec(w, 6, Fighter);
        var plan = new ClassPlanFile { Name = "f", NewStart = n, Levels = { new LevelChoice { Class = Fighter }, new LevelChoice { Class = Fighter } } };

        var bare = Ask(w, null, new { plan = PlanJson(plan), selected = 0 });
        Assert.False(bare.GetProperty("levels")[0].GetProperty("ok").GetBoolean());
        var r = Ask(w, null, new { plan = PlanJson(plan), selected = 0, auto = true });
        Assert.True(r.GetProperty("levels")[0].GetProperty("ok").GetBoolean(), r.GetProperty("levels")[0].GetProperty("errors").ToString());
        Assert.Equal(JsonValueKind.Object, r.GetProperty("plan").GetProperty("auto").ValueKind);
        Assert.Equal(JsonValueKind.Null, r.GetProperty("start").ValueKind);

        plan.NewStart = new NewCharacter { Race = -1 };
        var noRace = Ask(w, null, new { plan = PlanJson(plan) });
        Assert.Equal("race", noRace.GetProperty("startErrors")[0].GetProperty("code").GetString());
    }

    /// <summary>The creation screen has no character yet: "classplan" goes through the pre-login requests.</summary>
    [DataFact]
    public void TheCreationScreenCanAskForAPlanBeforeThereIsACharacter()
    {
        var world = new World(TestData.Module);
        world.LoadModule();
        var server = new OpenWinter.Game.GameServer(world, new OpenWinter.Game.ServerOptions { StartArea = "ss_town", CharacterSelection = true, Vault = OpenWinter.Net.VaultMode.Local });
        var (client, serverEnd) = OpenWinter.Net.LoopbackConnection.CreatePair();
        server.Accept(serverEnd);
        client.Send(new OpenWinter.Net.HelloMessage { PlayerName = "PlannerTester", PlayerKey = "KEY" }.Write());
        server.Tick(1f / 30);
        while (client.TryReceive(out _)) { }

        var plan = new ClassPlanFile { Name = "f", NewStart = ProgressionTests.Spec(world, 6, Fighter), Levels = { new LevelChoice { Class = Fighter } } };
        client.Send(new OpenWinter.Net.ClientRequestMessage { Kind = "classplan", Json = JsonSerializer.Serialize(new { plan = PlanJson(plan), selected = 0, auto = true }) }.Write());
        server.Tick(1f / 30);
        OpenWinter.Net.NotifyMessage? answer = null;
        while (client.TryReceive(out var m))
        {
            var r = new OpenWinter.Net.MessageReader(m);
            if (r.Type == OpenWinter.Net.MessageType.Notify && OpenWinter.Net.NotifyMessage.Read(r) is { Kind: "classplan-result" } n) answer = n;
        }
        Assert.NotNull(answer);
        using var doc = JsonDocument.Parse(answer!.Json);
        Assert.True(doc.RootElement.GetProperty("levels")[0].GetProperty("ok").GetBoolean(), answer.Json);
        Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("start").ValueKind);
    }

    [DataFact]
    public void AnExistingCharacterPlanNeedsTheCharacter()
    {
        var w = new World(TestData.Module);
        var r = ClassPlanner.Run(w, new ClassPlanFile { ExistingName = "Testa", ExistingLevel = 1 });
        Assert.NotEmpty(r.StartErrors);
        Assert.Empty(r.Levels);
    }
}
