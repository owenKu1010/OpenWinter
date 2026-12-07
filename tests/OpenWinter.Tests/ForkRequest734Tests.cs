using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 734 items 2 and 3: nightmare keeps arcane spells from coming back; the connection a caster holds.</summary>
public class ForkRequest734Tests
{
    [DataFact]
    public void ABlockedRestGivesBackDivineSpellsButNoArcaneOnes()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var pc = f.Join("Dreamer").Item1.Creature!;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = 10, Level = 3 });   // wizard
        pc.Classes.Add(new CreatureClass { Class = 2, Level = 3 });    // cleric
        CreatureRules.RestoreSpells(w, pc);
        foreach (var k in pc.Classes)
        {
            k.Memorized[1].Clear();
            k.Memorized[1].Add((100, 0, false));
        }

        ForkArcaneBlock.Block(w, pc, 24);
        ForkArcaneBlock.Block(w, pc, 1);   // the longer one stays
        Assert.Equal(24, ForkArcaneBlock.HoursLeft(w, pc));
        CreatureRules.RestoreSpells(w, pc);
        Assert.False(pc.Classes[0].Memorized[1][0].Ready);
        Assert.True(pc.Classes[1].Memorized[1][0].Ready);

        w.Clock.AddHours(24);
        Assert.Equal(0, ForkArcaneBlock.HoursLeft(w, pc));
        CreatureRules.RestoreSpells(w, pc);
        Assert.True(pc.Classes[0].Memorized[1][0].Ready);
    }

    [DataFact]
    public void WhatTheTargetWoreOrPartedWithIsAConnection()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var caster = f.Join("Caster").Item1.Creature!;
        var target = f.Join("Target").Item1.Creature!;
        caster.Equipment.Clear();
        caster.Inventory.Clear();
        var ring = w.Items.FromTemplate(new OpenWinter.Aurora.Formats.GffStruct().SetInt("BaseItem", 52).SetInt("StackSize", 1));
        w.Register(ring);
        ring.Possessor = target.Id;
        target.Inventory.Add(ring);
        var hair = w.Items.FromTemplate(new OpenWinter.Aurora.Formats.GffStruct().SetInt("BaseItem", 29).SetInt("StackSize", 1));
        w.Register(hair);

        Assert.Equal(ForkScryKnowledge.NoConnection, ForkConnections.Held(w, caster, target));
        Assert.NotNull(w.Inventory.MoveTo(ring, caster, merge: false, force: true));
        Assert.Equal(ForkScryKnowledge.Possession, ForkConnections.Held(w, caster, target));
        ForkConnections.Set(w, hair, target, ForkScryKnowledge.BodyPart);
        w.Inventory.MoveTo(hair, caster, merge: false, force: true);
        Assert.Equal(ForkScryKnowledge.BodyPart, ForkConnections.Held(w, caster, target));
        ForkConnections.Set(w, hair, target, ForkScryKnowledge.NoConnection);
        Assert.Equal(ForkScryKnowledge.Possession, ForkConnections.Held(w, caster, target));
    }
}
