using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 510: a weapon from fork_weapons.2da is drawn with the table's own Icon, when it has one and the icon exists.</summary>
public class ForkWeaponIconTests
{
    const int Longsword = 1;
    const string Weapons = """
2DA V2.0

   Label Name Borrow Prof Hands DmgS DmgM CritRange CritMult RangeFt WeightTenths Cost Type Special Source Note Icon
0 own_art 有圖 1 Martial OneHanded 1d6 1d8 20 2 0 40 10 S **** t **** ziw_own
1 no_art 沒圖 1 Martial OneHanded 1d6 1d8 20 2 0 40 10 S **** t **** ****
2 lost_art 檔案不在 1 Martial OneHanded 1d6 1d8 20 2 0 40 10 S **** t **** ziw_missing
3 Mixed_Case 大小寫 1 Martial OneHanded 1d6 1d8 20 2 0 40 10 S **** t **** ZIW_OWN
""";

    static (ModuleTransitionTests.Fixture F, World W) Setup(bool withIconColumn = true, bool classic = false)
    {
        var f = new ModuleTransitionTests.Fixture();
        f.Join("Smith");
        var w = f.Server.World;
        var source = new MemorySource("fork weapons 510");
        string table = withIconColumn ? Weapons : string.Join('\n', Weapons.Split('\n').Select(l => l.Replace(" Icon", "").Replace(" ziw_own", "").Replace(" ziw_missing", "").Replace(" ZIW_OWN", "").Replace(" ****\r", "\r")));
        source.Set(ResKey.Of(ForkWeaponKind.Table, ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes(table));
        source.Set(ResKey.Of("ziw_own", ResType.Tga), new byte[] { 1 });
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        if (classic) w.Module.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.ClassicRulesVariable] = 1;
        return (f, w);
    }

    static Item Weapon(World w, string? kind)
    {
        var template = new GffStruct().SetInt("BaseItem", Longsword);
        if (kind != null) template.SetString(ForkWeaponKind.KindField, kind);
        var item = w.Items.FromTemplate(template);
        w.Register(item);
        return item;
    }

    [DataFact]
    public void AWeaponWithAnIconInItsRowIsDrawnWithIt()
    {
        var (f, w) = Setup(); using var _ = f;
        string[] borrowed = w.Inventory.Icon(Weapon(w, null));
        Assert.Equal(["ziw_own"], w.Inventory.Icon(Weapon(w, "own_art")));
        Assert.Equal(["ziw_own"], w.Inventory.Icon(Weapon(w, "0")));               // a row number says it too
        Assert.Equal(["ziw_own"], w.Inventory.Icon(Weapon(w, "Mixed_Case")));     // the cell is read in lower case
        Assert.NotEmpty(borrowed); Assert.NotEqual(["ziw_own"], borrowed);
    }

    [DataFact]
    public void WithoutAnIconOrItsFileOrTheColumnTheBorrowedItemsIconStays()
    {
        var (f, w) = Setup(); using var _ = f;
        var plain = w.Inventory.Icon(Weapon(w, null));
        Assert.Equal(plain, w.Inventory.Icon(Weapon(w, "no_art")));                // ****
        Assert.Equal(plain, w.Inventory.Icon(Weapon(w, "lost_art")));              // no ziw_missing in any archive
        Assert.Equal(plain, w.Inventory.Icon(Weapon(w, "not_in_the_table")));
        var (f2, w2) = Setup(withIconColumn: false); using var _2 = f2;
        Assert.Equal(plain, w2.Inventory.Icon(Weapon(w2, "own_art")));             // a table from before the column
    }

    [DataFact]
    public void TheClassicRulesDrawEveryItemAsBefore()
    {
        var (f, w) = Setup(classic: true); using var _ = f;
        Assert.NotEqual(["ziw_own"], w.Inventory.Icon(Weapon(w, "own_art")));
        Assert.Equal("", ForkWeaponKind.Icon(w, Weapon(w, "own_art")));
    }
}
