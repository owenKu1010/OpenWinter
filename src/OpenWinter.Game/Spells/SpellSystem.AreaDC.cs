using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Spells;

/// <summary>
/// What a spell gains from the engine's rules, as PRC's scripts read it: locals on the caster while the spell's impact script runs,
/// while the scripts of the areas of effect it made run, and while what they delay runs (<see cref="Scripting.ShownLocals"/>).
/// The save DC (Heighten Spell, Naenkrau) is what the spell had when it was cast; spell penetration (Uurhoon) is the caster's now.
/// </summary>
public sealed partial class SpellSystem
{
    const string DcLocal = "PRC_DC_ADJUSTMENT", PenetrationLocal = "MagicPowerAura";

    /// <summary>The DC the spell gains, for the area of effect it makes; none from an item.</summary>
    int AreaDc(GameObject creator, SpellCastInfo info) => creator is Creature c && info.CastItem == GameObject.InvalidId
        ? ForkRaceWords.ImpactLocals(_world, c, info, info.MetaMagicCast).Where(l => l.Local == DcLocal).Sum(l => l.Amount) : 0;

    /// <summary>Shows a spell's gains to its impact script.</summary>
    IDisposable? ShowImpact(GameObject caster, SpellCastInfo info) => caster is Creature c && _world.Scripts is { } scripts
        ? new Pair(scripts.Shown.Show(c, DcLocal, AreaDc(c, info)),
            scripts.Shown.Show(c, PenetrationLocal, info.CastItem == GameObject.InvalidId && info.FeatId < 0 ? ForkRaceWords.Penetration(_world, c) : 0)) : null;

    /// <summary>Shows the gains of the spell that made an area of effect to one of its event scripts.</summary>
    internal static IDisposable? ShowArea(World w, AreaOfEffect aoe)
    {
        if (w.Scripts is not { } scripts || w.Get(aoe.Creator) is not Creature c) return null;
        bool spell = aoe.LastSpell is { FeatId: < 0, CastItem: GameObject.InvalidId };
        return new Pair(scripts.Shown.Show(c, DcLocal, aoe.LastSpell?.AreaDc ?? 0), scripts.Shown.Show(c, PenetrationLocal, spell ? ForkRaceWords.Penetration(w, c) : 0));
    }

    sealed class Pair(IDisposable a, IDisposable b) : IDisposable
    {
        public void Dispose() { b.Dispose(); a.Dispose(); }
    }
}
