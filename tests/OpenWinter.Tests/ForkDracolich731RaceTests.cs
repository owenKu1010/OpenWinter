using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 731 (3): the dracolich takes another body from its phylactery.</summary>
public class ForkDracolich731RaceTests
{
    [DataFact]
    public void ACorpseIsABodyByItsKindAndTheProtoStateEnds()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var pc = f.Join("Wyrm").Item1.Creature!;
        CreatureRules.EnsureInit(w, pc);
        var corpse = new Creature { Size = 3, Race = 15, IsDead = true };
        w.Register(corpse);
        Assert.Equal(20, ForkRebirth.PossessDc(w, corpse));
        corpse.Race = 11;
        Assert.Equal(15, ForkRebirth.PossessDc(w, corpse));
        corpse.Size = 2;
        Assert.Equal(0, ForkRebirth.PossessDc(w, corpse));            // too small
        corpse.Size = 4; corpse.Race = 6;
        Assert.Equal(0, ForkRebirth.PossessDc(w, corpse));            // no reptile
        corpse.Locals.Ints[ForkRebirth.ReptileLocal] = 1;
        Assert.Equal(20, ForkRebirth.PossessDc(w, corpse));
        corpse.IsDead = false;
        Assert.Equal(0, ForkRebirth.PossessDc(w, corpse));            // never the living

        int own = pc.Size, looks = pc.AppearanceType;
        pc.Locals.Ints[ForkRebirth.ProtoLocal] = 1;
        pc.Locals.Ints[ForkRebirth.ProtoAppearanceLocal] = looks;
        pc.Locals.Ints[ForkForms.NoBreathLocal] = 1;
        pc.AppearanceType = looks + 1;
        ForkSizeChange.SetFormStep(w, pc, 1);
        ForkRebirth.EndProto(w, pc);
        Assert.Equal(own, pc.Size);
        Assert.Equal(looks, pc.AppearanceType);
        Assert.False(pc.Locals.Ints.ContainsKey(ForkForms.NoBreathLocal));
        Assert.False(pc.Locals.Ints.ContainsKey(ForkRebirth.ProtoLocal));
    }
}
