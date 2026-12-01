using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// PnP 魔宠给主人的加成要**真的算进角色**：老鼠 强韧 +3、猫 潜行 +3、蟾蜍 +3 生命值
/// （<c>prc_familiar.2da</c> 的 BONUS / PARAM1 / PARAM2）。魔宠不在场就不加。
/// </summary>
public class FamiliarMasterBonusTests
{
    const int Wizard = 10, RatRow = 4, CatRow = 6, ToadRow = 10;

    static World Make()
    {
        var rm = new ResMan(new GamePaths("", ""));
        var src = new MemorySource("familiar master bonus");
        src.Set(ResKey.Of("classes", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    Name Label AttackBonusTable SpellCaster Arcane MemorizesSpells SpellGainTable SpellcastingAbil SpellTableColumn SpellKnownTable CanCastSpontaneously ArcCastProg
0   -1 0 **** **** **** **** **** **** **** **** **** ****
10  -1 Wizard cls_atk_wiz 1 1 1 cls_spgn_wiz INT Wiz_Sorc **** 0 1111
"""));
        var bab = new StringBuilder("2DA V2.0\n\n    BAB\n");
        for (int level = 1; level <= 20; level++) bab.Append(level - 1).Append("   ").Append(level).Append('\n');
        src.Set(ResKey.Of("cls_atk_wiz", ResType.TwoDA), Encoding.UTF8.GetBytes(bab.ToString()));
        src.Set(ResKey.Of("cls_spgn_wiz", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n    SpellLevel0 SpellLevel1\n0   3 1\n1   3 2\n"));
        src.Set(ResKey.Of("prc_familiar", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    NAME STRREF BASERESREF BONUS PARAM1 PARAM2
0   **** **** **** **** **** ****
4   Rat 1 prc_pnpfam_rat sv 1 3
6   Cat 2 prc_pnpfam_cat sk 8 3
10  Toad 3 **** hp 3 ****
"""));
        src.Set(ResKey.Of("hen_familiar", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n    NAME BASERESREF STRREF\n0   Bat nw_fm_bat 1\n"));
        src.Set(ResKey.Of("skills", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n    Name KeyAbility\n8   MoveSilently DEX\n"));
        src.Set(ResKey.Of("feat", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n    LABEL\n303 SummonFamiliar\n"));
        src.Set(ResKey.Of("spells", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n    Label Innate\n0   **** 0\n"));
        rm.Add(src);
        return new World(rm);
    }

    sealed class NullConnection : OpenWinter.Net.IConnection
    {
        public int Id => 0;
        public bool IsConnected => true;
        public void Send(byte[] message, bool reliable = true) { }
        public bool TryReceive(out byte[] message) { message = Array.Empty<byte>(); return false; }
        public void Disconnect() { }
    }

    static Creature Make(World w, int familiarRow)
    {
        var c = new Creature();
        c.Abilities[NwRules.AbilityInt] = 16;
        c.Classes.Add(new CreatureClass { Class = Wizard, Level = 5 });
        c.Feats.Add(NwRules.FeatSummonFamiliar);
        c.Player = new PlayerSession { Connection = new NullConnection(), PlayerName = "pc" };   // IsPC 看 Player
        c.Locals.Ints[FamiliarTables.PnpLocal] = 1;
        CreatureRules.EnsureInit(w, c);
        c.FamiliarType = familiarRow;
        w.Register(c);
        return c;
    }

    static Creature Summon(World w, Creature master)
    {
        var familiar = new Creature { Master = master.Id, AssociateType = NwRules.AssociateFamiliar };
        w.Register(familiar);
        return familiar;
    }

    [Fact]
    public void TheTableGivesKindAndAmount()
    {
        var w = Make();
        Assert.Equal(("sv", 1, 3), FamiliarTables.MasterBonus(w, RatRow));
        Assert.Equal(("sk", 8, 3), FamiliarTables.MasterBonus(w, CatRow));
        Assert.Equal(("hp", 3, 3), FamiliarTables.MasterBonus(w, ToadRow));
        Assert.Null(FamiliarTables.MasterBonus(w, 0));   // 空行
    }

    [Fact]
    public void RatAddsThreeToFortitudeOnlyWhileItIsThere()
    {
        var w = Make();
        var pc = Make(w, RatRow);
        int bare = CreatureRules.SavingThrow(w, pc, NwRules.SaveFort);
        Assert.Null(FamiliarTables.ActiveMasterBonus(w, pc));

        var rat = Summon(w, pc);
        Assert.Equal(("sv", 1, 3), FamiliarTables.ActiveMasterBonus(w, pc));
        Assert.Equal(bare + 3, CreatureRules.SavingThrow(w, pc, NwRules.SaveFort));
        Assert.Equal(CreatureRules.SavingThrow(w, pc, NwRules.SaveReflex), CreatureRules.SavingThrow(w, pc, NwRules.SaveReflex));

        // 魔宠没了（Destroy），加成立刻消失
        w.Destroy(rat);
        Assert.Null(FamiliarTables.ActiveMasterBonus(w, pc));
        Assert.Equal(bare, CreatureRules.SavingThrow(w, pc, NwRules.SaveFort));
    }

    [Fact]
    public void ToadAddsThreeHitPoints()
    {
        var w = Make();
        var pc = Make(w, ToadRow);
        int bare = CreatureRules.MaxHitPoints(w, pc);
        Summon(w, pc);
        Assert.Equal(bare + 3, CreatureRules.MaxHitPoints(w, pc));
    }
}
