using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// 武术招式已经原生化：已知状态只存在职业法术书 <see cref="CreatureClass.KnownSpells"/> 里。
/// 老存档里只有招式的专长时，要迁进书里并把专长删掉；新学会的招式不应再出现在角色专长表。
/// </summary>
public class ManeuverFeatCleanupTests
{
    static World Make()
    {
        var rm = new ResMan(new GamePaths("", ""));
        var src = new MemorySource("maneuver feat cleanup");
        var classes = new StringBuilder("2DA V2.0\n\n    Label FeatsTable\n");
        for (int i = 0; i <= 234; i++)
            classes.Append(i == 234 ? "234 Warblade cls_feat_war\n" : $"{i} Row{i} ****\n");
        src.Set(ResKey.Of("classes", ResType.TwoDA), Encoding.UTF8.GetBytes(classes.ToString()));
        src.Set(ResKey.Of("cls_move_war", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    Label Level FeatID IPFeatID SpellID RealSpellID Discipline Type Prereqs
0   SteelWind 1 5409 **** 100 100 1 2 0
"""));
        rm.Add(src);
        return new World(rm);
    }

    [Fact]
    public void OldManeuverFeatMovesIntoTheSpellbookAndLeavesTheFeatList()
    {
        var w = Make();
        var c = new Creature();
        c.Classes.Add(new CreatureClass { Class = 234, Level = 1 });
        c.Feats.Add(5409);

        ManeuverFeatCleanup.Run(w, c);

        Assert.Contains(100, c.Classes[0].KnownSpells[1]);
        Assert.DoesNotContain(5409, c.Feats);
        Assert.Contains(5409, PrcManeuvers.Known(w, c, 234));
    }
}
