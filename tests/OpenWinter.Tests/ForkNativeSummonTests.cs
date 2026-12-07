using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 637 items 4 and 5: the fork_magic caster level of natively handled casts, and NativeSpell.Summon.</summary>
[Collection("Static rule toggles")]
public class ForkNativeSummonTests
{
    const int Spell = 10, Feat = 77;

    [DataFact]
    public void ANativeCastCountsTheMagicCasterLevelOnceAndSummons()
    {
        var f = new ModuleTransitionTests.Fixture();
        using var _ = f;
        var (session, _) = f.Join("Mind");
        var w = f.Server.World;
        var source = new MemorySource("native cl");
        source.Set(ResKey.Of("fork_magic", ResType.TwoDA), Encoding.ASCII.GetBytes($"2DA V2.0\n\n  Label Feat Kind Bonus\n0 More {Feat} CL 1\n"));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        var pc = session.Creature!;
        pc.Feats.Add(Feat);
        int seen = 0; bool take = true;
        w.ChooseSystem(ForkSystems.Templates, true);
        ForkNativeSpells.Register(ForkSystems.Templates, n => { seen = n.CasterLevel; if (take) n.Summon("nw_badger", 3); return take; }, Spell);
        try
        {
            var info = new SpellCastInfo { SpellId = Spell, CasterLevel = 5, TargetLocation = pc.Location };
            Assert.True(ForkNativeSpells.Handle(w, pc, info, 0));
            Assert.True(ForkNativeSpells.Handle(w, pc, info, 0));
            Assert.Equal(6, seen);
            Assert.Equal(6, info.CasterLevel);
            Assert.Contains(pc.Effects, e => e.SpellId == Spell);
            take = false;
            var other = new SpellCastInfo { SpellId = Spell, CasterLevel = 5, TargetLocation = pc.Location };
            Assert.False(ForkNativeSpells.Handle(w, pc, other, 0));
            Assert.Equal(5, other.CasterLevel);
        }
        finally { ForkNativeSpells.Unregister(Spell); }
    }
}
