using System.Numerics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>A personal spell cast at one of the caster's own items keeps the item: crafting catches it there.</summary>
public class PersonalSpellTargetTests
{
    const int SpellFindTraps = 377;       // Range P, targets self and items (spells.2da TargetType 0x09)

    [DataFact]
    public void PersonalSpellAtOwnItemKeepsTheItemButElsewhereGoesToTheCaster()
    {
        var resources = new ResMan(TestData.Paths);
        resources.AddBaseGame(includeUserOverride: false);
        var world = new World(resources);
        world.Register(world.Module);
        var area = new Area { ResRef = "personal_item", Tag = "personal_item", Width = 2, Height = 2 };
        world.Register(area);
        world.Areas.Add(area);
        area.Walkmesh.Add(new(0, 0, 0), new(20, 0, 0), new(20, 20, 0), 4, true);
        area.Walkmesh.Add(new(0, 0, 0), new(20, 20, 0), new(0, 20, 0), 4, true);
        Assert.Equal("P", SpellTable.Get(world, SpellFindTraps, "Range").ToUpperInvariant());

        var caster = new Creature { AppearanceType = 6, CurrentHitPoints = 10, MaxHitPoints = 10 };
        world.AddToArea(caster, area, new Vector3(5, 5, 0), 0);
        var other = new Creature { AppearanceType = 6, CurrentHitPoints = 10, MaxHitPoints = 10 };
        world.AddToArea(other, area, new Vector3(7, 5, 0), 0);
        var staff = world.Inventory.CreateOn("nw_wdbqs001", caster, 1, "personal_craft_staff")!;

        uint Cast(uint target)
        {
            caster.LastSpell = null;
            caster.Actions.Add(new CastSpellAction { Spell = SpellFindTraps, Target = target, Cheat = true, Instant = true });
            for (int i = 0; i < 30 && caster.Actions.Count > 0; i++) world.Step(1 / 30f);
            Assert.Equal(SpellFindTraps, caster.LastSpell?.SpellId);
            return caster.LastSpell!.Target;
        }

        Assert.Equal(staff.Id, Cast(staff.Id));
        Assert.Equal(caster.Id, Cast(other.Id));
    }
}
