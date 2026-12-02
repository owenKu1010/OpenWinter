using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Sacred Exorcist: Resist Possession's save bonus against mind-affecting spells cast by undead or outsiders (fork_class_magic.2da).</summary>
public class ExorcistTests
{
    const int ResistPossession = 27049, Charm = 5, Fireball = 6;

    [DataFact]
    public void ResistPossessionAddsTwoAgainstMindAffectingSpellsFromUndeadAndOutsidersOnly()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Exorcist");
        var w = f.Server.World; var pc = session.Creature!;
        var source = new MemorySource("fork class magic");
        source.Set(ResKey.Of("fork_class_magic", ResType.TwoDA), Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n   Feat Kind Descriptor CasterRace Bonus\r\n0  27049 SAVE 0x10000 24 2\r\n1  27049 SAVE 0x10000 20 2\r\n"));
        source.Set(ResKey.Of("prc_spells", ResType.TwoDA), Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n   Descriptor Subschool\r\n0 **** ****\r\n1 **** ****\r\n2 **** ****\r\n3 **** ****\r\n4 **** ****\r\n5 0x10000 ****\r\n6 0x1 ****\r\n"));
        w.Resources.AddFirst(source);
        var undead = w.Creatures.FromBlueprint("nw_goblina")!; undead.Race = 24;
        var beast = w.Creatures.FromBlueprint("nw_goblina")!; beast.Race = 8;
        Assert.Equal(0, CreatureRules.SpellSaveBonus(w, pc, Charm, undead));        // not an exorcist yet
        pc.Feats.Add(ResistPossession);
        Assert.Equal(2, CreatureRules.SpellSaveBonus(w, pc, Charm, undead));
        Assert.Equal(0, CreatureRules.SpellSaveBonus(w, pc, Charm, beast));
        Assert.Equal(0, CreatureRules.SpellSaveBonus(w, pc, Fireball, undead));
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(0, CreatureRules.SpellSaveBonus(w, pc, Charm, undead));
    }

    [DataFact]
    public void AnUndeadCreatureNearAConsecratedPresenceTakesMinusOneOnSavesAndNoOneElseDoes()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Exorcist");
        var w = f.Server.World; var pc = session.Creature!;
        pc.Feats.Add(27050);
        var undead = w.Creatures.FromBlueprint("nw_goblina")!; undead.Race = 24;
        var living = w.Creatures.FromBlueprint("nw_goblina")!; living.Race = 8;
        var near = pc.Position + new System.Numerics.Vector3(5, 0, 0);               // 5 m: inside 20 feet (6.1 m)
        w.AddToArea(undead, pc.Area!, near, 0); w.AddToArea(living, pc.Area!, near, 0);
        Assert.Equal(-1, OpenWinter.Game.Combat.ForkClassRules.ConsecratedPenalty(w, undead));
        Assert.Equal(0, OpenWinter.Game.Combat.ForkClassRules.ConsecratedPenalty(w, living));
        undead.Position = pc.Position + new System.Numerics.Vector3(8, 0, 0);       // outside
        Assert.Equal(0, OpenWinter.Game.Combat.ForkClassRules.ConsecratedPenalty(w, undead));
    }

    static Effect Desecrate(World w, int bonus)
    {
        var e = new Effect { Type = NwRules.EffectAttackIncrease, SpellId = ForkConsecration.SpellDesecrate };
        e.Ints[0] = bonus;
        return e;
    }

    [DataFact]
    public void DesecrationHoldsDownAConsecratedPresenceAndTheTwoCancelOut()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Desecrated");
        var w = f.Server.World; var pc = session.Creature!;
        var fx = w.System<EffectSystem>(); var k = EffectConstants.Of(w);
        pc.Feats.Add(27050);
        var undead = w.Creatures.FromBlueprint("nw_goblina")!; undead.Race = 24;
        w.AddToArea(undead, pc.Area!, pc.Position + new System.Numerics.Vector3(5, 0, 0), 0);
        Assert.Equal(-1, OpenWinter.Game.Combat.ForkClassRules.ConsecratedPenalty(w, undead));
        fx.Apply(Desecrate(w, 1), k.Temporary, undead, 60);
        Assert.Equal(-1, OpenWinter.Game.Combat.ForkClassRules.ConsecratedPenalty(w, undead));   // the exorcist is outside it
        fx.Apply(Desecrate(w, 0), k.Temporary, pc, 60);                                           // now he stands in it
        Assert.Equal(-1, OpenWinter.Game.Combat.ForkClassRules.ConsecratedPenalty(w, undead));   // desecrate's +1 is cancelled
        Assert.False(ForkConsecration.UndeadCreationBlocked(w, pc.Area, pc.Position));
        fx.Remove(undead, undead.Effects.Single(e => e.SpellId == ForkConsecration.SpellDesecrate));
        Assert.Equal(0, OpenWinter.Game.Combat.ForkClassRules.ConsecratedPenalty(w, undead));    // nothing either way
    }

    [DataFact]
    public void NoUndeadCanBeSummonedNearAConsecratedPresence()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Consecrator");
        var w = f.Server.World; var pc = session.Creature!;
        var fx = w.System<EffectSystem>(); var k = EffectConstants.Of(w);
        var master = w.Creatures.FromBlueprint("nw_goblina")!;
        var far = pc.Position + new System.Numerics.Vector3(15, 0, 0);
        w.AddToArea(master, pc.Area!, pc.Position + new System.Numerics.Vector3(3, 0, 0), 0);
        Effect Summon(string resref) => new()
        {
            Type = k.SummonCreature, SubType = k.Magical, Creator = master.Id,
            ScriptId = fx.NextId(), Strings = { [0] = resref }, Ints = { [0] = -1, [2] = -1 },
        };
        int Summoned() => pc.Area!.Objects.OfType<Creature>().Count(c => c.Master == master.Id && !c.IsDestroyed);
        Assert.False(ForkConsecration.UndeadCreationBlocked(w, pc.Area, master.Position));
        pc.Feats.Add(27050);
        Assert.True(ForkConsecration.UndeadCreationBlocked(w, pc.Area, master.Position));
        Assert.False(ForkConsecration.UndeadCreationBlocked(w, pc.Area, far));
        fx.ApplyAtLocation(Summon("nw_s_zombtyrant"), k.Temporary, master.Location, 60);
        w.Step(.25f);
        Assert.Equal(0, Summoned());                                                          // the undead didn't appear
        Assert.Empty(master.Effects);
        fx.ApplyAtLocation(Summon("nw_s_badgerdire"), k.Temporary, master.Location, 60);
        w.Step(.25f);
        Assert.Equal(1, Summoned());                                                          // a badger does
        fx.ApplyAtLocation(Summon("nw_s_zombtyrant"), k.Temporary, new Location(pc.Area!.Id, far, 0), 60);
        w.Step(.25f);
        var zombie = Assert.Single(pc.Area!.Objects.OfType<Creature>(), c => c.Master == master.Id && !c.IsDestroyed);
        Assert.Equal(24, zombie.Race);                                                        // out of reach it does, replacing the badger
        fx.Apply(Desecrate(w, 0), k.Temporary, pc, 60);
        Assert.False(ForkConsecration.UndeadCreationBlocked(w, pc.Area, master.Position));    // held down
    }

    [DataFact]
    public void ABonusDomainSpellFeatNeedsASlotOfItsSpellLevel()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Domain");
        var w = f.Server.World; var pc = session.Creature!;
        var source = new MemorySource("fork domfeat");
        source.Set(ResKey.Of("fork_domfeat", ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n   Feat Level\r\n0  27144 4\r\n"));
        w.Resources.AddFirst(source);
        pc.Abilities[NwRules.AbilityInt] = 20;
        pc.Classes.Clear(); pc.Classes.Add(new CreatureClass { Class = NwRules.ClassWizard, Level = 3 });
        Assert.False(OpenWinter.Game.Combat.ForkClassRules.DomainFeatAllowed(w, pc, 27144));   // wizard 3 reaches 2nd-level spells
        pc.Classes[0].Level = 9;                                                              // wizard 9 reaches 5th
        Assert.True(OpenWinter.Game.Combat.ForkClassRules.DomainFeatAllowed(w, pc, 27144));
        Assert.True(OpenWinter.Game.Combat.ForkClassRules.DomainFeatAllowed(w, pc, 1));       // other feats are untouched
    }

    [DataFact]
    public void ALevelUsesFeatHasAsManyUsesAsClassLevels()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Wings");
        var w = f.Server.World; var pc = session.Creature!;
        var source = new MemorySource("fork levelUses");
        source.Set(ResKey.Of("fork_levelUses", ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n" + "\r\n   Feat Class Mult\r\n0  27053 300 1\r\n"));
        w.Resources.AddFirst(source);
        pc.Classes.Clear(); pc.Classes.Add(new CreatureClass { Class = 300, Level = 4 });
        Assert.Equal(4, OpenWinter.Game.Combat.ForkClassRules.LevelUses(w, pc, 27053, 1));
        Assert.Equal(1, OpenWinter.Game.Combat.ForkClassRules.LevelUses(w, pc, 27054, 1));
    }
}
