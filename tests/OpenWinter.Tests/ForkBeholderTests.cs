using System.Numerics;
using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// 接口 181-187: the eye tyrant's eye rays, spell stalks and central eye (Rules.ForkBeholder, the cone of
/// Rules.NullField), arcane hands, the spell resistance that drinks spells (Rules.ForkAbsorbSR) and material
/// components paid in XP (Rules.ForkPreCast.Cost).
/// </summary>
public class ForkBeholderTests
{
    const int Sorcerer = 9, Wizard = 10, MageArmor = 102, Wand = 46, Shortsword = 0;

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup(int level = 6)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Eyes");
        var w = f.Server.World;
        var pc = session.Creature!;
        for (int a = 0; a < 6; a++) pc.Abilities[a] = 24;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Sorcerer, Level = level });
        pc.Classes[0].KnownSpells[1].Add(MageArmor);
        CreatureRules.EnsureInit(w, pc);
        pc.Facing = 0;
        return (f, w, pc);
    }

    static Creature Dummy(World w, Creature near, float dx, float dy)
    {
        var c = new Creature { RulesInitialised = true, CurrentHitPoints = 50, MaxHitPoints = 50, Race = near.Race, Name = new LocString("Mark") };
        c.Classes.Add(new CreatureClass { Class = 4, Level = 5 });
        w.AddToArea(c, near.Area!, near.Position + new Vector3(dx, dy, 0), 0, exact: true, enterEvent: false);
        return c;
    }

    internal static void Table(World w, string name, string text)
    {
        var source = new MemorySource(name);
        source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + text.Replace("\n", "\r\n")));
        w.Resources.AddFirst(source); w.Resources.ClearCaches();
    }

    /// <summary>Sets cells of a stock table, adding the columns that aren't there.</summary>
    internal static void Cells(World w, string table, params (int Row, string Column, string Value)[] cells)
    {
        var lines = Encoding.Latin1.GetString(w.Resources.Read(table, ResType.TwoDA)!).Replace("\r", "").Split('\n');
        int h = Array.FindIndex(lines, 1, l => l.Trim().Length > 0);
        var header = System.Text.RegularExpressions.Regex.Split(lines[h].Trim(), "[ \t]+").ToList();
        foreach (var col in cells.Select(c => c.Column).Distinct()) if (!header.Contains(col)) header.Add(col);
        lines[h] = "   " + string.Join(" ", header);
        List<string> Split(string line) => System.Text.RegularExpressions.Regex.Matches(line, "\"[^\"]*\"|[^ \t]+").Select(m => m.Value).ToList();
        for (int i = h + 1; i < lines.Length; i++)
        {
            var c = Split(lines[i]);
            if (c.Count == 0 || !int.TryParse(c[0], out int row)) continue;
            while (c.Count < header.Count + 1) c.Add("****");
            foreach (var (r, col, v) in cells) if (r == row) c[header.IndexOf(col) + 1] = v;
            lines[i] = string.Join(" ", c);
        }
        var source = new MemorySource(table + " cells");
        source.Set(ResKey.Of(table, ResType.TwoDA), Encoding.Latin1.GetBytes(string.Join("\n", lines)));
        w.Resources.AddFirst(source); w.Resources.ClearCaches();
    }

    static void Rays(World w, int race, int touch = 0)
    {
        var sb = new StringBuilder("   Race Ray Spell Save DCAbility CL Name Feet Touch DC\n");
        for (int i = 0; i < 10; i++) sb.Append($"{i} {race} {i} {MageArmor} **** CHA 13 Ray{i} 150 {touch} ****\n");
        Table(w, ForkBeholder.RayTable, sb.ToString());
    }

    [DataFact]
    public void EachEyeFiresOnceARoundAndThreeToAQuarter()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        pc.Classes[0].Class = 4;                                                             // no stalk caster: nothing owed
        Rays(w, pc.Race);
        var front = Dummy(w, pc, 5, 0);
        var back = Dummy(w, pc, -5, 0);
        var far = Dummy(w, pc, 0, 60);
        Assert.Equal(10, ForkBeholder.Rays(w, pc).Count);
        Assert.Equal(10 + pc.TotalLevel / 2 + CreatureRules.AbilityModifier(w, pc, NwRules.AbilityCha), ForkBeholder.RayDC(w, pc, ForkBeholder.Rays(w, pc)[0]));
        Assert.Equal(13, ForkBeholder.RayCasterLevel(w, pc, ForkBeholder.Rays(w, pc)[0]));

        Assert.Equal(ForkBeholder.Done, ForkBeholder.Fire(w, pc, 0, front));
        Assert.Equal(ForkBeholder.UsedThisRound, ForkBeholder.Fire(w, pc, 0, front));       // each eye once a round
        Assert.Equal(ForkBeholder.Done, ForkBeholder.Fire(w, pc, 1, front));
        Assert.Equal(ForkBeholder.Done, ForkBeholder.Fire(w, pc, 2, front));
        Assert.Equal(ForkBeholder.ArcFull, ForkBeholder.Fire(w, pc, 3, front));             // three eyes to a quarter
        Assert.Equal(3, ForkBeholder.ArcUsed(w, pc, 0));
        Assert.Equal(ForkBeholder.Done, ForkBeholder.Fire(w, pc, 3, back));
        Assert.Equal(1, ForkBeholder.ArcUsed(w, pc, 2));
        Assert.Equal(ForkBeholder.OutOfRange, ForkBeholder.Fire(w, pc, 4, far));
        Assert.Equal(ForkBeholder.NoSuch, ForkBeholder.Fire(w, pc, 11, front));
        Assert.Equal(0, TurnEconomy.Used(pc, TurnEconomy.Standard) ? 1 : 0);                // a free action

        ForkBeholder.NewRound(pc);
        Assert.Equal(ForkBeholder.Done, ForkBeholder.Fire(w, pc, 0, front));

        Assert.True(ForkBeholder.SetStalk(pc, 5, true));                                    // an eye given up fires no more
        Assert.Equal(ForkBeholder.IsStalkNow, ForkBeholder.Fire(w, pc, 5, front));
        Assert.Equal(1, ForkBeholder.StalkCount(pc));
        Assert.True(ForkBeholder.SetStalk(pc, 5, false));
        Assert.Equal(ForkBeholder.Done, ForkBeholder.RayState(w, pc, 5));
    }

    sealed class Notes : OpenWinter.Game.IWorldOutput
    {
        public readonly List<(string Kind, string Json)> Sent = new();
        public readonly List<string> Said = new();
        public void Speak(GameObject speaker, string text, int volume) { }
        public void PlayAnimation(GameObject o, int animation, float speed, float duration) { }
        public void SendMessage(Creature pc, string text) => Said.Add(text);
        public void FloatingText(Creature over, string text, bool toFaction) { }
        public void Notify(string kind, GameObject? subject, object data, Creature? player = null) =>
            Sent.Add((kind, System.Text.Json.JsonSerializer.Serialize(data)));
    }

    [DataFact]
    public void TheClientIsToldTheEyesAndCanOrderARay()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        pc.Classes[0].Class = 4;
        var log = new Notes();
        w.Output = log;
        var feed = w.System<OpenWinter.Game.Players.EyeRayFeed>();
        Assert.Equal("{\"rays\":[],\"arcs\":[0,0,0,0],\"owed\":0}", System.Text.Json.JsonSerializer.Serialize(OpenWinter.Game.Players.EyeRayFeed.Data(w, pc)));
        Rays(w, pc.Race);
        var front = Dummy(w, pc, 5, 0);
        var json = System.Text.Json.JsonSerializer.Serialize(OpenWinter.Game.Players.EyeRayFeed.Data(w, pc));
        Assert.Contains("\"ray\":0,\"spell\":" + MageArmor + ",\"name\":\"Ray0\",\"state\":1,\"feet\":150", json);

        Assert.True(OpenWinter.Game.Requests.ClientRequests.Handle(w, pc, "eye-ray", $"{{\"ray\":0,\"target\":{front.Id}}}"));
        Assert.Equal(-2, ForkBeholder.RayState(w, pc, 0));
        Assert.Contains(log.Sent, n => n.Kind == "eye-rays" && n.Json.Contains("\"state\":-2") && n.Json.Contains("\"arcs\":[1,0,0,0]"));
        log.Sent.Clear();
        Assert.True(OpenWinter.Game.Requests.ClientRequests.Handle(w, pc, "eye-ray", $"{{\"ray\":0,\"target\":{front.Id}}}"));
        Assert.Contains(log.Said, t => t.Contains("already fired"));
        Assert.Single(log.Sent);
    }

    [DataFact]
    public void TheCentralEyeThrowsAConeThatStopsItsOwnRays()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        pc.Classes[0].Class = 4;
        Rays(w, pc.Race);
        Cells(w, "racialtypes", (pc.Race, "ForkNullCone", "1"), (pc.Race, "ForkNullConeFeet", "150"));
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;                         // the cone works under both rule sets
        var front = Dummy(w, pc, 5, 0);
        var back = Dummy(w, pc, -5, 0);

        Assert.Equal(ForkBeholder.Done, ForkBeholder.CentralEye(w, pc, 1));
        Assert.True(ForkBeholder.EyeOpen(pc));
        Assert.True(NullField.Magic(w, front));
        Assert.False(NullField.Magic(w, back));
        Assert.False(NullField.Magic(w, pc));                                               // it stands behind its own eye
        Assert.Equal(1, pc.Locals.Ints[NullField.SuppressLocal]);                           // what is already in the cone is held still too
        Assert.Equal(ForkBeholder.Suppressed, ForkBeholder.Fire(w, pc, 0, front));          // its own rays too
        Assert.Equal(ForkBeholder.Done, ForkBeholder.Fire(w, pc, 0, back));
        Assert.Equal(ForkBeholder.UsedThisRound, ForkBeholder.CentralEye(w, pc, 0));        // once a round
        Assert.Equal(SpellDefense.ResistedByImmunity, SpellDefense.Resist(w, back, front, new SpellCastInfo { SpellId = MageArmor, CasterLevel = 5 }));

        ForkBeholder.NewRound(pc);
        Assert.Equal(ForkBeholder.Done, ForkBeholder.CentralEye(w, pc, -1));
        Assert.False(NullField.Magic(w, front));
        Assert.Equal(0, pc.Locals.Ints.GetValueOrDefault(NullField.SuppressLocal));
        Assert.Equal(ForkBeholder.Done, ForkBeholder.Fire(w, pc, 1, front));

        ForkBeholder.NewRound(pc);
        Cells(w, "classes", (4, "ForkNoCentralEye", "1"));                                  // the eye given up for spells
        Assert.Equal(ForkBeholder.IsStalkNow, ForkBeholder.CentralEye(w, pc, 1));
        Assert.False(NullField.Magic(w, front));
        Assert.Equal(ForkBeholder.NoSuch, ForkBeholder.CentralEye(w, new Creature { Race = (ushort)(pc.Race + 1) }, 1));
    }

    [DataFact]
    public void AStalkCastsAsAFreeActionOneSpellOfALevelARound()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        Cells(w, "classes", (Sorcerer, "ForkStalkCast", "1"));
        Assert.True(ForkBeholder.StalkClass(w, Sorcerer));
        Assert.Equal(0, ForkBeholder.StalksOwed(w, pc));                                    // its race has no eyes to give up

        var cast = new CastSpellAction { Spell = MageArmor, Class = Sorcerer, Target = pc.Id, FromPlayer = true };
        Assert.True(cast.WouldUseStalk(w, pc));
        int before = SpellSlots.Find(w, pc, MageArmor, SpellSlots.MetaAny, Sorcerer, 0, false, anyMetaInClass: true) != null ? 1 : 0;
        Assert.Equal(1, before);
        CastSpellAction.RunAtOnce(w, pc, cast);
        Assert.NotNull(ForkBeholder.StalkRefusal(w, pc, 1, pc.Position));                   // that level's stalk is used
        Assert.Null(ForkBeholder.StalkRefusal(w, pc, 2, pc.Position));
        Assert.True(ForkBeholder.Sang(w, pc));                                              // a verbal spell is sung
        Assert.True(ForkBeholder.Silenced(w, pc, 0));                                       // and a creature that sang can't speak aloud (request 182)
        Assert.False(ForkBeholder.Silenced(w, pc, 6));                                      // a tell or the party channel is not speech
        Assert.False(TurnEconomy.Used(pc, TurnEconomy.Standard));
        Assert.Equal(0, ForkBeholder.ArcUsed(w, pc, 0));                                    // a spell on itself bears nowhere

        var mark = Dummy(w, pc, 5, 0);
        for (int level = 2; level <= 4; level++) ForkBeholder.NoteStalkCast(w, pc, level, mark.Position, sung: false);
        Assert.NotNull(ForkBeholder.StalkRefusal(w, pc, 5, mark.Position));                 // three eyes to a quarter, rays and stalks alike
        Assert.Null(ForkBeholder.StalkRefusal(w, pc, 5, pc.Position - new Vector3(5, 0, 0)));
        ForkBeholder.NewRound(pc);
        Assert.Null(ForkBeholder.StalkRefusal(w, pc, 1, mark.Position));
        Assert.False(ForkBeholder.Sang(w, pc));
        Assert.False(ForkBeholder.Silenced(w, pc, 0));

        Rays(w, pc.Race);                                                                   // a beholder owes an eye for each spell level
        int needed = ProgressionRules.MaxSpellLevel(w, Sorcerer, 6) + 1;
        Assert.Equal(needed, ForkBeholder.StalksOwed(w, pc));
        Assert.Equal(ForkBeholder.StalksOwedFirst, ForkBeholder.RayState(w, pc, 9));
        for (int i = 0; i < needed; i++) ForkBeholder.SetStalk(pc, i, true);
        Assert.Equal(0, ForkBeholder.StalksOwed(w, pc));
        Assert.Equal(ForkBeholder.Done, ForkBeholder.RayState(w, pc, 9));
    }

    [DataFact]
    public void ArcaneHandsHoldWandsWithTheirOwnStrength()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        Assert.Equal(0, ForkBeholder.HandStrength(w, pc));
        Assert.Null(ForkBeholder.HandStrengthModifier(w, pc));
        Cells(w, "classes", (Sorcerer, "ForkArcaneHands", "1"));
        Assert.Equal(6, ForkBeholder.HandStrength(w, pc));
        Assert.Equal(-2, ForkBeholder.HandStrengthModifier(w, pc));
        Assert.True(ForkBeholder.HandsMayUse(w, pc, new Item { BaseItem = Wand }));
        Assert.False(ForkBeholder.HandsMayUse(w, pc, new Item { BaseItem = Shortsword }));
        Table(w, ForkBeholder.HandTable, $"   Label BaseItem\n0 Sword {Shortsword}\n");
        Assert.True(ForkBeholder.HandsMayUse(w, pc, new Item { BaseItem = Shortsword }));
        Assert.False(ForkBeholder.HandsMayUse(w, pc, new Item { BaseItem = Wand }));
        // The no-hands rule asks the arcane hands by itself (request 187): the hook is wired by default.
        Table(w, ForkBeholder.HandTable, "   Label BaseItem\n");
        pc.Locals.Ints[ForkNoHands.Local] = 1;
        Assert.True(ForkNoHands.MayUse(w, pc, new Item { BaseItem = Wand }));
        Cells(w, "classes", (Sorcerer, "ForkArcaneHands", "0"));
        Assert.False(ForkNoHands.MayUse(w, pc, new Item { BaseItem = Wand }));
    }

    [DataFact]
    public void TheResistanceThatStopsASpellGlowsUntilItIsDrunk()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        int plain = CreatureRules.SpellResistance(w, pc);
        Table(w, ForkAbsorbSR.Table, $"   Class MinLevel Feat Base Max Heal\n0 {Sorcerer} 5 **** 5 30 5\n");
        Assert.Equal(Math.Max(plain, pc.TotalLevel + 5), CreatureRules.SpellResistance(w, pc));
        Assert.Equal(ForkAbsorbSR.NotGlowing, ForkAbsorbSR.Absorb(w, pc));

        var caster = Dummy(w, pc, 5, 0);
        Assert.True(SpellDefense.ResistanceRoll(w, pc, caster, 0, -1, feedback: false, random: _ => 0, spellLevel: 3));
        Assert.True(ForkAbsorbSR.Glowing(pc));
        Assert.Equal(plain, CreatureRules.SpellResistance(w, pc));                          // gone while it glows
        pc.MaxHitPoints = Math.Max(pc.MaxHitPoints, 40);
        pc.CurrentHitPoints = pc.MaxHitPoints - 30;
        Assert.Equal(15, ForkAbsorbSR.Absorb(w, pc));                                       // 5 a spell level
        Assert.False(ForkAbsorbSR.Glowing(pc));
        Assert.Equal(pc.TotalLevel + 5, ForkAbsorbSR.Value(w, pc));

        pc.Classes[0].Level = 4;                                                            // below the level that gives it
        Assert.Equal(0, ForkAbsorbSR.Full(w, pc));
    }

    [DataFact]
    public void AClassWithoutMaterialsPaysXpInstead()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        w.Module.Locals.Ints.Remove(SkillSystem.ClassicRulesVariable);
        Table(w, SpellTable.ComponentTable, $"   Spell Gold XP\n0 {MageArmor} 500 0\n1 0 20 100\n");
        Cells(w, "classes", (Sorcerer, "ForkCompToXP", "50"));
        Assert.Equal((0, 10), ForkPreCast.Cost(w, MageArmor, Sorcerer));
        Assert.Equal((500, 0), ForkPreCast.Cost(w, MageArmor, Wizard));
        Assert.Equal((0, 101), ForkPreCast.Cost(w, 0, Sorcerer));                           // at least 1, on top of the spell's own XP
        if (!ForkPreCast.On(w)) return;
        pc.Gold = 0;
        pc.Experience = CreatureRules.XPForLevel(w, pc.TotalLevel) + 100;
        Assert.Null(ForkPreCast.Check(w, pc, MageArmor, Sorcerer, 1, NwRules.MetaNone, pc.Id));
        Assert.Equal("components", ForkPreCast.Check(w, pc, MageArmor, Wizard, 1, NwRules.MetaNone, pc.Id));
        int xp = pc.Experience;
        ForkPreCast.Pay(w, pc, MageArmor, Sorcerer);
        Assert.Equal(xp - 10, pc.Experience);
        pc.Experience = CreatureRules.XPForLevel(w, pc.TotalLevel) + 5;                     // it may not pay itself down a level
        Assert.Equal("components", ForkPreCast.Check(w, pc, MageArmor, Sorcerer, 1, NwRules.MetaNone, pc.Id));
    }

    /// <summary>Request 363: a form that can't speak, gesture or handle materials, and the moon.</summary>
    [DataFact]
    public void AFormWithoutVoiceHandsOrMaterialsCastsOnlyWhatItNeedsNot()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        w.Module.Locals.Ints.Remove(SkillSystem.ClassicRulesVariable);
        Table(w, SpellTable.ComponentTable, $"   Spell Gold XP\n0 {MageArmor} 500 0\n");
        Assert.True(SpellTable.Verbal(w, MageArmor) && SpellTable.Somatic(w, MageArmor));
        Assert.Null(ForkFormCasting.Lacking(w, pc, MageArmor, NwRules.MetaNone));
        pc.Locals.Ints[ForkFormCasting.NoVerbal] = 1;
        Assert.Equal("verbal", ForkFormCasting.Lacking(w, pc, MageArmor, NwRules.MetaNone));
        Assert.Null(ForkFormCasting.Lacking(w, pc, MageArmor, NwRules.MetaSilent));         // silent: no voice needed
        pc.Locals.Ints[ForkFormCasting.NoSomatic] = 1;
        Assert.Equal("somatic", ForkFormCasting.Lacking(w, pc, MageArmor, NwRules.MetaSilent));
        Assert.Null(ForkFormCasting.Lacking(w, pc, MageArmor, NwRules.MetaSilent | NwRules.MetaStill));
        pc.Locals.Ints[ForkFormCasting.NoMaterial] = 1;
        Assert.Equal("material", ForkFormCasting.Lacking(w, pc, MageArmor, NwRules.MetaSilent | NwRules.MetaStill));
        if (ForkPreCast.On(w)) Assert.Equal("verbal", ForkPreCast.Check(w, pc, MageArmor, Sorcerer, 1, NwRules.MetaNone, pc.Id));
        foreach (var k in new[] { ForkFormCasting.NoVerbal, ForkFormCasting.NoSomatic, ForkFormCasting.NoMaterial }) pc.Locals.Ints.Remove(k);
        Assert.Null(ForkFormCasting.Lacking(w, pc, MageArmor, NwRules.MetaNone));
    }

    static void OnDay(World w, int day) { w.Clock.Year = 1372; w.Clock.Month = 1 + day / 28; w.Clock.Day = 1 + day % 28; }

    [DataFact]
    public void TheMoonWaxesAndWanesOverTheCycleAndIsFullForThreeDays()
    {
        var (f, w, _) = Setup(); using var _ = f;
        var phases = new List<int>(); int full = 0;
        for (int day = 0; day < 28; day++)
        {
            OnDay(w, day);
            phases.Add(ForkMoon.Phase(w));
            if (ForkMoon.IsFull(w)) { full++; Assert.Equal(ForkMoon.Full, ForkMoon.Phase(w)); }
        }
        Assert.Equal(3, full);
        Assert.Equal(ForkMoon.New, phases[0]);
        Assert.Equal(ForkMoon.Full, phases[14]);
        Assert.Equal(Enumerable.Range(0, 8), phases.Distinct().OrderBy(p => p));
        w.Module.Locals.Ints[ForkMoon.FullDaysLocal] = 1;
        full = 0;
        for (int day = 0; day < 28; day++) { OnDay(w, day); if (ForkMoon.IsFull(w)) full++; }
        Assert.Equal(1, full);
        w.Module.Locals.Ints[ForkMoon.CycleLocal] = 30;
        OnDay(w, 25);
        w.Module.Locals.Ints[ForkMoon.OffsetLocal] = (int)((30 - w.Clock.DayNumber % 30) % 30);                                     // the offset puts day 25 at the cycle's start: new moon
        Assert.Equal(ForkMoon.New, ForkMoon.Phase(w));
    }

    [DataFact]
    public void TheEyesAlsoBearUpAndDown()
    {
        var c = new OpenWinter.Game.Objects.Creature { Position = new System.Numerics.Vector3(10, 10, 0), Facing = 0 };
        Assert.Equal(0, ForkBeholder.ArcOf(c, new System.Numerics.Vector3(15, 10, 1)));    // ahead and a little high: still the front
        Assert.Equal(4, ForkBeholder.ArcOf(c, new System.Numerics.Vector3(11, 10, 6)));    // steeply above
        Assert.Equal(4, ForkBeholder.ArcOf(c, new System.Numerics.Vector3(10, 10, 6)));    // straight above
        Assert.Equal(5, ForkBeholder.ArcOf(c, new System.Numerics.Vector3(10, 11, -9)));   // below
        Assert.Equal(-1, ForkBeholder.ArcOf(c, c.Position));
    }
}
