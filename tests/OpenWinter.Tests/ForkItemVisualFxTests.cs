using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 448: the Visual Effect properties of a held weapon go with the appearance and are sent again when one is added or runs out.</summary>
public class ForkItemVisualFxTests
{
    [DataFact]
    public void AWeaponsVisualEffectPropertiesAreInItsVisualAndTheWearerIsRedrawnWhenTheyChange()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var (session, _) = f.Join("Fx");
        var pc = session.Creature!;
        var sword = new Item { BaseItem = 1, StackSize = 1, ResRef = "fx_sword", Tag = "fx_sword" };
        w.Register(sword);
        pc.Equipment[EquipSlot.RightHand] = sword;
        sword.Possessor = pc.Id;
        Assert.Empty(ItemFactory.Visual(EquipSlot.RightHand, sword).VisualEffects);

        var changed = new List<GameObject>();
        w.ObjectChanged += changed.Add;
        var k = EffectConstants.Of(w);
        var fire = new ItemProperty { Type = ItemFactory.PropertyVisualEffect, SubType = 1 };
        w.System<EffectSystem>().AddItemProperty(sword, fire, k.Temporary, 6f);
        Assert.Contains(pc, changed);
        Assert.Equal(new ushort[] { 1 }, ItemFactory.Visual(EquipSlot.RightHand, sword).VisualEffects);

        var wire = new MessageWriter(MessageType.Spawn);
        ItemFactory.Visual(EquipSlot.RightHand, sword).Write(wire);
        var back = ItemVisual.Read(new MessageReader(wire.ToArray()));
        Assert.Equal(new ushort[] { 1 }, back.VisualEffects);

        changed.Clear();
        sword.Properties[0].ExpiresAt = w.RuleTime - 1;           // the temporary property runs out
        w.System<EffectSystem>().Step(0.1f);
        Assert.Contains(pc, changed);
        Assert.Empty(ItemFactory.Visual(EquipSlot.RightHand, sword).VisualEffects);
    }
}
