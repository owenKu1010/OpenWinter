using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The Minstrel of the Edge: Light Armor Spellcasting and the levels it lends to the Bard Song and the Curse Song.</summary>
public class MinstrelEdgeTests
{
    const int Minstrel = 4;                                                                // any class row stands in for it

    internal static (ModuleTransitionTests.Fixture F, Creature Pc, World W) Setup(int bard, int minstrel, bool classic = false)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Edge");
        var w = f.Server.World;
        var pc = session.Creature!;
        var source = new MemorySource("fork minstrel");
        string table = $"2DA V2.0\n\n   Feat Class\n0 {MinstrelEdgeRules.FeatLightArmor} {Minstrel}\n";
        source.Set(ResKey.Of("fork_classfeat", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(table.Replace("\n", "\r\n")));
        w.Resources.AddFirst(source);
        if (classic) w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = NwRules.ClassBard, Level = bard });
        if (minstrel > 0) pc.Classes.Add(new CreatureClass { Class = Minstrel, Level = minstrel });
        pc.Equipment.Clear();
        return (f, pc, w);
    }

    static void Wear(World w, Creature c, int ac)
    {
        var chest = w.Resources.TwoDA("parts_chest");
        int torso = Enumerable.Range(0, chest.RowCount).First(i => chest.GetInt(i, "ACBONUS", -1) == ac);
        var item = w.Items.FromTemplate(new GffStruct().SetInt("BaseItem", 16).SetByte("ArmorPart_Torso", (byte)torso));
        w.Register(item);
        c.Equipment[EquipSlot.Chest] = item;
        item.Possessor = c.Id;
    }

    static int BardLevels(World w, Creature c, string script)
    {
        var code = NssCompiler.Compile("void main(){SetLocalInt(OBJECT_SELF,\"b\",GetLevelByClass(CLASS_TYPE_BARD));"
            + "SetLocalInt(OBJECT_SELF,\"m\",GetLevelByClass(" + Minstrel + "));}", script, w.Scripts!.Definitions, _ => null, out var error);
        Assert.True(code != null, error);
        w.Scripts.Register(script, new NcsProgram(script, code!));
        w.Scripts.Run(script, c.Id);
        Assert.Equal(CreatureRules.ClassLevel(c, Minstrel), c.Locals.Ints["m"]);           // only the bard levels change
        return c.Locals.Ints["b"];
    }

    [DataFact]
    public void LightArmourItselfNoLongerFailsArcaneSpells()
    {
        var (f, pc, w) = Setup(5, 1); using var _ = f;
        int Failure(int ac) { Wear(w, pc, ac); return CreatureRules.ArcaneSpellFailure(w, pc); }
        int[] plain = [Failure(1), Failure(2), Failure(3), Failure(4), Failure(8)];
        Assert.True(plain[0] > 0 && plain[2] > plain[0]);
        pc.Feats.Add(MinstrelEdgeRules.FeatLightArmor);
        Assert.Equal(0, Failure(1));
        Assert.Equal(0, Failure(2));
        Assert.Equal(0, Failure(3));
        Assert.Equal(plain[3], Failure(4));                                                // medium and heavy armour as before
        Assert.Equal(plain[4], Failure(8));
        Wear(w, pc, 2);
        pc.Effects.Add(new Effect { Type = NwRules.EffectArcaneSpellFailure, Ints = { [0] = 15 } });
        Assert.Equal(15, CreatureRules.ArcaneSpellFailure(w, pc));                         // other sources still count
    }

    [DataFact]
    public void HalfTheClassCountsTowardTheBardSongAndTheCurseSong()
    {
        var (f, pc, w) = Setup(6, 7); using var _ = f;
        Assert.Equal(6, BardLevels(w, pc, "nw_s2_bardsong"));                              // without the class feature
        pc.Feats.Add(MinstrelEdgeRules.FeatLightArmor);
        Assert.Equal(9, BardLevels(w, pc, "nw_s2_bardsong"));
        Assert.Equal(9, BardLevels(w, pc, "x2_s2_cursesong"));
        Assert.Equal(6, BardLevels(w, pc, "some_other"));                                  // nothing else sees more bard levels
        Assert.Equal(6, CreatureRules.ClassLevel(pc, NwRules.ClassBard));
    }

    [DataFact]
    public void TheClassicRulesGiveTheBardSongTheWholeClass()
    {
        var (f, pc, w) = Setup(6, 7, classic: true); using var _ = f;
        pc.Feats.Add(MinstrelEdgeRules.FeatLightArmor);
        Assert.Equal(13, BardLevels(w, pc, "nw_s2_bardsong"));
        Assert.Equal(9, BardLevels(w, pc, "x2_s2_cursesong"));
    }
}
