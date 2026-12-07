using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 718: the SCRIPT abilities of legacy items the engine carries out.</summary>
public class ForkRequest718Tests
{
    const int MageArmor = 102;

    static readonly string[] Codes =
    [
        "never_flatfooted **** ****", "darkvision 60 ****", "concealment 20 ****", "feather_fall **** ****", "nondetection **** ****",
        "regeneration_ring **** ****", "shock_charge 5d6 5", "moment_prescience 20 1", "metamagic_empower 3 3", "spell_storing 5 ****",
        "creature_insight **** ****", "metapsionic_empower 3 3", "gust **** ****", "xray **** ****", "companion 1 ****",
    ];

    static void Run(ModuleTransitionTests.Fixture f, float seconds)
    {
        for (int i = 0; i < seconds * GameServer.TickRate; i++) f.Server.Tick(1f / GameServer.TickRate);
    }

    /// <summary>A made legacy sword with every code, worn by a level 10 heir who did the least ritual.</summary>
    static (Creature Pc, Item Sword) Heir(ModuleTransitionTests.Fixture f)
    {
        var w = f.Server.World;
        var src = new MemorySource("legacy718");
        var table = new StringBuilder("2DA V2.0\n\n  Label Name List Kind Param1 Param2 UsesPerDay CL DC Desc Prop\n");
        for (int i = 0; i < Codes.Length; i++)
        {
            var part = Codes[i].Split(' ');
            table.Append($"{i} A{i} A{i} A SCRIPT {part[0]} {part[1]} {part[2]} 10 **** **** ****\n");
        }
        src.Set(ResKey.Of(LegacyDiscovery.AbilityTable, ResType.TwoDA), Encoding.ASCII.GetBytes(table.ToString()));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        var pc = f.Join("Heir").Item1.Creature!;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = 4, Level = 10 });
        pc.Feats.Add(LegacyWeapons.FeatLeast);
        var sword = w.Inventory.CreateOn("nw_wswls001", pc, 1, "")!;
        sword.Locals.Ints[LegacyAbilities.CountLocal] = Codes.Length;
        for (int i = 1; i <= Codes.Length; i++)
        {
            sword.Locals.Ints[LegacyAbilities.AbilityLocal + i] = i - 1;
            sword.Locals.Ints[LegacyAbilities.LevelLocal + i] = 5;
        }
        Assert.True(w.Inventory.Equip(pc, sword, 4, force: true));
        LegacyAbilities.Apply(w, pc);
        return (pc, sword);
    }

    static int Index(string code) => Array.FindIndex(Codes, c => c.StartsWith(code + " ", StringComparison.Ordinal)) + 1;

    static void Choose(Creature pc, int option) => Assert.True(ForkPrompt.AnswerChoice(pc, ForkPrompt.LastId, option, cancel: false));

    [DataFact]
    public void TheConstantOnesLastWhileTheItemIsWorn()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        w.EnableScripts();
        var (pc, sword) = Heir(f);
        Assert.True(LegacyAbilities.NeverFlatFooted(pc));
        Assert.Equal(60, LegacyAbilities.Darkvision(pc));
        Assert.Equal(20, LegacyAbilities.Concealment(pc));
        Assert.True(ForkFlight.FeatherFalls(pc));
        Assert.Equal(10, LegacyAbilities.NondetectionLevel(pc));
        Assert.True(ForkNondetection.Difficulty(w, pc) >= ForkNondetection.BaseDc + 10);
        Assert.All(Codes, c => Assert.True(LegacyDiscovery.Works("SCRIPT", c.Split(' ')[0])));
        Assert.True(LegacyDiscovery.Works("SCRIPT", "sentient"));   // done by bb3ec08b (718 sentient)
        Assert.True(LegacyAbilities.SpellOf(w, "GustOfWind") >= 0);

        // regeneration: only what was lost while wearing it, a hit point a level each hour
        pc.CurrentHitPoints = CreatureRules.MaxHitPoints(w, pc) - 25;
        pc.Locals.Floats[LegacyAbilities.RegenAtLocal] = 0;
        LegacyAbilities.Regenerate(w, pc);
        Assert.Equal(CreatureRules.MaxHitPoints(w, pc) - 15, pc.CurrentHitPoints);

        w.Inventory.Unequip(pc, sword);
        Run(f, 2);
        Assert.False(LegacyAbilities.NeverFlatFooted(pc));
        Assert.Equal(0, LegacyAbilities.Darkvision(pc) + LegacyAbilities.Concealment(pc) + LegacyAbilities.NondetectionLevel(pc));
        Assert.False(ForkFlight.FeatherFalls(pc));
    }

    [DataFact]
    public void TheActivatedOnesTakeEffectAndSpendTheirUses()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        w.EnableScripts();
        var (pc, sword) = Heir(f);
        int Left(string code) => LegacyAbilities.List(w, pc).First(e => e.Index == Index(code)).Left;

        Assert.Equal("", LegacyAbilities.Use(w, pc, Index("shock_charge")));
        Assert.Equal(5, pc.Locals.Ints[LegacyAbilities.ShockLocal]);
        Assert.Equal(4, Left("shock_charge"));
        var foe = f.Join("Foe").Item1.Creature!;
        foe.CurrentHitPoints = foe.MaxHitPoints = 200;
        var combat = w.System<CombatSystem>();
        LegacyAbilities.OnHit(w, new AttackOutcome { Context = new AttackContext { World = w, Attacker = pc, Target = foe, Dice = combat.Dice } });
        Assert.True(foe.CurrentHitPoints < 200);
        Assert.False(pc.Locals.Ints.ContainsKey(LegacyAbilities.ShockLocal));

        Assert.Equal("", LegacyAbilities.Use(w, pc, Index("moment_prescience")));
        Assert.Equal(20, ForkOnceBonus.Armed(w, pc, ForkOnceBonus.Save));
        Assert.Equal(20, ForkOnceBonus.TakeSkill(w, pc, 3));            // the one roll it is for
        Assert.Equal(0, ForkOnceBonus.Armed(w, pc, ForkOnceBonus.Save));

        Assert.Equal("", LegacyAbilities.Use(w, pc, Index("metamagic_empower")));
        Assert.True(ForkRods.Waiting(w, pc));
        Assert.NotEqual("", LegacyAbilities.Use(w, pc, Index("metamagic_empower")));   // one at a time, and nothing spent
        Assert.Equal(2, Left("metamagic_empower"));

        Assert.Equal("", LegacyAbilities.Use(w, pc, Index("metapsionic_empower")));
        Assert.Equal(ForkPsionics.Option.Empower, LegacyAbilities.PsiFree(w, pc, 3));
        Assert.Equal(ForkPsionics.Option.None, LegacyAbilities.PsiFree(w, pc, 4));
        LegacyAbilities.PsiSpent(w, pc);
        Assert.Equal(ForkPsionics.Option.None, LegacyAbilities.PsiWaiting(w, pc));

        // spell storing: an empty item waits for the next spell, which goes in; then it is cast from it
        int storing = Index("spell_storing");
        Assert.Equal("", LegacyAbilities.Use(w, pc, storing));
        Assert.Equal(5, pc.Locals.Ints[LegacyAbilities.StoringLocal]);
        var info = new SpellCastInfo { SpellId = MageArmor, SpellLevel = 1, CasterLevel = 7 };
        Assert.True(LegacyAbilities.Stores(w, pc, info, null));
        Assert.Equal([(MageArmor, 1)], LegacyAbilities.Stored(sword));
        Assert.False(LegacyAbilities.Stores(w, pc, info, null));
        Assert.Equal("", LegacyAbilities.Use(w, pc, storing));
        Choose(pc, 0);
        Assert.Empty(LegacyAbilities.Stored(sword));
        Run(f, 8);
        Assert.Contains(pc.Effects, e => e.SpellId == MageArmor);

        // creature insight: chosen once, then its reduction is passed
        Assert.Equal("", LegacyAbilities.Use(w, pc, Index("creature_insight")));
        Choose(pc, 0);                                                     // undead
        foe.Race = 24;
        Assert.True(LegacyAbilities.Insight(pc, foe));
        foe.Race = 6;
        Assert.False(LegacyAbilities.Insight(pc, foe));
        Assert.Equal("", LegacyAbilities.Use(w, pc, Index("creature_insight")));

        Assert.Equal("", LegacyAbilities.Use(w, pc, Index("gust")));
    }

    [DataFact]
    public void XraySightFindsWhatIsHiddenAndTiresAfterTenMinutes()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        w.EnableScripts();
        var (pc, sword) = Heir(f);
        var sneak = f.Join("Sneak").Item1.Creature!;
        sneak.StealthMode = true;
        var chest = new Placeable { Appearance = 4 };
        w.AddToArea(chest, pc.Area!, pc.Position, 0);
        Assert.True(w.System<ForkHiddenThings>().Mark(chest, 60));
        var skills = w.System<OpenWinter.Game.Skills.SkillSystem>();
        Assert.False(skills.RevealedSeen(pc, sneak));

        Assert.Equal("", LegacyAbilities.Use(w, pc, Index("xray")));
        Assert.False(ForkHiddenThings.IsHidden(chest));
        Assert.True(skills.RevealedSeen(pc, sneak));

        int con = CreatureRules.AbilityScore(w, pc, NwRules.AbilityCon);
        pc.Locals.Ints[LegacyAbilities.XrayRoundsLocal] = 99;
        LegacyAbilities.XrayRound(w, pc);                                  // the hundredth round: still free
        Assert.Equal(con, CreatureRules.AbilityScore(w, pc, NwRules.AbilityCon));
        LegacyAbilities.XrayRound(w, pc);
        LegacyAbilities.XrayRound(w, pc);                                  // one point a minute, not one a round
        Assert.Equal(con - 1, CreatureRules.AbilityScore(w, pc, NwRules.AbilityCon));

        Assert.Equal("", LegacyAbilities.Use(w, pc, Index("xray")));
        Assert.False(pc.Locals.Ints.ContainsKey(LegacyAbilities.XrayLocal));
    }

    [DataFact]
    public void TheCompanionIsChosenOnceAndComesBackADayAfterItFalls()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        w.EnableScripts();
        var (pc, sword) = Heir(f);
        int companion = Index("companion");
        Assert.All(new[] { 1, 3, 5 }, tier => Assert.True(LegacyAbilities.CompanionKinds(w, tier).Count >= 2));

        Assert.Equal("", LegacyAbilities.Use(w, pc, companion));
        Choose(pc, 0);
        var first = LegacyAbilities.CompanionOf(w, pc, 1)!;
        Assert.Equal(pc.Id, first.Master);
        Assert.Equal("", LegacyAbilities.Use(w, pc, companion));           // the command again dismisses it
        Assert.Null(LegacyAbilities.CompanionOf(w, pc, 1));
        Assert.Equal("", LegacyAbilities.Use(w, pc, companion));           // the same creature, nothing asked
        var again = LegacyAbilities.CompanionOf(w, pc, 1)!;

        HitPoints.Damage(w, again, pc.Id, 1000, CombatK.DamageMagical);
        Run(f, 2);
        Assert.Null(LegacyAbilities.CompanionOf(w, pc, 1));
        Assert.NotEqual("", LegacyAbilities.Use(w, pc, companion));
        pc.Locals.Floats[LegacyAbilities.CompanionBackLocal + 1] = 0;
        Assert.Equal("", LegacyAbilities.Use(w, pc, companion));
        Assert.NotNull(LegacyAbilities.CompanionOf(w, pc, 1));
    }
}
