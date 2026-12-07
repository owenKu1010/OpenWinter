using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 657: changing shape into a creature blueprint by a fork_shiftprofile row.</summary>
public class ForkShiftTests
{
    const string Profiles =
        "  Label Abilities Gear Natural NatAC Move Cast Heal Rest\n" +
        "0 wild replace meld 1 1 1 nospeech 1 end\n" +
        "1 changeshape keep keep 1 0 1 free 0 stay\n";

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup()
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Shifter");
        var w = f.Server.World; w.EnableScripts();
        ForkBeholderTests.Table(w, ForkShift.Table, Profiles);
        w.Module.Locals.Ints[ForkSystems.Variable(ForkShift.System)] = ForkSystems.New;
        return (f, w, session.Creature!);
    }

    [DataFact]
    public void AWildShapeTakesTheBodyAndGivesItAllBack()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        var wolf = ForkShift.Blueprint(w, "nw_wolf");
        Assert.NotNull(wolf);
        int app = pc.AppearanceType, wis = CreatureRules.BaseAbility(w, pc, NwRules.AbilityWis);
        int max = CreatureRules.MaxHitPoints(w, pc), tail = pc.Tail, gear = pc.Equipment.Count;
        var parts = (ushort[])pc.BodyParts.Clone();
        float run = pc.RunRate;
        Assert.Equal(ForkShift.NoSuchProfile, ForkShift.To(w, pc, "nw_wolf", "nothing", 0));
        Assert.Equal(ForkShift.Done, ForkShift.To(w, pc, "nw_wolf", "wild", 0));
        Assert.Equal((int)wolf!.GetInt("Appearance_Type"), pc.AppearanceType);
        Assert.Equal("wild", ForkShift.State(pc)!.Profile);
        Assert.Equal((int)wolf.GetInt("Str"), CreatureRules.BaseAbility(w, pc, NwRules.AbilityStr));              // the form's Strength
        Assert.Equal(wis, CreatureRules.BaseAbility(w, pc, NwRules.AbilityWis));
        Assert.Equal(max, CreatureRules.MaxHitPoints(w, pc));                       // hit points are kept
        Assert.True(pc.Equipment.Keys.All(s => s >= EquipSlot.CreatureLeft));       // the gear melds
        Assert.True(ForkPolyKeep.Keeps(pc));
        // a copy or a character file holds the creature's own shape
        var saved = OpenWinter.Game.Persistence.ObjectSerializer.CreatureGff(w, pc, 0, asCharacter: true);
        Assert.Equal(app, (int)saved.GetInt("Appearance_Type"));
        Assert.Equal((int)wolf.GetInt("Appearance_Type"), pc.AppearanceType);       // and the shape is still on
        Assert.True(ForkShift.Back(w, pc));
        Assert.Equal(app, pc.AppearanceType);
        Assert.Equal(parts, pc.BodyParts);
        Assert.Equal(tail, pc.Tail);
        Assert.Equal(run, pc.RunRate);
        Assert.Equal(gear, pc.Equipment.Count);
        Assert.False(ForkShift.Back(w, pc));
    }

    [DataFact]
    public void AChangedShapeKeepsItsScoresAndGearAndTheSwitchOffDoesNothing()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        int str = CreatureRules.BaseAbility(w, pc, NwRules.AbilityStr), worn = pc.Equipment.Count;
        Assert.Equal(ForkShift.Done, ForkShift.To(w, pc, "nw_bandit001", "changeshape", 0));
        Assert.Equal(str, CreatureRules.BaseAbility(w, pc, NwRules.AbilityStr));
        Assert.True(pc.Equipment.Count >= worn);
        Assert.False(pc.PolymorphForm!.GearLocked);
        Assert.True(ForkShift.Back(w, pc));
        w.Module.Locals.Ints[ForkSystems.Variable(ForkShift.System)] = ForkSystems.Prc;
        Assert.Equal(ForkShift.Classic, ForkShift.To(w, pc, "nw_wolf", "wild", 0));
    }

    [DataFact]
    public void TheListAndTheLimitsSayWhatAFormNeeds()                             // request 658
    {
        var (f, w, pc) = Setup(); using var fx = f;
        ForkBeholderTests.Table(w, ForkShiftForms.Catalogue, "  ResRef Name Profiles\n0 nw_wolf Wolf wild;shifter\n1 nw_bearbrown Bear wild\n");
        ForkBeholderTests.Table(w, ForkShiftForms.Limits,
            "  Profile Class MinLevel RaceType MinSize MaxSize\n0 wild **** 1 8 **** ****\n1 wild **** 99 **** 1 5\n");
        Assert.Equal(new[] { "nw_wolf", "nw_bearbrown" }, ForkShiftForms.Forms(w, pc, "wild").Select(x => x.ResRef));
        Assert.NotNull(ForkShiftForms.Why(w, pc, "nw_wolf", "wild"));              // no size is open yet
        ForkBeholderTests.Table(w, ForkShiftForms.Limits,
            "  Profile Class MinLevel RaceType MinSize MaxSize\n0 wild **** 1 8 **** ****\n1 wild **** 1 **** 1 5\n");
        Assert.Null(ForkShiftForms.Why(w, pc, "nw_wolf", "wild"));
        Assert.NotNull(ForkShiftForms.Why(w, pc, "nw_bandit001", "wild"));         // not an animal
        Assert.True(ForkShiftForms.Add(pc, "wild", "nw_dog", "Dog"));
        Assert.Contains(ForkShiftForms.Forms(w, pc, "wild"), x => x.ResRef == "nw_dog" && x.Learned);
        Assert.True(ForkShiftForms.Forget(w, pc, "wild", "nw_dog"));
        Assert.Null(ForkShiftForms.Take(w, pc, "nw_wolf", "wild"));
        Assert.Equal("nw_wolf", ForkShift.State(pc)!.Form);
    }

    [DataFact]
    public void AFormGivesItsAbilitiesAndTakesThemBack()                           // request 660
    {
        var (f, w, pc) = Setup(); using var fx = f;
        ForkBeholderTests.Table(w, ForkShift.Table, "  Label Abilities Gear Natural NatAC Move ExAttacks SuSp Feats\n0 elemental replace meld 1 1 1 1 1 1\n");
        int abilities = pc.SpellAbilities.Count, feats = pc.Feats.Count;
        var form = ForkShift.Blueprint(w, "nw_dryad")!;
        int has = form.GetList("SpecAbilityList").Count;
        Assert.True(has > 0);
        Assert.Equal(ForkShift.Done, ForkShift.To(w, pc, "nw_dryad", "elemental", 0));
        Assert.Equal(abilities + has, pc.SpellAbilities.Count);
        Assert.True(pc.Feats.Count >= feats);
        pc.SpellAbilities[^1].Ready = false;
        Assert.True(ForkShift.Back(w, pc));
        Assert.Equal(abilities, pc.SpellAbilities.Count);
        Assert.Equal(feats, pc.Feats.Count);
        Assert.Equal(ForkShift.Done, ForkShift.To(w, pc, "nw_dryad", "elemental", 0));
        Assert.Single(pc.SpellAbilities, a => !a.Ready);                          // still spent
        ForkShift.Rested(pc);
        Assert.DoesNotContain(pc.SpellAbilities, a => !a.Ready);
    }

    [DataFact]
    public void TheWindowListsAndChangesOnlyWhatTheCharacterMay()                  // request 659
    {
        var (f, w, pc) = Setup(); using var fx = f;
        ForkBeholderTests.Table(w, ForkShiftForms.Catalogue, "  ResRef Name Profiles\n0 nw_wolf Wolf wild\n");
        Assert.NotNull(OpenWinter.Game.Requests.ForkShiftRequests.Do(w, pc, "wild", "nw_wolf", false));    // no such ability
        OpenWinter.Game.Requests.ForkShiftRequests.Open(w, pc, "wild", 7);                                // a spell grants it
        var state = System.Text.Json.JsonSerializer.Serialize(OpenWinter.Game.Requests.ForkShiftRequests.State(w, pc, "wild"));
        Assert.Contains("nw_wolf", state);
        Assert.Null(OpenWinter.Game.Requests.ForkShiftRequests.Do(w, pc, "wild", "nw_wolf", false));
        Assert.NotNull(ForkShift.State(pc));
        Assert.False(pc.Locals.Strings.ContainsKey(OpenWinter.Game.Requests.ForkShiftRequests.GrantLocal));
        Assert.Null(OpenWinter.Game.Requests.ForkShiftRequests.Back(w, pc));
        OpenWinter.Game.Requests.ForkShiftRequests.SetQuick(pc, "wild", 3, "nw_wolf");
        Assert.Equal("nw_wolf", OpenWinter.Game.Requests.ForkShiftRequests.Quick(pc, "wild")[3]);
    }

    [DataFact]
    public void ANamedSpellIsDoneByTheEngine()                                     // request 661
    {
        var (f, w, pc) = Setup(); using var fx = f;
        ForkBeholderTests.Table(w, ForkShift.Table, "  Label Abilities Gear Natural NatAC Move Spells QuickSpells BackSpells\n0 wild replace meld 1 1 1 320 401;402 403\n");
        ForkBeholderTests.Table(w, ForkShiftForms.Catalogue, "  ResRef Name Profiles\n0 nw_wolf Wolf wild\n");
        Assert.False(OpenWinter.Game.Requests.ForkShiftRequests.Spell(w, pc, 12, 5));
        Assert.True(OpenWinter.Game.Requests.ForkShiftRequests.Spell(w, pc, 320, 5));          // shows the window
        Assert.Null(ForkShift.State(pc));
        OpenWinter.Game.Requests.ForkShiftRequests.SetQuick(pc, "wild", 1, "nw_wolf");
        Assert.True(OpenWinter.Game.Requests.ForkShiftRequests.Spell(w, pc, 402, 5));          // the second quick slot
        Assert.Equal("nw_wolf", ForkShift.State(pc)!.Form);
        Assert.True(OpenWinter.Game.Requests.ForkShiftRequests.Spell(w, pc, 403, 5));
        Assert.Null(ForkShift.State(pc));
    }

    [DataFact]
    public void RacialBranchesShareFormsAndTheSpellFindsTheOwnersOne()
    {
        var (f, w, pc) = Setup(); using var fx = f;
        const int feat = 28;   // a feat the character has
        if (!pc.Feats.Contains(feat)) pc.Feats.Add(feat);
        ForkBeholderTests.Table(w, ForkShift.Table, $"  Label Abilities Needs Spells\n0 changeshape keep 9999 50\n1 changeshape_feyri keep {feat} 50\n");
        Assert.Equal("changeshape_feyri", ForkShiftForms.BySpell(w, 50, pc));
        Assert.Equal("changeshape", ForkShiftForms.BySpell(w, 50));
        Assert.True(ForkShiftForms.Add(pc, "changeshape", "nw_bandit001", "Bandit"));
        Assert.Contains(ForkShiftForms.Forms(w, pc, "changeshape_feyri"), x => x.ResRef == "nw_bandit001");
    }
}
