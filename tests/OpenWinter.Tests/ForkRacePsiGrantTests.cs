using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 600: fork_psigrant.2da rows with a Race give the race psi-like abilities (daily uses, manifester level from the hit dice).</summary>
public class ForkRacePsiGrantTests
{
    const int Human = 6, Wizard = 10, Darkness = 36, Light = 0;

    const string Table = "    Class Level Spell PowerLevel Race Uses ManifesterLevel DcAbility\n"
        + "0   ****  3     36    ****       6    3    HD/2            4\n"
        + "1   ****  4     0     ****       6    ****  ****            ****\n"
        + "2   ****  1     0     ****       7    1    ****            ****\n";

    static World Make(string table = Table, bool classic = false)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var source = new MemorySource("r600");
        source.Set(ResKey.Of(ForkPsionics.GrantTable, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + table.Replace("\n", "\r\n")));
        rm.AddFirst(source);
        var w = new World(rm);
        if (classic) w.Module.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.ClassicRulesVariable] = 1;
        return w;
    }

    static Creature Member(World w, int race, int levels)
    {
        var c = new Creature { Race = (ushort)race };
        c.Classes.Add(new CreatureClass { Class = Wizard, Level = levels });
        for (int a = 0; a < 6; a++) c.Abilities[a] = 10;
        w.Register(c);
        c.MaxHitPoints = c.CurrentHitPoints = 20;
        c.RulesInitialised = true;
        return c;
    }

    [DataFact]
    public void ARaceRowGivesDailyPsiLikeAbilitiesFromItsHitDiceAtHalfTheHitDiceAsManifesterLevel()
    {
        var w = Make();
        var c = Member(w, Human, 2);
        ForkSpellLikeTable.Sync(w, c);
        Assert.Empty(c.SpellAbilities);                                        // 2 hit dice: nothing yet (Level 3)
        c.Classes[0].Level = 7;
        ForkSpellLikeTable.Sync(w, c);
        var three = c.SpellAbilities.Where(a => a.Spell == Darkness).ToList();
        Assert.Equal(3, three.Count);                                          // Uses 3
        Assert.All(three, a => { Assert.True(a.Psionic); Assert.Equal(3, a.CasterLevel); Assert.Equal(4, a.DcAbility); });   // 7 / 2
        Assert.Single(c.SpellAbilities, a => a.Spell == Light && a.Psionic && a.CasterLevel == 7);   // Uses empty = 1, Level 4, hit dice
        Assert.Equal(4, c.SpellAbilities.Count);                               // the other race's row gives nothing
        ForkSpellLikeTable.Sync(w, c);
        Assert.Equal(4, c.SpellAbilities.Count);                               // looking again adds nothing

        CreatureRules.SpendSpell(w, c, Darkness);
        Assert.Equal(2, c.SpellAbilities.Count(a => a.Spell == Darkness && a.Ready));
        CreatureRules.RestoreSpells(w, c);
        Assert.Equal(3, c.SpellAbilities.Count(a => a.Spell == Darkness && a.Ready));

        c.Classes[0].Level = 1;                                                // lost hit dice take them away
        ForkSpellLikeTable.Sync(w, c);
        Assert.Empty(c.SpellAbilities);
        c.Classes[0].Level = 2;
        c.Race = 7;
        ForkSpellLikeTable.Sync(w, c);
        Assert.Single(c.SpellAbilities, a => a.Spell == Light && a.Psionic && a.CasterLevel == 2);
    }

    [DataFact]
    public void ClassicRulesAndRowsWithAClassGiveNothing()
    {
        var w = Make(classic: true);
        var c = Member(w, Human, 7);
        ForkSpellLikeTable.Sync(w, c);
        Assert.Empty(c.SpellAbilities);

        var pnp = Make("    Class Level Spell PowerLevel Race Uses ManifesterLevel\n0   1  1  36 **** 6 1 ****\n");
        var d = Member(pnp, Human, 7);
        ForkSpellLikeTable.Sync(pnp, d);
        Assert.Empty(d.SpellAbilities);                                        // a row for a class is not a race row
    }

    [DataFact]
    public void CastingOneLeavesTheManifesterLevelForTheScript()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Kith");
        var w = f.Server.World; var pc = session.Creature!;
        w.EnableScripts();
        pc.SpellAbilities.Add(new SpellAbility { Spell = Darkness, CasterLevel = 5, Psionic = true, TableRow = -9 });
        pc.Actions.Clear();
        pc.Actions.Add(new CastSpellAction { Spell = Darkness, Instant = true, Target = pc.Id });
        for (int i = 0; i < 90; i++) f.Server.Tick(1f / GameServer.TickRate);
        Assert.Equal(5, pc.Locals.Ints.GetValueOrDefault("OW_PSI_ML"));
        Assert.True(pc.Locals.Ints.GetValueOrDefault("OW_PSI_LEVEL") > 0);
    }
}
